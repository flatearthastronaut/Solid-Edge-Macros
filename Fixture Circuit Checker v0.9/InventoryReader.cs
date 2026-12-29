using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Hammill.Automation;
using A = SolidEdge.Assembly.Interop;
using P = SolidEdge.Part.Interop;
using G = SolidEdge.Geometry.Interop;

namespace FixtureChecker
{
    internal sealed partial class SolidEdgeSource
    {
        private static Pose Placement(A.Occurrence part)
        {
            Array matrix = new double[16];
            part.GetMatrix(ref matrix);
            return new Pose((double[])matrix);
        }

        // Only local model data is shared. A component repeated under two
        // different subassemblies has a separate name, pose and set of mates.
        sealed class HardwareModels
        {
            readonly Dictionary<string,List<Surface>> geometry = new Dictionary<string,List<Surface>>(StringComparer.OrdinalIgnoreCase);
            readonly Dictionary<string,bool> invalidPlugs = new Dictionary<string,bool>(StringComparer.OrdinalIgnoreCase);
            readonly Dictionary<string,V> ringSpans = new Dictionary<string,V>(StringComparer.OrdinalIgnoreCase);

            // The same part can be clocked differently in each occurrence.
            // Read the original solid once per file and share only its local
            // dimensions. The center and axis still belong to each placement.
            public void ReadRingSpan(Hardware ring, string path, Func<A.Occurrence> resolve)
            {
                V span;
                if (!ringSpans.TryGetValue(path,out span))
                using (var scope = new ComScope())
                {
                    var local = resolve();
                    if (local == null) return;
                    var doc = Keep(scope,(object)local.OccurrenceDocument) as P.PartDocument;
                    if (doc == null) return;
                    var models = Keep(scope,doc.Models);
                    if (models.Count != 1) return;
                    var model = Keep(scope,models.Item(1));
                    var body = Keep(scope,(object)model.Body) as G.Body;
                    if (body == null || !body.IsSolid || !body.Valid) return;
                    Array low = new double[3], high = new double[3];
                    body.GetExactRange(ref low,ref high);
                    span = (new V((double[])high) - new V((double[])low)) * (1/MetresPerInch);
                    ringSpans.Add(path,span);
                }
                ring.LocalRingSpan = span;
            }

            public void ReadBores(Hardware hardware, string path, Func<A.Occurrence> resolve, Func<bool> cancelled)
            {
                List<Surface> bores;
                if (!geometry.TryGetValue(path,out bores))
                using (var scope = new ComScope())
                {
                    var local = resolve();
                    if (local == null) return;
                    var doc = Keep(scope,(object)local.OccurrenceDocument) as P.PartDocument;
                    bores = ReadCylinders(doc,cancelled);
                    geometry.Add(path,bores);
                }
                hardware.Bores = bores;
            }

            // Placement can be readable even when Solid Edge rejects the
            // imported solid. Never use that solid to establish engagement.
            public void CheckPlug(Hardware hardware, string path, Func<A.Occurrence> resolve, Func<bool> cancelled)
            {
                if (invalidPlugs.TryGetValue(path,out hardware.InvalidPlugBody))
                {
                    List<Surface> walls;
                    if (geometry.TryGetValue(path,out walls)) hardware.Bores=walls;
                    return;
                }
                var local = resolve();
                if (local == null) return;
                using (var scope = new ComScope())
                {
                    var doc = Keep(scope,(object)local.OccurrenceDocument) as P.PartDocument;
                    if (doc == null) return;
                    var models = Keep(scope,doc.Models);
                    if (models.Count != 1) return;
                    var model = Keep(scope,models.Item(1));
                    var body = Keep(scope,(object)model.Body) as G.Body;
                    if (body == null) return;
                    hardware.InvalidPlugBody = !body.Valid;
                    invalidPlugs.Add(path,hardware.InvalidPlugBody);
                    // A placement alone cannot prove a displaced plug still
                    // enters its hole. Cache the local cylinders once per file.
                    // Failure to read them must never relax an offset error.
                    if (!hardware.InvalidPlugBody)
                    {
                        try
                        {
                            if (body.IsSolid)
                                geometry[path]=hardware.Bores=ReadCylinders(body,cancelled,true);
                        }
                        catch (COMException) { }
                    }
                }
            }
        }

