using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
using Hammill.Automation;
using A = SolidEdge.Assembly.Interop;
using G = SolidEdge.Geometry.Interop;
using P = SolidEdge.Part.Interop;

namespace FixtureChecker
{
    // Detached picker data. A positive result is one sample of a recognized
    // cylinder, not an inventory of all the colors found by the full scanner.
    internal sealed class PartChoice
    {
        public string Name, Reason = "", SourceFile;
        public bool UnsupportedSolid;
        public string[] Colors = new string[0];
        public bool Available, NeedsActivation, Standalone, ClampPorts;
        public bool Visible = true;
        public override string ToString() { return Name; }
    }

    internal sealed partial class SolidEdgeSource
    {
        public static List<PartChoice> Discover(Func<bool> cancelled, Action<ScanProgress> progress,
            Action<string> reportDocument=null)
        {
            var result = new List<PartChoice>();
            using (var scope = new ComScope())
            {
                var application = Connect(scope);
                object doc = Keep(scope, (object)application.ActiveDocument);
                var single = doc as P.PartDocument;
                if (single != null)
                {
                    if(reportDocument!=null) reportDocument(single.Name);
                    Report(cancelled, progress, ScanStage.Components, 0, 1);
                    var part=ProbePart(single, single.Name, cancelled);
                    part.Standalone=true;
                    result.Add(part);
                    Report(cancelled, progress, ScanStage.Components, 1, 1);
                }
                else
                {
                    var assembly = Assembly(doc);
                    if(reportDocument!=null) reportDocument(assembly.Name);
                    var occurrences = Keep(scope, assembly.Occurrences);
                    using (var activation = new ActivationScope())
                    {
                        var picker = new PickerInventory { Choices=result, Cancelled=cancelled, Progress=progress, Activation=activation };
                        picker.Read(occurrences);
                    }
                }
                if (!Object.ReferenceEquals(doc, Keep(scope, (object)application.ActiveDocument)))
                    throw new InvalidOperationException("The active document changed. Reload the active file.");
            }
            // The clamp family nominates a possible endpoint only. Its inlet
            // geometry and mating position must still agree during the scan.
            result.Sort(delegate(PartChoice a, PartChoice b) {
                int availability = b.Available.CompareTo(a.Available);
                if (availability != 0) return availability;
                int colored = b.Colors.Length.CompareTo(a.Colors.Length);
                return colored != 0 ? colored : StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name);
            });
            return result;
        }

        // Each row identifies one occurrence in the active assembly. Only
        // validated, part-local color samples can be shared between instances.
        sealed class PickerInventory
        {
            public List<PartChoice> Choices;
            public Func<bool> Cancelled;
            public Action<ScanProgress> Progress;
            public ActivationScope Activation;
            readonly Dictionary<string,PartChoice> samples = new Dictionary<string,PartChoice>(StringComparer.OrdinalIgnoreCase);

