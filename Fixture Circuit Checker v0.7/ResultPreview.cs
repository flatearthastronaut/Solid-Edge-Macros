using System;
using System.Drawing;
using System.Collections.Generic;
using P = SolidEdge.Part.Interop;
using System.Runtime.InteropServices;
using Hammill.Automation;
using F = SolidEdge.Framework.Interop;
using G = SolidEdge.Geometry.Interop;

namespace FixtureChecker
{
    // Only value data travels from the scan STA to the form. Parasolid IDs
    // alone are unsafe after a recompute or when opening a different file.
    internal sealed class ScanLocation
    {
        public string Document, Part, Selection;
        public Pose Placement;
        public int Window, Occurrence, Generation;
        public string Family { get { return Placement==null ? "" : Hardware.FamilyOf(Part,Selection); } }

        public void Verify(ScanLocation live)
        {
            if (Window != live.Window || Occurrence != live.Occurrence || Generation != live.Generation ||
                Document != live.Document || Part != live.Part || Selection != live.Selection ||
                (Placement != null && !Placement.SamePlacement(live.Placement)))
                throw new InvalidOperationException("The active view, part or geometry changed. Reload the file and check again.");
        }
    }

    internal sealed class ZoomBox
    {
        // ZoomCamera uses meters in the active assembly coordinate system.
        public readonly double[] Center = new double[3];
        public readonly double HalfSize;
        public ZoomBox(double[] a, double[] b, double[] matrix, double radiusInches)
        {
            double squaredGap = 0;
            var mid = new double[3];
            for (int i = 0; i < 3; ++i)
            {
                mid[i] = (a[i] + b[i]) / 2;
                squaredGap += (a[i] - b[i]) * (a[i] - b[i]);
            }
            for (int i = 0; i < 3; ++i)
            {
                Center[i] = matrix == null ? mid[i] :
                    matrix[i] * mid[0] + matrix[4+i] * mid[1] + matrix[8+i] * mid[2] + matrix[12+i];
                if (double.IsNaN(Center[i]) || double.IsInfinity(Center[i]))
                    throw new InvalidOperationException("Could not locate the opening in this view.");
            }
            // Keep nearby joint geometry in view even for a tiny seal.
            double margin = .0254 * Math.Max(.62, Math.Min(1.2, 1.3 * radiusInches));
            HalfSize = margin + Math.Sqrt(squaredGap) * .75;
        }

        public void Apply(F.View view)
        {
            view.RangeZoomCamera(Center[0]-HalfSize, Center[1]-HalfSize, Center[2]-HalfSize,
                                 Center[0]+HalfSize, Center[1]+HalfSize, Center[2]+HalfSize);
        }
    }

    internal sealed class Camera
    {
        readonly double[] values = new double[10];
        readonly bool perspective;
        public Camera(F.View view)
        {
            var v = values;
            view.GetCamera(out v[0], out v[1], out v[2], out v[3], out v[4], out v[5],
                out v[6], out v[7], out v[8], out perspective, out v[9]);
        }

        public void Apply(F.View view)
        {
            var v = values;
            view.SetCamera(v[0], v[1], v[2], v[3], v[4], v[5], v[6], v[7], v[8], perspective, v[9]);
        }

        public bool Matches(Camera other)
        {
            if (perspective != other.perspective) return false;
            for (int i = 0; i < values.Length; ++i)
                if (Math.Abs(values[i] - other.values[i]) > 1e-8 * Math.Max(1, Math.Abs(values[i]))) return false;
            return true;
        }
    }

    internal sealed partial class SolidEdgeSource
    {
        public ScanLocation Location(string selection)
        {
            using (var scope = new ComScope())
            {
                var window = Keep(scope, (object)app.ActiveWindow) as F.Window;
                if (window == null) throw new InvalidOperationException("Activate the 3D model window.");
                return new ScanLocation {
                    Window = window.hWnd, Document = occurrence == null ? part.FullName : Assembly(active).FullName,
                    Part = part.FullName, Selection = selection, Generation = generation,
                    Placement = occurrence == null ? null : Placement(occurrence),
                    Occurrence = occurrence == null ? 0 : occurrence.OccurrenceID
                };
            }
        }