        internal Inventory ReadHardware(Func<bool> cancelled, Action<ScanProgress> progress, ISet<string> selectedParts=null)
        {
            if (platePose == null) return null; // No negative assertions from a standalone plate.
            var data = new Inventory { Plate = CurrentPlacement() };
            var components = Keep(lifetime, Assembly(active).Occurrences);
            int count = components.Count;
            if (selectedParts == null) selectedParts = new HashSet<string> { selectionName };
            var solids = new HardwareModels();
            for (int i = 1; i <= count; ++i)
            using (var item = new ComScope())
            {
                Report(cancelled, progress, ScanStage.Hardware, i-1, count);
                var o = Keep(item, components.Item(i));
                string name = o.Name;
                if (selectedParts.Count == 1 && name == selectionName) continue;
                try
                {
                    bool visible = o.Visible;
                    if (visibleOnly && !visible) continue;
                    if (!o.IncludeInBom || o.ReferenceOnly || o.DisplayAsReference) continue;
                    if (o.Subassembly)
                    {
                        string reason = Excluded(o);
                        string fitting = Hardware.FamilyOf(o.OccurrenceFileName,name);
                        if (fitting == "SAE #4 straight" || fitting == "SAE #4 angle")
                        {
                            var adapter = new Hardware { Name = name, Family = fitting, Pose = Placement(o) };
                            if (reason != null) adapter.Problem = reason;
                            else
                            {
                                double x,y,z,u,v,w;
                                o.Range(out x,out y,out z,out u,out v,out w);
                                Bounds(adapter,x,y,z,u,v,w);
                            }
                            data.Parts.Add(adapter);
                        }
                        if (reason != null || (!visible && !o.Activate))
                            data.Warnings.Add(name + " - " + (reason ?? "Hidden and inactive") + ". Nested hardware was not checked.");
                        else
                        {
                            try { activation.Resolve(components,o); }
                            catch (InvalidOperationException ex)
                            {
                                data.Warnings.Add(name + " could not be checked. " + ex.Message);
                                continue;
                            }
                            ReadChildren(data, Keep(item, o.SubOccurrences), name, visible, selectedParts, solids, cancelled);
                        }
                        continue;
                    }
                    string path = o.OccurrenceFileName;
                    string file = System.IO.Path.GetFileName(path) ?? "";
                    string family = Hardware.FamilyOf(file,name);
                    bool unselected = !selectedParts.Contains(name);
                    if (family == "" && !unselected) continue;
                    var h = new Hardware { Name = name, FileName = file, Family = family };
                    if (family != "")
                    {
                        h.Pose = Placement(o);
                        data.Parts.Add(h);
                    }
                    // A broken link can still have a name, BOM entry, transform
                    // and Visible=true. Never use any of them alone as evidence.
                    // Conversely, an inactive occurrence can be fully resolved.
                    if (o.FileMissing()) h.Problem = "missing file link";
                    else if (o.IsNongraphic) h.Problem = "non-graphic component";
                    else
                    {
                        double x,y,z,u,v,w;
                        o.Range(out x, out y, out z, out u, out v, out w);
                        Bounds(h,x,y,z,u,v,w,unselected ? data : null,
                            !visibleOnly && unselected && file.EndsWith(".par",StringComparison.OrdinalIgnoreCase) && Excluded(o)==null);
                    }
                    if (family == "") continue;
                    if (h.Valid && h.LegacyFaceFamily != null && (visible || o.Activate) && Excluded(o)==null)
                        solids.ReadRingSpan(h,path,()=>activation.Resolve(components,o,true));
                    if (h.Valid && Hardware.IsPlug(family) && visible && Excluded(o)==null)
                        solids.CheckPlug(h,path,()=>activation.Resolve(components,o,true),cancelled);
                    if (!h.Valid || (family != "Transfer" && family != "Clamp")) continue;
                    if ((!visible && !o.Activate) || o.HasBodyOverride || o.IsAdjustablePart)
                    {
                        h.Problem = "show the original solid to inspect the bores";
                        continue;
                    }
                    solids.ReadBores(h,path,()=>activation.Resolve(components,o,true),cancelled);
                }
                catch (COMException ex)
                {
                    var h = data.Parts.Find(p => p.Name == name);
                    if (h != null) h.Problem = "unreadable geometry";
                    data.Warnings.Add(name + " could not be checked (" + ex.ErrorCode.ToString("X8") + ").");
                }
            }
            Report(cancelled, progress, ScanStage.Hardware, count, count);
            if (components.Count != count || !data.Plate.SamePlacement(CurrentPlacement()))
                throw new InvalidOperationException("Assembly changed during inspection. Run it again.");
            return data;
        }

