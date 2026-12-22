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

        internal Inventory ReadHardware(Func<bool> cancelled, Action<ScanProgress> progress, ISet<string> selectedParts=null)
        {
            if (occurrence == null) return null; // No negative assertions from a standalone plate.
            var data = new Inventory { Plate = Placement(occurrence) };
            var components = Keep(lifetime, Assembly(active).Occurrences);
            int count = components.Count;
            string selected = occurrence.Name;
            var geometry = new Dictionary<string,List<Surface>>(StringComparer.OrdinalIgnoreCase);
            var invalidPlugs = new Dictionary<string,bool>(StringComparer.OrdinalIgnoreCase);
            for (int i = 1; i <= count; ++i)
            using (var item = new ComScope())
            {
                Report(cancelled, progress, ScanStage.Hardware, i-1, count);
                var o = Keep(item, components.Item(i));
                string name = o.Name;
                if ((selectedParts == null || selectedParts.Count == 1) && name == selected) continue;
                try
                {
                    if (visibleOnly && !o.Visible) continue;
                    if (!o.IncludeInBom || o.ReferenceOnly) continue;
                    if (o.Subassembly)
                    {
                        string fitting = Hardware.Identify(name);
                        if (fitting == "SAE #4 straight" || fitting == "SAE #4 angle")
                        {
                            var adapter = new Hardware { Name = name, Family = fitting, Pose = Placement(o) };
                            if (o.FileMissing()) adapter.Problem = "missing file link";
                            else
                            {
                                double x,y,z,u,v,w;
                                o.Range(out x,out y,out z,out u,out v,out w);
                                Bounds(adapter,x,y,z,u,v,w);
                            }
                            data.Parts.Add(adapter);
                        }
                        if (o.FileMissing() || (!o.Activate && !o.Visible))
                            data.Warnings.Add(name + " is hidden and inactive or missing. Nested hardware was not checked.");
                        else
                        {
                            activation.Resolve(components,o);
                            ReadChildren(data, Keep(item, o.SubOccurrences), name, cancelled);
                        }
                        continue;
                    }
                    string file = System.IO.Path.GetFileName(o.OccurrenceFileName) ?? "";
                    string family = Hardware.Identify(file);
                    if (family == "") family = Hardware.Identify(name);
                    bool unselected = selectedParts == null || !selectedParts.Contains(name);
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
                        Bounds(h, x,y,z,u,v,w,unselected ? data : null);
                    }
                    if (family == "") continue;
                    // An imported part may have readable placement and bounds
                    // even when Solid Edge rejects the solid for face traversal.
                    // Reuse the status per model without opening hidden parts.
                    if (h.Valid && Hardware.IsPlug(family) && o.Activate && o.Visible)
                    {
                        string path = o.OccurrenceFileName;
                        if (!invalidPlugs.TryGetValue(path,out h.InvalidPlugBody))
                        {
                            var doc = Keep(item, o.OccurrenceDocument) as P.PartDocument;
                            if (doc != null)
                            {
                                var models = Keep(item,doc.Models);
                                if (models.Count == 1)
                                {
                                    var model = Keep(item,models.Item(1));
                                    var body = Keep(item,model.Body) as G.Body;
                                    h.InvalidPlugBody = body != null && !body.Valid;
                                }
                            }
                            invalidPlugs.Add(path,h.InvalidPlugBody);
                        }
                    }
                    if (!h.Valid || (family != "Transfer" && family != "Clamp")) continue;
                    if ((!o.Activate && !o.Visible) || o.HasBodyOverride || o.IsAdjustablePart)
                    {
                        h.Problem = "show the original solid to inspect the bores";
                        continue;
                    }
                    // Repeated spacers share a document, not a transform. Cache
                    // local cylinders only, then place them for each occurrence.
                    string key = o.OccurrenceFileName;
                    List<Surface> bores;
                    if (!geometry.TryGetValue(key, out bores))
                    {
                        var resolved = activation.Resolve(components,o,true);
                        var doc = Keep(item, resolved.OccurrenceDocument) as P.PartDocument;
                        bores = ReadCylinders(doc, cancelled);
                        geometry.Add(key, bores);
                    }
                    h.Bores = bores;
                }
                catch (COMException ex)
                {
                    var h = data.Parts.Find(p => p.Name == name);
                    if (h != null) h.Problem = "unreadable geometry";
                    data.Warnings.Add(name + " could not be checked (" + ex.ErrorCode.ToString("X8") + ").");
                }
            }
            Report(cancelled, progress, ScanStage.Hardware, count, count);
            if (components.Count != count || !data.Plate.SamePlacement(Placement(occurrence)))
                throw new InvalidOperationException("Assembly changed during inspection. Run it again.");
            return data;
        }

        // SubOccurrence.GetMatrix already returns the assembly-space pose.
        // Applying the parent transform again would move a seal off its seat.
        void ReadChildren(Inventory data, A.SubOccurrences children, string parent, Func<bool> cancelled)
        {
            int count = children.Count;
            for (int i=1; i<=count; ++i)
            using (var scope = new ComScope())
            {
                if (cancelled != null && cancelled()) throw new OperationCanceledException();
                var child = Keep(scope, children.Item(i));
                if (visibleOnly && !child.Visible) continue;
                string name = parent + " / " + child.Name;
                if (child.ExcludeFromReports || child.DisplayAsDraftReference) continue;
                if (child.Subassembly)
                {
                    ReadChildren(data, Keep(scope, child.SubOccurrences), name, cancelled);
                    continue;
                }
                string file = System.IO.Path.GetFileName(child.SubOccurrenceFileName) ?? "";
                string family = Hardware.Identify(file);
                var h = new Hardware { Name = name, FileName = file, Family = family };
                // Nested solids are outside the top-level passage selection.
                // Keep their ranges, but do not add uninspected transfer bores.
                if (family != "" && family != "Transfer" && family != "Clamp")
                {
                    Array m = new double[16];
                    child.GetMatrix(ref m);
                    h.Pose = new Pose((double[])m);
                    data.Parts.Add(h);
                }
                if (child.FileMissing()) h.Problem = "missing file link";
                else
                {
                    double x,y,z,u,v,w;
                    child.Range(out x,out y,out z,out u,out v,out w);
                    Bounds(h,x,y,z,u,v,w,data);
                }
            }
        }

        static void Bounds(Hardware h, double x,double y,double z,double u,double v,double w, Inventory unselected=null)
        {
            if (!(x < u && y < v && z < w && u-x < 1000 && v-y < 1000 && w-z < 1000))
                h.Problem = "no usable solid bounds";
            else if (h.Ring)
            {
                // Check the actual ring center, not just a surviving assembly
                // constraint. Bounding boxes can be larger than the true OD.
                h.Center = new V(x+u,y+v,z+w) * (.5/MetresPerInch);
                h.Span = new V(u-x,v-y,w-z) * (1/MetresPerInch);
            }
            else if (unselected != null && !Hardware.IsPlug(h.Family))
                unselected.Unselected.Add(new MateRange { Name=h.Name, Low=new V(x,y,z)*(1/MetresPerInch),
                    High=new V(u,v,w)*(1/MetresPerInch) });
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
                var cylinders = (G.Faces)Keep(scope, solid.Faces[G.FeatureTopologyQueryTypeConstants.igQueryCylinder]);
                int count = cylinders.Count;
                for (int i=1; i<=count; ++i)
                using (var item = new ComScope())
                {
                    if (cancelled != null && cancelled()) throw new OperationCanceledException();
                    var face = (G.Face)Keep(item, cylinders.Item(i));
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