            public void Read(A.Occurrences root, A.SubOccurrences children=null, string parent=null,
                bool parentVisible=true, bool needsParent=false)
            {
                int count = children==null ? root.Count : children.Count;
                // Counts describe the current collection. Name the parent so
                // the timeline keeps moving inside a large subassembly.
                Action<ScanProgress> update = Progress;
                if (parent!=null && Progress!=null)
                    update = p => { p.Part=parent; Progress(p); };
                for (int i=1; i<=count; ++i)
                using (var item = new ComScope())
                {
                    Report(Cancelled,update,ScanStage.Components,i-1,count);
                    string name = children==null ? "Component "+i : ChildName(parent,"Component "+i);
                    bool visible = parentVisible;
                    try
                    {
                        var top = children==null ? Keep(item,root.Item(i)) : null;
                        var child = children==null ? null : Keep(item,children.Item(i));
                        if (top==null && child==null)
                        {
                            Choices.Add(new PartChoice { Name=name, Visible=visible, Reason="Unresolved component" });
                            continue;
                        }
                        string localName = child==null ? top.Name : child.Name;
                        name = child==null ? localName : ChildName(parent,localName);
                        visible = parentVisible && (child==null ? top.Visible : child.Visible);
                        bool container = child==null ? top.Subassembly : child.Subassembly;
                        string path = child==null ? top.OccurrenceFileName : child.SubOccurrenceFileName;
                        if (!container && (String.IsNullOrWhiteSpace(path) ||
                            !path.EndsWith(".par",StringComparison.OrdinalIgnoreCase))) continue;

                        A.Occurrence local=top;
                        string reason = child==null ? Excluded(top) : Excluded(child,item,out local);
                        if (reason!=null)
                        {
                            // Disabled copies still belong to the same file
                            // group. Keep excluded subassemblies separate.
                            Choices.Add(new PartChoice { Name=name, SourceFile=container ? null : path,
                                Visible=visible, Reason=reason });
                            continue;
                        }
                        // ThisAsOccurrence belongs to the immediate assembly.
                        // Visibility and descendants must use the active assembly
                        // path, especially for repeated instances of that assembly.
                        bool inactive = !local.Activate;
                        if (container)
                        {
                            if (inactive && !visible)
                            {
                                Choices.Add(new PartChoice { Name=name, Visible=false,
                                    Reason="Show this inactive subassembly to list its parts" });
                                continue;
                            }
                            // Resolve only containers needed for traversal. The
                            // scope restores them after releasing all descendants,
                            // including when cancellation interrupts the walk.
                            if (inactive)
                            {
                                try
                                {
                                    if (child==null) Activation.Resolve(root,top);
                                    else Activation.Resolve(child);
                                }
                                catch (InvalidOperationException ex)
                                {
                                    Choices.Add(new PartChoice { Name=name, Visible=visible, Reason=ex.Message });
                                    continue;
                                }
                            }
                            var nested = Keep(item,child==null ? top.SubOccurrences : child.SubOccurrences);
                            if (nested==null)
                                Choices.Add(new PartChoice { Name=name, Visible=visible, Reason="Unavailable subassembly" });
                            else Read(root,nested,name,visible,needsParent || inactive);
                            continue;
                        }

                        bool clamp = Hardware.FamilyOf(path,localName)=="Clamp";
                        if (!visible || inactive)
                        {
                            Choices.Add(new PartChoice { Name=name, SourceFile=path, Available=true, Visible=visible, ClampPorts=clamp,
                                NeedsActivation=needsParent || inactive, Reason=!visible ? "Hidden in Solid Edge" : "Activates on check" });
                            continue;
                        }
                        PartChoice sample;
                        if (!samples.TryGetValue(path,out sample))
                        {
                            object doc = child==null ? (object)top.OccurrenceDocument : (object)child.SubOccurrenceDocument;
                            sample = ProbePart(Keep(item,doc) as P.PartDocument,name,Cancelled);
                            if (sample.Available) samples.Add(path,sample);
                        }
                        Choices.Add(new PartChoice { Name=name, SourceFile=path, Available=sample.Available,
                            UnsupportedSolid=sample.UnsupportedSolid, NeedsActivation=needsParent,
                            ClampPorts=clamp && sample.Available, Colors=clamp ? new string[0] : sample.Colors, Reason=sample.Reason });
                    }
                    catch (COMException)
                    {
                        // Broken components can fail even during metadata reads.
                        Choices.Add(new PartChoice { Name=name, Visible=visible, Reason="Unavailable in Solid Edge" });
                    }
                }
                Report(Cancelled,update,ScanStage.Components,count,count);
                if ((children==null ? root.Count : children.Count)!=count)
                    throw new InvalidOperationException("The assembly changed. Reload the active file.");
            }
        }

        // Only the isolated mating-port lookup may relax BOM membership.
        // Even in that lookup, a reference or suppressed component is never
        // evidence of a connection. The picker retains its normal filters.
        static string Excluded(A.Occurrence o,bool allowBomExclusion=false)
        {
            // Inactivity only defers the geometry read. Suppression and broken
            // links must not be undone as a side effect of running the checker.
            if ((!allowBomExclusion && !o.IncludeInBom) || o.ReferenceOnly || o.DisplayAsReference) return "Reference or excluded from BOM";
            if (o.FileMissing()) return "Missing file link";
            if (o.IsNongraphic) return "Non-graphic component";
            if (o.HasSuppressionVariable())
                using (var scope = new ComScope())
                    if (Keep(scope,o.GetSuppressionVariable()).Suppress) return "Suppressed component";
            if (o.Subassembly) return o.UseSimplified ? "Simplified subassembly" : null;
            if (o.HasBodyOverride || o.IsAdjustablePart) return "Assembly-specific geometry";
            return null;
        }

        static string Excluded(A.SubOccurrence child,bool allowBomExclusion=false)
        {
            A.Occurrence local;
            using (var scope = new ComScope()) return Excluded(child,scope,out local,allowBomExclusion);
        }

