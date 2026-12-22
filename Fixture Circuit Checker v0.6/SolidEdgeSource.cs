using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
using Hammill.Automation;
using A = SolidEdge.Assembly.Interop;
using F = SolidEdge.Framework.Interop;
using G = SolidEdge.Geometry.Interop;
using P = SolidEdge.Part.Interop;

namespace FixtureChecker
{
    // A scan owns its COM objects on one STA. All topology is part-local.
    // Only value snapshots of placements and results cross thread boundaries.
    internal sealed partial class SolidEdgeSource : IDisposable
    {
        const double MetresPerInch = .0254;
        readonly ComScope lifetime = new ComScope();
        readonly Dictionary<int, G.Face> faces = new Dictionary<int, G.Face>();
        readonly F.Application app;
        readonly object active;
        readonly A.Occurrence occurrence;
        readonly P.PartDocument part;
        readonly P.Model model;
        readonly G.Body body;
        readonly int generation;
        readonly Pose platePose;
        public string Label { get; private set; }

        // Own exactly the reference returned by each COM getter. Preserve the
        // static interop type rather than late-binding subsequent geometry calls.
        static T Keep<T>(ComScope scope, T value)
        {
            scope.Own(value);
            return value;
        }

        static F.Application Connect(ComScope scope)
        {
            try { return (F.Application)Keep(scope, Marshal.GetActiveObject("SolidEdge.Application")); }
            catch (COMException ex) { throw new InvalidOperationException("Open a part or assembly in Solid Edge first.", ex); }
        }

        static A.AssemblyDocument Assembly(object document)
        {
            var assembly = document as A.AssemblyDocument;
            if (assembly == null) throw new InvalidOperationException("Activate a part or assembly in Solid Edge.");
            if (assembly.InPlaceActivated) throw new InvalidOperationException("Finish editing in place before checking a component.");
            return assembly;
        }

        public static List<string> ListParts(Func<bool> cancelled = null, Action<ScanProgress> progress = null)
        {
            using (var scope = new ComScope())
            {
                object doc = Keep(scope, (object)Connect(scope).ActiveDocument);
                var single = doc as P.PartDocument;
                if (single != null)
                {
                    Report(cancelled, progress, ScanStage.Components, 1, 1);
                    return new List<string> { single.Name };
                }
                var occurrences = Keep(scope, Assembly(doc).Occurrences);
                var names = new List<string>();
                // Do not resolve every library component or activate hidden parts.
                int count = occurrences.Count;
                for (int i = 1; i <= count; ++i)
                using (var item = new ComScope())
                {
                    Report(cancelled, progress, ScanStage.Components, i - 1, count);
                    var occurrence = Keep(item, occurrences.Item(i));
                    // Unresolved library parts can throw E_FAIL for body
                    // properties. Only query those for the chosen occurrence.
                    string path;
                    try { path = occurrence.OccurrenceFileName; }
                    catch (COMException) { continue; }
                    if (path != null && path.EndsWith(".par", StringComparison.OrdinalIgnoreCase))
                        names.Add(occurrence.Name);
                }
                Report(cancelled, progress, ScanStage.Components, count, count);
                names.Sort(delegate(string left, string right)
                {
                    bool a = left.IndexOf("mounting plate", StringComparison.OrdinalIgnoreCase) >= 0;
                    bool b = right.IndexOf("mounting plate", StringComparison.OrdinalIgnoreCase) >= 0;
                    return a == b ? StringComparer.OrdinalIgnoreCase.Compare(left, right) : (a ? -1 : 1);
                });
                return names;
            }
        }

        public SolidEdgeSource(string selectedPart)
        {
            if (String.IsNullOrWhiteSpace(selectedPart)) throw new InvalidOperationException("Select a part first.");
            try
            {
                app = Connect(lifetime);
                active = Keep(lifetime, app.ActiveDocument);
                part = active as P.PartDocument;
                if (part != null)
                {
                    if (part.Name != selectedPart) throw new InvalidOperationException("The active part changed. Refresh the part list.");
                }
                else
                {
                    var occurrences = Keep(lifetime, Assembly(active).Occurrences);
                    occurrence = Keep(lifetime, occurrences.Item(selectedPart));
                    if (occurrence == null || occurrence.Name != selectedPart || occurrence.Subassembly || occurrence.IsNongraphic)
                        throw new InvalidOperationException("The selected component changed. Refresh the part list.");
                    if (!occurrence.Activate)
                        throw new InvalidOperationException("Activate this component in Solid Edge before scanning.");
                    if (occurrence.HasBodyOverride || occurrence.IsAdjustablePart)
                        throw new InvalidOperationException("This occurrence has assembly-specific geometry. Check it manually.");
                    platePose = Placement(occurrence);
                    part = Keep(lifetime, occurrence.OccurrenceDocument) as P.PartDocument;
                    if (part == null) throw new InvalidOperationException("Solid Edge could not resolve the selected part.");
                }
                Label = part.Name;
                var models = Keep(lifetime, part.Models);
                if (models.Count != 1) throw new InvalidOperationException("Choose a part with one solid body.");
                model = Keep(lifetime, models.Item(1));
                body = Keep(lifetime, model.Body) as G.Body;
                if (body == null || !body.Valid || !body.IsSolid)
                    throw new InvalidOperationException("The selected part has no valid solid body.");
                generation = body.UpdatesCounter;
            }
            catch { Dispose(); throw; }
        }

