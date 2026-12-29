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
    // Inactive occurrences are listed before Solid Edge exposes their
    // solids. Only these specific eligibility failures can be isolated.
    // Stale documents, changed visibility and other read failures still stop
    // the run, as does an explicit request for an unsupported part.
    internal sealed class UnsupportedSolidException : InvalidOperationException
    {
        public UnsupportedSolidException(string message) : base(message) { }
    }

    // A scan owns its COM objects on one STA. Drilled topology is part-local.
    // Only value snapshots of placements and results cross thread boundaries.
    internal sealed partial class SolidEdgeSource : IDisposable
    {
        const double MetresPerInch = .0254;
        readonly ComScope lifetime = new ComScope();
        readonly ActivationScope activation;
        readonly bool ownActivation, visibleOnly, externalTube, excludedMate;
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

        public SolidEdgeSource(string selectedPart, ActivationScope session=null, bool visibleOnly=false, bool preview=false)
            : this(selectedPart,session,visibleOnly,preview,false) { }

        // Only a verified tube or mating-port location may reopen through
        // its specialized reader. Never turn that exception into a selection.
        internal static SolidEdgeSource OpenResult(ScanLocation scan,ActivationScope session,bool visibleOnly,bool preview=false)
        {
            return new SolidEdgeSource(scan.Selection,session,visibleOnly || scan.ExternalTube || scan.ExcludedMate,
                preview || scan.ExternalTube,false,scan.ExternalTube,scan.ExcludedMate);
        }

        // Only the isolated port reader may inspect a solid which failed
        // validation. Never make it a normal scan, measurement or preview.
        readonly bool expectedValid;
        private SolidEdgeSource(string selectedPart, ActivationScope session, bool visibleOnly, bool preview,
            bool portInspection,bool externalTube=false,bool excludedMate=false)
        {
            if (String.IsNullOrWhiteSpace(selectedPart)) throw new InvalidOperationException("Select a part first.");
            selectionName = selectedPart;
            expectedValid = !portInspection;
            this.visibleOnly = visibleOnly;
            this.externalTube = externalTube;
            this.excludedMate = excludedMate;
            ownActivation = session == null;
            activation = session ?? new ActivationScope();
            try
            {
                app = Connect(lifetime);
                active = Keep(lifetime, app.ActiveDocument);
                part = active as P.PartDocument;
                if (part != null)
                {
                    if (externalTube || excludedMate || part.Name != selectedPart) throw new InvalidOperationException("The active part changed. Refresh the part list.");
                }
                else
                {
                    var occurrences = Keep(lifetime, Assembly(active).Occurrences);
                    string[] path = selectedPart.Split(new[] { PathSeparator },StringSplitOptions.None);
                    occurrence = Keep(lifetime, occurrences.Item(path[0]));
                    if (occurrence == null || occurrence.Name != path[0] || occurrence.Subassembly != (path.Length>1))
                        throw new InvalidOperationException("The selected component changed. Refresh the part list.");
                    if (externalTube && path.Length==1)
                        CheckStep(path[0],occurrence.Visible,ExternalCandidate(occurrence) ? null : "External line changed. Run checks again.");
                    else CheckStep(path[0],occurrence.Visible,Excluded(occurrence,excludedMate));
                    bool reuse = !ownActivation && !preview;
                    var resolved = path.Length==1 ? activation.Resolve(occurrences,occurrence,reuse) :
                        ResolveBranch(occurrences,path,reuse);
                    if (excludedMate && !IsExcludedMate())
                        throw new InvalidOperationException("Mating component changed. Run checks again.");
                    platePose = CurrentPlacement();
                    if (externalTube)
                    {
                        body=Keep(lifetime,(object)resolved.Body) as G.Body;
                        if (body==null || !body.IsSolid || !body.Valid)
                            throw new InvalidOperationException("External line geometry changed. Run checks again.");
                        generation=body.UpdatesCounter;
                        Label=resolved.Name;
                        return;
                    }
                    part = Keep(lifetime, resolved.OccurrenceDocument) as P.PartDocument;
                    if (part == null) throw new InvalidOperationException("Solid Edge could not resolve the selected part.");
                }
                Label = part.Name;
                var models = Keep(lifetime, part.Models);
                if (models.Count != 1) throw new UnsupportedSolidException(selectedPart+" needs one solid body.");
                model = Keep(lifetime, models.Item(1));
                body = Keep(lifetime, model.Body) as G.Body;
                if (body == null || !body.IsSolid || (expectedValid && !body.Valid))
                    throw new UnsupportedSolidException(selectedPart+" has no valid solid body in Solid Edge.");
                if (!expectedValid && body.Valid)
                    throw new InvalidOperationException("The solid changed during port inspection. Run checks again.");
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
                    body.UpdatesCounter != generation || body.Valid != expectedValid ||
                    (platePose != null && (!PathCurrent() ||
                        !platePose.SamePlacement(CurrentPlacement()))))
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

        // The assembly appearance, body finish, material and thread style
        // can be colored even on an entirely undrilled part. Read only
        // feature/face paint that differs from these local defaults.
        sealed class PartStyles
        {
            readonly HashSet<string> defaults = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            readonly HashSet<string> sampled = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            public PartStyles(P.PartDocument document, G.Body solid)
            {
                using (var scope = new ComScope())
                {
                    var bodyStyle = Keep(scope,solid.Style);
                    if (bodyStyle != null) defaults.Add(bodyStyle.StyleName);
                    foreach (var kind in new[] { P.PartBaseStylesConstants.sePartBaseStyle,
                        P.PartBaseStylesConstants.seThreadedCylindersBaseStyle })
                    {
                        F.FaceStyle baseStyle = null;
                        document.GetBaseStyle(kind,out baseStyle);
                        if (Keep(scope,baseStyle)!=null) defaults.Add(baseStyle.StyleName);
                    }
                }
            }

            static int Channel(float value)
            {
                return Math.Max(0,Math.Min(255,(int)Math.Round(255*value)));
            }

            public string Read(ComScope scope, object style)
            {
                var value = Keep(scope,style) as F.FaceStyle;
                if (value == null) return "";
                // Filter before resolving overlapping feature owners. A
                // cosmetic thread must not overwrite a painted drill.
                string name = CircuitPalette.PaintStyle(value.StyleName);
                if (name.Length == 0 || defaults.Contains(name)) return "";
                if (sampled.Add(name))
                {
                    try
                    {
                        float r,g,b;
                        value.GetDiffuse(out r,out g,out b);
                        CircuitPalette.Register(name,System.Drawing.Color.FromArgb(Channel(r),Channel(g),Channel(b)));
                    }
                    catch (COMException) { } // A missing swatch does not invalidate a named style.
                }
                return name;
            }
        }

        // Solid Edge collections are one-based. Before fetching item i,
        // there are i - 1 completed items. Finish the stage after the loop.
        static void Report(Func<bool> cancelled, Action<ScanProgress> progress, ScanStage stage, int completed, int total)
        {
            if (cancelled != null && cancelled()) throw new OperationCanceledException();
            if (progress != null) progress(new ScanProgress(stage, completed, total));
        }

        Dictionary<int, Owner> Owners(Func<bool> cancelled, Action<ScanProgress> progress, PartStyles styles)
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
                        Color = styles.Read(item, Member(feature, "GetStyle", BindingFlags.InvokeMethod))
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
            var styles = new PartStyles(part,body);
            var owners = Owners(cancelled, progress,styles);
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
                var surface = new Surface { Id = id, Color = styles.Read(item, face.Style),
                    Feature = owner == null || String.IsNullOrEmpty(owner.Name) ? "Face " + id : owner.Name };
                if (owner != null)
                {
                    surface.Thread = owner.Thread;
                    surface.Counterdrill = owner.Counterdrill;
                    surface.NativeHole = owner.NativeHole;
                }
                if (surface.Color.Length == 0 && owner != null) surface.Color = owner.Color;
                ReadShape(face,surface,item,false);
                result.Add(surface);
            }
            Report(cancelled, progress, ScanStage.Faces, count, count);
            if (result.Count==1 && (result[0].Kind==0 || result[0].Kind==8)) ReadRingProfile(result[0]);
            VerifyCurrent();
            return result;
        }

        // Both readers use the same native units, edge IDs and axis convention.
        // The optional reader never touches feature ownership, paint or styles.
        static void ReadShape(G.Face face,Surface surface,ComScope item,bool portOnly)
        {
            var geometry = Keep(item, face.Geometry);
            if (portOnly && !(geometry is G.Cylinder || geometry is G.Plane || geometry is G.Torus)) return;
            Array low = new double[3], high = new double[3];
            face.GetExactRange(ref low, ref high);
            surface.Low = Vector(low, MetresPerInch);
            surface.High = Vector(high, MetresPerInch);
            if (geometry is G.Cylinder)
            {
                // An outside painted shaft or rounded corner is not a bore.
                surface.Inside=face.IsParamReversed;
                if (!surface.Inside) surface.Color="";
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
            else if (geometry is G.Torus)
            {
                surface.Kind = (int)G.FeatureTopologyQueryTypeConstants.igQueryTorus;
                if (portOnly)
                {
                    var ring=(G.Torus)geometry;
                    Array point=new double[3],axis=new double[3];
                    ring.GetCenterPoint(ref point);
                    ring.GetAxisVector(ref axis);
                    surface.Origin=Vector(point,MetresPerInch);
                    surface.Axis=Vector(axis,1);
                    double major=ring.MajorRadius/MetresPerInch, minor=ring.MinorRadius/MetresPerInch;
                    surface.Radius=major+minor;
                    surface.RingInsideRadius=major-minor;
                    return;
                }
            }

            // Include partial rings, drill tips and intersecting faces. A
            // shared topological edge survives even where full circles do not.
            var edges = (G.Edges)Keep(item, face.Edges);
            surface.Edges = new int[edges.Count];
            for (int j = 0; j < surface.Edges.Length; j++)
                surface.Edges[j] = ((G.Edge)Keep(item, edges.Item(j + 1))).ID;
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
            return Measure(Resolve(firstId), Resolve(secondId), out from, out to);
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
            if (ownActivation) activation.Dispose();
        }
    }
}
