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
        public string Name, Reason = "";
        public string[] Colors = new string[0];
        public bool Available, NeedsActivation, Standalone, ClampPorts;
        public bool Visible = true;
        public override string ToString() { return Name; }
    }

    internal sealed partial class SolidEdgeSource
    {
        public static List<PartChoice> Discover(Func<bool> cancelled, Action<ScanProgress> progress)
        {
            var result = new List<PartChoice>();
            using (var scope = new ComScope())
            {
                var application = Connect(scope);
                object doc = Keep(scope, (object)application.ActiveDocument);
                var single = doc as P.PartDocument;
                if (single != null)
                {
                    Report(cancelled, progress, ScanStage.Components, 0, 1);
                    var part=ProbePart(single, single.Name, cancelled);
                    part.Standalone=true;
                    result.Add(part);
                    Report(cancelled, progress, ScanStage.Components, 1, 1);
                }
                else
                {
                    var occurrences = Keep(scope, Assembly(doc).Occurrences);
                    int count = occurrences.Count;
                    var cache = new Dictionary<string,PartChoice>(StringComparer.OrdinalIgnoreCase);
                    for (int i=1; i<=count; ++i)
                    using (var item = new ComScope())
                    {
                        Report(cancelled, progress, ScanStage.Components, i-1, count);
                        var o = Keep(item, occurrences.Item(i));
                        string name = o.Name;
                        try
                        {
                            string path = o.OccurrenceFileName;
                            if (String.IsNullOrWhiteSpace(path) || !path.EndsWith(".par", StringComparison.OrdinalIgnoreCase)) continue;
                            // Never open hidden geometry just to populate the picker.
                            // A manual tick may still request a hidden occurrence.
                            bool visible = o.Visible;
                            string reason = Excluded(o);
                            if (reason != null)
                            {
                                result.Add(new PartChoice { Name = name, Visible = visible, Reason = reason });
                                continue;
                            }
                            bool inactive = !o.Activate;
                            bool clamp = Hardware.FamilyOf(path,name)=="Clamp";
                            if (!visible || inactive)
                            {
                                result.Add(new PartChoice { Name=name, Available=true, Visible=visible,
                                    ClampPorts=clamp, NeedsActivation=inactive, Reason=!visible ? "Hidden in Solid Edge" : "Activates on check" });
                                continue;
                            }
                            PartChoice sample;
                            if (!cache.TryGetValue(path, out sample))
                            {
                                var part = Keep(item, (object)o.OccurrenceDocument) as P.PartDocument;
                                sample = ProbePart(part, name, cancelled);
                                if (sample.Available) cache.Add(path, sample);
                            }
                            result.Add(new PartChoice {
                                Name = name, Available = sample.Available, ClampPorts = clamp && sample.Available,
                                Colors = clamp ? new string[0] : sample.Colors,
                                Visible = true, Reason = sample.Reason
                            });
                        }
                        catch (COMException)
                        {
                            // Broken library links may throw when asked for
                            // metadata. Never let one prevent checking the rest.
                            result.Add(new PartChoice { Name = name, Reason = "Unavailable in Solid Edge" });
                        }
                    }
                    Report(cancelled, progress, ScanStage.Components, count, count);
                    if (occurrences.Count != count)
                        throw new InvalidOperationException("The assembly changed. Reload the active file.");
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

        static string Excluded(A.Occurrence o)
        {
            // Inactivity only defers the geometry read. Suppression and broken
            // links must not be undone as a side effect of running the checker.
            if (!o.IncludeInBom || o.ReferenceOnly || o.DisplayAsReference) return "Reference or excluded from BOM";
            if (o.FileMissing()) return "Missing file link";
            if (o.IsNongraphic) return "Non-graphic component";
            if (o.HasSuppressionVariable())
                using (var scope = new ComScope())
                    if (Keep(scope,o.GetSuppressionVariable()).Suppress) return "Suppressed component";
            if (o.HasBodyOverride || o.IsAdjustablePart) return "Assembly-specific geometry";
            return null;
        }

        static PartChoice ProbePart(P.PartDocument part, string name, Func<bool> cancelled)
        {
            var choice = new PartChoice { Name = name, Reason = "No accessible single solid" };
            if (part == null) return choice;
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
                        if (sample.Circuit.Length == 0) continue;
                        var faces = Keep(item, Member(feature, "Faces", BindingFlags.GetProperty,
                            (int)G.FeatureTopologyQueryTypeConstants.igQueryCylinder)) as G.Faces;
                        string color = ProbeCylinders(faces, sample.Color, styles, cancelled);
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

        static string ProbeCylinders(G.Faces faces, string inherited, PartStyles styles, Func<bool> cancelled)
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
                if (sample.Color.Length == 0) sample.Color = inherited;
                if (sample.Circuit.Length > 0 && face.IsParamReversed) return sample.Circuit;
            }
            return null;
        }
    }
}