        // The user can switch documents while the progress callback services
        // Windows messages. Never publish measurements from a stale body.
        public void VerifyCurrent()
        {
            using (var scope = new ComScope())
            {
                if (!Object.ReferenceEquals(Keep(scope, app.ActiveDocument), active) ||
                    body.UpdatesCounter != generation || !body.Valid ||
                    (platePose != null && !platePose.SamePlacement(Placement(occurrence))))
                    throw new InvalidOperationException("The active model, plate or placement changed. Refresh and run the check again.");
            }
        }

        sealed class Owner
        {
            public string Name, Color, Thread;
            public bool Counterdrill, NativeHole;
        }

        // Features.Item returns different IDispatch interfaces (holes, patterns,
        // cuts, etc.). Some have no style or expose no surviving faces. Only
        // absent members are optional; a failed geometry read must stop the scan.
        static object Member(object feature, string name, BindingFlags flags, params object[] arguments)
        {
            try { return feature.GetType().InvokeMember(name, flags, null, feature, arguments); }
            catch (MissingMemberException) { return null; }
            catch (COMException ex)
            {
                if (ex.ErrorCode == unchecked((int)0x80020003) || ex.ErrorCode == unchecked((int)0x80020006))
                    return null; // DISP_E_MEMBERNOTFOUND / DISP_E_UNKNOWNNAME
                throw;
            }
        }

        static string Style(ComScope scope, object style)
        {
            var value = Keep(scope, style) as F.FaceStyle;
            return value == null ? "" : (value.StyleName ?? "").Trim();
        }

        // Solid Edge collections are one-based. Before fetching item i,
        // there are i - 1 completed items. Finish the stage after the loop.
        static void Report(Func<bool> cancelled, Action<ScanProgress> progress, ScanStage stage, int completed, int total)
        {
            if (cancelled != null && cancelled()) throw new OperationCanceledException();
            if (progress != null) progress(new ScanProgress(stage, completed, total));
        }

        Dictionary<int, Owner> Owners(Func<bool> cancelled, Action<ScanProgress> progress)
        {
            var owners = new Dictionary<int, Owner>();
            using (var scope = new ComScope())
            {
                var features = Keep(scope, model.Features);
                int count = features.Count;
                for (int i = 1; i <= count; ++i)
                using (var item = new ComScope())
                {
                    Report(cancelled, progress, ScanStage.Features, i - 1, count);
                    object feature = Keep(item, features.Item(i));
                    var owned = Keep(item, Member(feature, "Faces", BindingFlags.GetProperty, (int)G.FeatureTopologyQueryTypeConstants.igQueryAll)) as G.Faces;
                    if (owned == null) continue;
                    var owner = new Owner {
                        Name = Convert.ToString(Member(feature, "Name", BindingFlags.GetProperty)),
                        Color = Style(item, Member(feature, "GetStyle", BindingFlags.InvokeMethod))
                    };
                    // The port spotface and tap can belong to separate features.
                    // Keep native evidence for each face, even for unpainted taps.
                    var inputs = new List<P.Hole>();
                    if (feature is P.Hole) inputs.Add((P.Hole)feature);
                    var pattern = feature as P.UserDefinedPattern;
                    if (pattern != null)
                    {
                        // A user-defined pattern can own several original taps.
                        // A mixed group must never donate a thread to a neighbor.
                        Array seeds = new object[0];
                        pattern.GetInputFeatures(ref seeds);
                        foreach (object seed in seeds)
                        {
                            item.Own(seed);
                            if (seed is P.Hole) inputs.Add((P.Hole)seed);
                        }
                        if (inputs.Count != seeds.Length) inputs.Clear();
                    }
                    for (int index = 0; index < inputs.Count; ++index)
                    {
                        var data = (P.HoleData)Keep(item, (object)inputs[index].HoleData);
                        bool counterdrill = data.HoleType == P.FeaturePropertyConstants.igCounterdrillHole;
                        string thread;
                        try { thread = data.ThreadDescription; }
                        catch (COMException) { thread = null; }
                        owner.NativeHole = true;
                        owner.Counterdrill = counterdrill && (index == 0 || owner.Counterdrill);
                        owner.Thread = index == 0 || owner.Thread == thread ? thread : null;
                    }
                    int size = owned.Count;
                    for (int j = 1; j <= size; ++j)
                    using (var faceScope = new ComScope())
                    {
                        if (cancelled != null && cancelled()) throw new OperationCanceledException();
                        int id = ((G.Face)Keep(faceScope, owned.Item(j))).ID;
                        // A later unpainted cut can also report a face of a
                        // previously painted drill. Keep the drill's evidence.
                        if (owner.Color.Length != 0 || !owners.ContainsKey(id)) owners[id] = owner;
                    }
                }
                Report(cancelled, progress, ScanStage.Features, count, count);
            }
            return owners;
        }