        private G.Face Resolve(Surface surface)
        {
            return Resolve(surface.Id);
        }

        private G.Face Resolve(int id)
        {
            G.Face face;
            if (faces.TryGetValue(id, out face)) return face;
            face = Keep(lifetime, (object)body.GetEntityByID(id)) as G.Face;
            if (face == null || face.ID != id)
                throw new InvalidOperationException("This face is no longer available. Run the check again.");
            faces.Add(id, face);
            return face;
        }

        private ZoomBox Locate(Finding hit)
        {
            G.Face a = Resolve(hit.First), b = Resolve(hit.Second);
            double[] first, second;
            if (hit.Gap.HasValue)
            {
                double gap = Measure(a, b, out first, out second);
                if (Math.Abs(gap - hit.Gap.Value) > .000001)
                    throw new InvalidOperationException("The clearance changed. Run the check again.");
            }
            else
            {
                // Unmeasured rows have no reliable witness points. Fit both
                // face ranges for context without inventing a measurement.
                first = new double[3];
                second = new double[3];
                for (int i = 0; i < 3; ++i)
                {
                    first[i] = Math.Min(hit.First.Low[i], hit.Second.Low[i]) * MetresPerInch;
                    second[i] = Math.Max(hit.First.High[i], hit.Second.High[i]) * MetresPerInch;
                }
            }
            return Box(first, second, Math.Max(hit.First.Radius, hit.Second.Radius));
        }

        // Individual joint rows focus on the meeting point in the first
        // component's coordinates, not on the extent of both deep drills.
        private ZoomBox Locate(IntegrityFinding hit)
        {
            var focus = hit.Focus.Metres();
            double radius = hit.Against == null ? hit.First.Radius : Math.Max(hit.First.Radius, hit.Against.Radius);
            return Box(focus, focus, radius);
        }

        // This conversion applies to a single component. Full traces use
        // TraceBounds, which has already applied every occurrence transform.
        private ZoomBox Box(double[] lo, double[] hi, double radius)
        {
            Array matrix = null;
            if (occurrence != null)
            {
                matrix = new double[16];
                occurrence.GetMatrix(ref matrix);
            }
            return new ZoomBox(lo, hi, (double[])matrix, radius);
        }

        // Highlight the actual gland or feed in the specific mating occurrence.
        // Selecting by filename alone would confuse two copies of one spacer.
        private void AddMate(F.HighlightSet set, IntegrityFinding hit)
        {
            var assembly = Assembly(active);
            var parts = Keep(lifetime, assembly.Occurrences);
            var mate = Keep(lifetime, parts.Item(hit.Mate.Name));
            if (mate == null || !mate.Visible || mate.FileMissing() ||
                mate.HasBodyOverride || mate.IsAdjustablePart)
                throw new InvalidOperationException("Show " + hit.Mate.Name + " and inspect again.");
            activation.Resolve(parts,mate);
            if (!hit.Mate.Pose.SamePlacement(Placement(mate)))
                throw new InvalidOperationException("The mating component moved. Inspect again.");
            var doc = (P.PartDocument)Keep(lifetime, mate.OccurrenceDocument);
            var models = Keep(lifetime, doc.Models);
            var model = Keep(lifetime, models.Item(1));
            var solid = (G.Body)Keep(lifetime, model.Body);
            var face = Keep(lifetime, (object)solid.GetEntityByID(hit.MateFace)) as G.Face;
            if (face == null || face.ID != hit.MateFace)
                throw new InvalidOperationException("The mating feature changed. Inspect again.");
            var item = Keep(lifetime, (object)assembly.CreateReference(mate, face));
            set.Color = ColorTranslator.ToWin32(Color.Magenta);
            set.AddItem(item);
            if (set.Count != 1) throw new InvalidOperationException("Could not display the mating face.");
        }

        // A preview is created and destroyed entirely on the form STA. Never
        // use SelectSet or clear other macros' highlights. The view is retained
        // only while inspecting so that cleanup targets the correct window.
        internal sealed class Preview : IDisposable
        {
            readonly PreviewSources sources;
            readonly F.View view;
            readonly F.HighlightSet passage, other;
            readonly Camera original;
            Camera applied;
            bool disposed;