        // SubOccurrence.GetMatrix already returns the assembly-space pose.
        // Applying the parent transform again would move a seal off its seat.
        static Pose HardwarePose(A.SubOccurrence child)
        {
            Array matrix = new double[16];
            child.GetMatrix(ref matrix);
            return new Pose((double[])matrix);
        }

        // An unavailable accessory should leave an explicit review and
        // allow inspection of its siblings. Do not absorb cancellation or
        // a structural change detected by the traversal itself.
        A.Occurrence ResolveHardware(Inventory data, Hardware hardware, A.SubOccurrence child, bool reuse)
        {
            try { return activation.Resolve(child,reuse); }
            catch (InvalidOperationException ex)
            {
                hardware.Problem = ex.Message;
                data.Warnings.Add(hardware.Name + " could not be checked. " + ex.Message);
                return null;
            }
        }

        void ReadChildren(Inventory data, A.SubOccurrences children, string parent, bool parentVisible,
            ISet<string> selectedParts, HardwareModels solids, Func<bool> cancelled)
        {
            if (children == null)
            {
                data.Warnings.Add(parent + " has no accessible component list. Nested hardware was not checked.");
                return;
            }
            int count = children.Count;
            for (int i=1; i<=count; ++i)
            using (var scope = new ComScope())
            {
                if (cancelled != null && cancelled()) throw new OperationCanceledException();
                string name = ChildName(parent,"Component "+i);
                Hardware h = null;
                try
                {
                    var child = Keep(scope,children.Item(i));
                    bool visible = parentVisible && child.Visible;
                    if (visibleOnly && !visible) continue;
                    if (child.ExcludeFromReports || child.DisplayAsDraftReference) continue;
                    string localName = child.Name;
                    name = ChildName(parent,localName);
                    if (selectedParts.Count == 1 && name == selectionName) continue;
                    bool unselected = !selectedParts.Contains(name);
                    string path = child.SubOccurrenceFileName;
                    string file = System.IO.Path.GetFileName(path) ?? "";
                    // Match the leaf file or local display name, never an
                    // ancestor's name. Keep the full path on every finding.
                    string family = Hardware.FamilyOf(file,localName);
                    bool container = child.Subassembly;
                    if (container && family != "SAE #4 straight" && family != "SAE #4 angle") family = "";
                    if (!container && family == "" && !unselected) continue;
                    // Check the local suppression and reference flags before
                    // counting a seal or using an unselected part as backing.
                    A.Occurrence local;
                    string reason = Excluded(child,scope,out local);
                    if (reason != null || String.IsNullOrWhiteSpace(path))
                    {
                        data.Warnings.Add(name + " could not be checked. " + (reason ?? "Missing file link") + ".");
                        continue;
                    }
                    h = new Hardware { Name = name, FileName = file, Family = family };
                    if (family != "")
                    {
                        h.Pose = HardwarePose(child);
                        data.Parts.Add(h);
                    }
                    if (!container || family != "")
                    {
                        double x,y,z,u,v,w;
                        child.Range(out x,out y,out z,out u,out v,out w);
                        // A selected solid already supplies exact mating
                        // geometry. Its box cannot stand in for another mate.
                        Bounds(h,x,y,z,u,v,w,!container && unselected ? data : null,
                            !visibleOnly && !container && unselected && file.EndsWith(".par",StringComparison.OrdinalIgnoreCase));
                    }
                    if (!container && h.Valid && h.LegacyFaceFamily != null && (visible || local.Activate))
                        solids.ReadRingSpan(h,path,()=>local.Activate ? local : ResolveHardware(data,h,child,true));
                    if (!container && (!h.Valid || (family != "Transfer" && family != "Clamp" &&
                        !Hardware.IsPlug(family)))) continue;

                    // Local occurrences provide activation and documents only.
                    // Matrices, ranges and visibility come from this instance
                    // of the complete path in the active assembly.
                    if (container)
                    {
                        if (!local.Activate)
                        {
                            if (!visible)
                            {
                                data.Warnings.Add(name + " is hidden and inactive. Nested hardware was not checked.");
                                continue;
                            }
                            if (ResolveHardware(data,h,child,false) == null) continue;
                        }
                        ReadChildren(data,Keep(scope,child.SubOccurrences),name,visible,selectedParts,solids,cancelled);
                    }
                    else if (Hardware.IsPlug(family))
                    {
                        if (visible) solids.CheckPlug(h,path,()=>local.Activate ? local :
                            ResolveHardware(data,h,child,true),cancelled);
                    }
                    else if (!visible && !local.Activate) h.Problem = "show the original solid to inspect the bores";
                    else solids.ReadBores(h,path,()=>local.Activate ? local : ResolveHardware(data,h,child,true),cancelled);
                }
                catch (COMException ex)
                {
                    if (h != null) h.Problem = "unreadable geometry";
                    data.Warnings.Add(name + " could not be checked (" + ex.ErrorCode.ToString("X8") + ").");
                }
            }
            if (children.Count != count)
                throw new InvalidOperationException("Assembly changed during inspection. Run it again.");
        }

