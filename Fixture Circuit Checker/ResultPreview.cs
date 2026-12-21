using System;
using System.Drawing;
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
        public int Window, Occurrence, Generation;

        public void Verify(ScanLocation live)
        {
            if (Window != live.Window || Occurrence != live.Occurrence || Generation != live.Generation ||
                Document != live.Document || Part != live.Part || Selection != live.Selection)
                throw new InvalidOperationException("The active view, part or geometry changed. Reload the file and check again.");
        }
    }

    internal sealed class ZoomBox
    {
        // The part's native closest points and the occurrence matrix use meters.
        // Use the actual world-space midpoint, rather than fitting full lengths
        // of two deep drills that may run across the entire plate.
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
                    throw new InvalidOperationException("Could not locate the clearance in this view.");
            }
            // Leave context around a zero-gap contact, while limiting the
            // influence of large pocket radii on a local inspection.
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
                    Occurrence = occurrence == null ? 0 : occurrence.OccurrenceID
                };
            }
        }

        private G.Face Resolve(Surface surface)
        {
            G.Face face;
            if (faces.TryGetValue(surface.Id, out face)) return face;
            face = Keep(lifetime, (object)body.GetEntityByID(surface.Id)) as G.Face;
            if (face == null || face.ID != surface.Id)
                throw new InvalidOperationException("This face is no longer available. Run the check again.");
            faces.Add(surface.Id, face);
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
            Array matrix = null;
            if (occurrence != null)
            {
                matrix = new double[16];
                occurrence.GetMatrix(ref matrix);
            }
            double radius = Math.Max(hit.First.Radius, hit.Second.Radius);
            return new ZoomBox(first, second, (double[])matrix, radius);
        }

        // The highlights live on the active document. Assembly references are
        // occurrence-specific, including when multiple copies share one file.
        private void AddFaces(F.HighlightSet set, Surface[] members, Color color)
        {
            set.Color = ColorTranslator.ToWin32(color);
            foreach (var member in members)
            {
                var face = Resolve(member);
                object item = occurrence == null ? (object)face :
                    Keep(lifetime, (object)Assembly(active).CreateReference(occurrence, face));
                set.AddItem(item);
            }
            if (set.Count != members.Length)
                throw new InvalidOperationException("Solid Edge could not show all faces of this feature. Run the check again.");
        }

        // A preview is created and destroyed entirely on the form STA. Never
        // use SelectSet or clear other macros' highlights. The view is retained
        // only while inspecting so that cleanup targets the correct window.
        internal sealed class Preview : IDisposable
        {
            readonly SolidEdgeSource source;
            readonly F.View view;
            readonly F.HighlightSet passage, other;
            readonly Camera original;
            Camera applied;
            bool disposed;
            public Preview(ScanLocation scan, Finding hit, Camera startingView)
            {
                source = new SolidEdgeSource(scan.Selection);
                try
                {
                    scan.Verify(source.Location(scan.Selection));
                    if (source.occurrence != null && !source.occurrence.Visible)
                        throw new InvalidOperationException("Show the selected part in Solid Edge before inspecting it.");
                    var window = (F.Window)Keep(source.lifetime, (object)source.app.ActiveWindow);
                    view = Keep(source.lifetime, window.View);
                    var range = source.Locate(hit);
                    var sets = Keep(source.lifetime, source.occurrence == null ?
                        source.part.HighlightSets : Assembly(source.active).HighlightSets);
                    passage = Keep(source.lifetime, sets.Add());
                    source.AddFaces(passage, hit.FirstFaces, Color.Cyan);
                    other = Keep(source.lifetime, sets.Add());
                    source.AddFaces(other, hit.SecondFaces, Color.Magenta);
                    source.VerifyCurrent();
                    original = startingView ?? new Camera(view);
                    range.Apply(view);
                    view.Update();
                    passage.Draw();
                    other.Draw();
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
                finally { source.Dispose(); }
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