            public Preview(ScanLocation scan, Finding hit, Camera startingView)
                : this(One(scan), startingView, hit, null) { }

            public Preview(ScanLocation scan, IntegrityFinding hit, Camera startingView)
                : this(One(scan), startingView, null, hit) { }

            public Preview(Dictionary<string,ScanLocation> scans, Finding hit, Camera startingView)
                : this(scans, startingView, hit, null) { }

            public Preview(Dictionary<string,ScanLocation> scans, IntegrityFinding hit, Camera startingView)
                : this(scans, startingView, null, hit) { }

            // Both tabs share a single camera history and cleanup path. The
            // caller passes the first camera forward when replacing a preview.
            private Preview(Dictionary<string,ScanLocation> scans, Camera startingView,
                Finding clearance, IntegrityFinding check)
            {
                var first = clearance != null ? clearance.First : (check == null ? null : check.First);
                if (first == null)
                    throw new InvalidOperationException("There is no face to show for this result.");
                sources = new PreviewSources(scans);
                try
                {
                    var source = sources.For(first);
                    var window = (F.Window)Keep(source.lifetime, (object)source.app.ActiveWindow);
                    view = Keep(source.lifetime, window.View);
                    ZoomBox range;
                    if (clearance != null)
                    {
                        // MinimumDistance operates in one part's coordinates.
                        // Never resolve a foreign ID on this part by accident.
                        if (sources.For(clearance.Second) != source)
                            throw new InvalidOperationException("Clearance measurements require two faces on one part.");
                        range = source.Locate(clearance);
                    }
                    else range = check.Check == "Trace" ? TraceBounds(scans, check.Members) : source.Locate(check);
                    var sets = Keep(source.lifetime, source.occurrence == null ?
                        source.part.HighlightSets : Assembly(source.active).HighlightSets);
                    passage = Keep(source.lifetime, sets.Add());
                    if (clearance != null)
                    {
                        sources.AddFaces(passage, clearance.FirstFaces, Color.Cyan);
                        other = Keep(source.lifetime, sets.Add());
                        sources.AddFaces(other, clearance.SecondFaces, Color.Magenta);
                    }
                    else if (check.Check == "Trace")
                    {
                        sources.AddFaces(passage, check.Members, Color.Yellow);
                    }
                    else if (check.Against != null)
                    {
                        // Assign each side exactly one color even when both
                        // surfaces also occur in the row's path membership.
                        sources.AddFaces(passage, new[] { first }, Color.Cyan);
                        other = Keep(source.lifetime, sets.Add());
                        sources.AddFaces(other, new[] { check.Against }, Color.Magenta);
                    }
                    else
                    {
                        sources.AddFaces(passage, check.Members ?? new[] { first }, Color.Cyan);
                        if (check.Mate != null)
                        {
                            other = Keep(source.lifetime, sets.Add());
                            source.AddMate(other, check);
                        }
                    }
                    sources.Verify();
                    original = startingView ?? new Camera(view);
                    range.Apply(view);
                    view.Update();
                    passage.Draw();
                    if (other != null) other.Draw();
                    applied = new Camera(view);
                }
                catch
                {
                    Close(true);
                    throw;
                }
            }

            public Camera StartingView { get { return original; } }

            private static void Delete(F.HighlightSet set)
            {
                if (set == null) return;
                try { set.Delete(); }
                catch (COMException) { } // Document may already have closed.
                catch (InvalidComObjectException) { }
            }

            public void Close(bool restore)
            {
                if (disposed) return;
                disposed = true;
                try
                {
                    Delete(other);
                    Delete(passage);
                    if (view != null)
                    {
                        if (restore && original != null) original.Apply(view);
                        view.Update();
                    }
                }
                catch (COMException) { }
                catch (InvalidComObjectException) { }
                finally { sources.Dispose(); }
            }

            public void Dispose()
            {
                // Automatic cleanup respects a later manual pan or rotation.
                bool restore = false;
                if (!disposed && applied != null)
                {
                    try { restore = applied.Matches(new Camera(view)); }
                    catch (COMException) { }
                    catch (InvalidComObjectException) { }
                }
                Close(restore);
            }
        }
    }
}