        static double[] Vector(Array coordinates, double divisor)
        {
            var values = new double[3];
            for (int i = 0; i < 3; i++)
            {
                values[i] = Convert.ToDouble(coordinates.GetValue(i)) / divisor;
                if (Double.IsNaN(values[i]) || Double.IsInfinity(values[i]))
                    throw new InvalidOperationException("Solid Edge returned invalid face coordinates.");
            }
            return values;
        }

        public List<Surface> Read(Func<bool> cancelled, Action<ScanProgress> progress)
        {
            VerifyCurrent();
            var owners = Owners(cancelled, progress);
            var result = new List<Surface>();
            // Follow the SDK Part.FaceRotates sample's one-based body traversal.
            // Keep one native reference per face for the exact distance pass.
            // The circuit engine reads the detached surface data from this same
            // traversal. Disposing this source releases the entire face cache.
            var all = (G.Faces)Keep(lifetime, body.Faces[G.FeatureTopologyQueryTypeConstants.igQueryAll]);
            int count = all.Count;
            for (int i = 1; i <= count; ++i)
            using (var item = new ComScope())
            {
                Report(cancelled, progress, ScanStage.Faces, i - 1, count);
                var face = (G.Face)Keep(lifetime, all.Item(i));
                int id = face.ID;
                faces.Add(id, face);
                Owner owner;
                owners.TryGetValue(id, out owner);
                var surface = new Surface { Id = id, Color = Style(item, face.Style),
                    Feature = owner == null || String.IsNullOrEmpty(owner.Name) ? "Face " + id : owner.Name };
                if (owner != null)
                {
                    surface.Thread = owner.Thread;
                    surface.Counterdrill = owner.Counterdrill;
                    surface.NativeHole = owner.NativeHole;
                }
                if (surface.Color.Length == 0 && owner != null) surface.Color = owner.Color;
                Array low = new double[3], high = new double[3];
                face.GetExactRange(ref low, ref high);
                surface.Low = Vector(low, MetresPerInch);
                surface.High = Vector(high, MetresPerInch);
                var geometry = Keep(item, face.Geometry);
                if (geometry is G.Cylinder)
                {
                    surface.Kind = (int)G.FeatureTopologyQueryTypeConstants.igQueryCylinder;
                    Array point = new double[3], axis = new double[3];
                    double radius;
                    ((G.Cylinder)geometry).GetCylinderData(ref point, ref axis, out radius);
                    surface.Origin = Vector(point, MetresPerInch);
                    surface.Axis = Vector(axis, 1);
                    surface.Radius = radius / MetresPerInch;
                }
                else if (geometry is G.Plane) surface.Kind = (int)G.FeatureTopologyQueryTypeConstants.igQueryPlane;
                else if (geometry is G.Cone) surface.Kind = (int)G.FeatureTopologyQueryTypeConstants.igQueryCone;
                else if (geometry is G.Torus) surface.Kind = (int)G.FeatureTopologyQueryTypeConstants.igQueryTorus;

                // Include partial rings, drill tips and intersecting faces. A
                // shared topological edge survives even where full circles do not.
                var edges = (G.Edges)Keep(item, face.Edges);
                surface.Edges = new int[edges.Count];
                for (int j = 0; j < surface.Edges.Length; j++)
                    surface.Edges[j] = ((G.Edge)Keep(item, edges.Item(j + 1))).ID;
                result.Add(surface);
            }
            Report(cancelled, progress, ScanStage.Faces, count, count);
            VerifyCurrent();
            return result;
        }

        // A rectangular range includes open space beside an L-shaped
        // manifold. Test the trimmed face itself before offering a block-off.
        public bool HitFace(int id, V point, V direction)
        {
            using (var scope = new ComScope())
            {
                var p = (point+direction*.01).Metres();
                var hits = Keep(scope,body.FacesByRay[p[0],p[1],p[2],-direction.X,-direction.Y,-direction.Z]) as G._Collection;
                if (hits != null)
                    for (int i=1; i<=hits.Count; ++i)
                        if (((G.Face)Keep(scope,hits.Item(i))).ID == id) return true;
                return false;
            }
        }

        public double Distance(int firstId, int secondId)
        {
            double[] from, to;
            return Measure(faces[firstId], faces[secondId], out from, out to);
        }

        private double Measure(G.Face a, G.Face b, out double[] from, out double[] to)
        {
            Array first = new double[3], second = new double[3];
            double gap;
            part.MinimumDistance(a, b, out gap, ref first, ref second);
            if (gap < 0 || Double.IsNaN(gap) || Double.IsInfinity(gap))
                throw new InvalidOperationException("Solid Edge could not measure faces " + a.ID + " and " + b.ID + ".");
            from = (double[])first;
            to = (double[])second;
            return gap / MetresPerInch;
        }

        public void Dispose()
        {
            faces.Clear();
            lifetime.Dispose();
        }
    }
}