        static void Bounds(Hardware h, double x,double y,double z,double u,double v,double w,
            Inventory unselected=null, bool pistonCandidate=false)
        {
            if (!(x < u && y < v && z < w && u-x < 1000 && v-y < 1000 && w-z < 1000))
            {
                h.Problem = "no usable solid bounds";
                return;
            }
            if (h.Ring)
            {
                // Check the actual ring center, not just a surviving assembly
                // constraint. Bounding boxes can be larger than the true OD.
                h.Center = new V(x+u,y+v,z+w) * (.5/MetresPerInch);
            }
            if (unselected==null || Hardware.IsPlug(h.Family) || (h.Ring && !pistonCandidate)) return;
            var box=new MateRange { Name=h.Name, Low=new V(x,y,z)*(1/MetresPerInch), High=new V(u,v,w)*(1/MetresPerInch) };
            // A ring may seal a piston but is never a backing component.
            if (!h.Ring) unselected.Unselected.Add(box);
            if (pistonCandidate) unselected.SupportRanges.Add(box);
        }

        static List<Surface> ReadCylinders(P.PartDocument doc, Func<bool> cancelled)
        {
            var list = new List<Surface>();
            if (doc == null) return list;
            using (var scope = new ComScope())
            {
                var models = Keep(scope, doc.Models);
                if (models.Count != 1) return list;
                var partModel = Keep(scope, models.Item(1));
                var solid = Keep(scope, partModel.Body) as G.Body;
                if (solid == null || !solid.Valid || !solid.IsSolid) return list;
                return ReadCylinders(solid,cancelled,false);
            }
        }

        static List<Surface> ReadCylinders(G.Body solid,Func<bool> cancelled,bool plug)
        {
            var list=new List<Surface>();
            using (var scope=new ComScope())
            {
                var cylinders = (G.Faces)Keep(scope, solid.Faces[G.FeatureTopologyQueryTypeConstants.igQueryCylinder]);
                int count = cylinders.Count;
                for (int i=1; i<=count; ++i)
                using (var item = new ComScope())
                {
                    if (cancelled != null && cancelled()) throw new OperationCanceledException();
                    var face = (G.Face)Keep(item, cylinders.Item(i));
                    if (plug && face.IsParamReversed) continue; // Ignore internal sockets.
                    var cylinder = (G.Cylinder)Keep(item, face.Geometry);
                    Array p = new double[3], a = new double[3], l = new double[3], h = new double[3];
                    double radius;
                    cylinder.GetCylinderData(ref p, ref a, out radius);
                    face.GetExactRange(ref l, ref h);
                    list.Add(new Surface { Kind = Surface.Cylinder, Id = face.ID,
                        Axis = Vector(a,1), Origin = Vector(p,MetresPerInch), Radius = radius/MetresPerInch,
                        Low = Vector(l,MetresPerInch), High = Vector(h,MetresPerInch) });
                }
            }
            return list;
        }
    }
}