        static string Excluded(A.SubOccurrence child, ComScope scope, out A.Occurrence local,bool allowBomExclusion=false)
        {
            local=null;
            if ((!allowBomExclusion && child.ExcludeFromReports) || child.DisplayAsDraftReference) return "Reference or excluded from BOM";
            if (child.FileMissing()) return "Missing file link";
            if (child.UseSimplified) return "Simplified geometry";
            if (!child.Subassembly && (child.HasBodyOverride || child.IsAdjustablePart)) return "Assembly-specific geometry";
            // Suppression and non-graphic flags live on the local occurrence.
            // Check these before resolving anything inactive.
            local = Keep(scope,(A.Occurrence)child.ThisAsOccurrence);
            return local==null ? "Unresolved component" : Excluded(local,allowBomExclusion);
        }

        static PartChoice ProbePart(P.PartDocument part, string name, Func<bool> cancelled)
        {
            var choice = new PartChoice { Name = name, Reason = "No accessible single solid" };
            if (part == null) return choice;
            choice.UnsupportedSolid = true;
            using (var scope = new ComScope())
            {
                var models = Keep(scope, part.Models);
                if (models.Count != 1) return choice;
                var model = Keep(scope, models.Item(1));
                var body = Keep(scope, model.Body) as G.Body;
                if (body == null || !body.IsSolid) return choice;
                if (!body.Valid)
                {
                    choice.Reason = "Invalid solid in Solid Edge";
                    return choice;
                }
                choice.Available = true;
                choice.UnsupportedSolid = false;
                choice.Reason = "";
                var styles = new PartStyles(part,body);
                string color = ProbeFeatures(model, styles, cancelled);
                if (color == null)
                {
                    // Face-only paint is legal. At most scan cylindrical
                    // faces, without any bounds, edges, thread or geometry
                    // calls. Stop immediately at the first recognized face.
                    var faces = Keep(scope, (object)body.Faces[G.FeatureTopologyQueryTypeConstants.igQueryCylinder]) as G.Faces;
                    color = ProbeCylinders(faces, "", styles, cancelled);
                }
                if (color != null) choice.Colors = new[] { color };
                return choice;
            }
        }

        static string ProbeFeatures(P.Model model, PartStyles styles, Func<bool> cancelled)
        {
            using (var scope = new ComScope())
            {
                var features = Keep(scope, model.Features);
                var sample = new Surface { Kind = Surface.Cylinder };
                // Passage drills tend to be later than the base stock. Check
                // the feature style before doing even one face query, and
                // require a surviving cylinder before accepting that color.
                for (int i=features.Count; i>=1; --i)
                using (var item = new ComScope())
                {
                    if (cancelled != null && cancelled()) throw new OperationCanceledException();
                    object feature = Keep(item, features.Item(i));
                    try
                    {
                        sample.Color = styles.Read(item, Member(feature, "GetStyle", BindingFlags.InvokeMethod));
                        bool mirrored=sample.Circuit.Length==0 && IsMirror(feature);
                        if (sample.Circuit.Length==0 && !mirrored) continue;
                        var faces = Keep(item, Member(feature, "Faces", BindingFlags.GetProperty,
                            (int)G.FeatureTopologyQueryTypeConstants.igQueryCylinder)) as G.Faces;
                        string color = ProbeCylinders(faces, sample.Color, styles, cancelled,mirrored);
                        if (color != null) return color;
                    }
                    catch (COMException) { } // Some suppressed features have no topology.
                    catch (TargetInvocationException ex)
                    {
                        if (!(ex.InnerException is COMException)) throw;
                    }
                }
            }
            return null;
        }

        static string ProbeCylinders(G.Faces faces, string inherited, PartStyles styles, Func<bool> cancelled,
            bool mirrored=false)
        {
            if (faces == null) return null;
            int count = faces.Count;
            var sample = new Surface { Kind = Surface.Cylinder };
            for (int i=1; i<=count; ++i)
            using (var item = new ComScope())
            {
                if (cancelled != null && cancelled()) throw new OperationCanceledException();
                var face = (G.Face)Keep(item, faces.Item(i));
                sample.Color = styles.Read(item, face.Style);
                if (sample.Color.Length==0)
                {
                    if (!NeedsDisplayPaint(inherited,mirrored,true) || !face.IsParamReversed) continue;
                    sample.Color=styles.DisplayedPaint(face.ID,inherited,cancelled);
                    if (sample.Circuit.Length>0) return sample.Circuit;
                }
                else if (face.IsParamReversed) return sample.Circuit;
            }
            return null;
        }
    }
}
