using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using F = SolidEdge.Framework.Interop;

namespace FixtureChecker
{
    internal sealed partial class SolidEdgeSource
    {
        static Dictionary<string,ScanLocation> One(ScanLocation scan)
        {
            return new Dictionary<string,ScanLocation> { { scan.Selection, scan } };
        }

        // A face ID is local to a body. Two occurrences of one part have the
        // same body IDs but different transforms and assembly references.
        static ScanLocation OwnerOf(Dictionary<string,ScanLocation> scans, Surface member)
        {
            ScanLocation scan;
            if (String.IsNullOrEmpty(member.Selection) && scans.Count == 1)
                return scans.Values.First();
            if (String.IsNullOrEmpty(member.Selection) || !scans.TryGetValue(member.Selection, out scan))
                throw new InvalidOperationException("The owning component is missing from this scan. Run checks again.");
            return scan;
        }

        // Transform each face's actual local range before merging ranges.
        // The two opposite corners of a rotated box do not generally bound
        // the other six. A single combined part-local box is also invalid
        // when two components have different origins or orientations.
        internal static ZoomBox TraceBounds(Dictionary<string,ScanLocation> scans, Surface[] members)
        {
            if (members == null || members.Length == 0)
                throw new InvalidOperationException("This trace has no faces to show.");
            var low = new V(double.MaxValue, double.MaxValue, double.MaxValue);
            var high = new V(double.MinValue, double.MinValue, double.MinValue);
            foreach (var member in members)
            {
                var pose = OwnerOf(scans, member).Placement;
                for (int mask = 0; mask < 8; ++mask)
                {
                    var point = new V((mask & 1) == 0 ? member.Low[0] : member.High[0],
                        (mask & 2) == 0 ? member.Low[1] : member.High[1],
                        (mask & 4) == 0 ? member.Low[2] : member.High[2]);
                    if (pose != null) point = pose.World(point);
                    low = new V(Math.Min(low.X,point.X), Math.Min(low.Y,point.Y), Math.Min(low.Z,point.Z));
                    high = new V(Math.Max(high.X,point.X), Math.Max(high.Y,point.Y), Math.Max(high.Z,point.Z));
                }
            }
            return new ZoomBox(low.Metres(), high.Metres(), null, 0);
        }

        // One UI-thread session per preview. Load only the occurrences in
        // this result. All their highlight sets belong to the same document.
        sealed class PreviewSources : IDisposable
        {
            readonly Dictionary<string,ScanLocation> scans;
            readonly Dictionary<string,SolidEdgeSource> opened = new Dictionary<string,SolidEdgeSource>();
            readonly Dictionary<Tuple<string,int>,object> items = new Dictionary<Tuple<string,int>,object>();
            readonly ActivationScope activation = new ActivationScope();
            SolidEdgeSource mate;
            ScanLocation activeScan;

            public PreviewSources(Dictionary<string,ScanLocation> scans)
            {
                this.scans = scans;
            }

            public Tuple<string,int> Key(Surface member)
            {
                var owner=OwnerOf(scans,member);
                // One assembly override may provide many bends and bores.
                // Highlight the complete placed tube exactly once.
                return Tuple.Create(owner.Selection, owner.ExternalTube ? 0 : member.Id);
            }

            static void Verify(SolidEdgeSource source, ScanLocation scan)
            {
                source.VerifyCurrent();
                scan.Verify(source.Location(scan.Selection));
                var o = source.occurrence;
                if (o == null) return;
                if (!o.Activate || source.locals.Exists(local => !local.Activate) ||
                    (source.externalTube && source.nested.Count==0 ? !ExternalCandidate(o) : Excluded(o,source.excludedMate)!=null))
                    throw new InvalidOperationException("The selected component changed. Run checks again.");
                for (int i=0;i<source.nested.Count;++i)
                {
                    var child=source.nested[i];
                    if (source.externalTube && i==source.nested.Count-1
                        ? !ExternalChild(child) || !ExternalCandidate(source.locals[i]) : Excluded(child,source.excludedMate)!=null)
                        throw new InvalidOperationException("The selected component changed. Run checks again.");
                }
            }

            public void Verify()
            {
                foreach (var entry in opened) Verify(entry.Value, scans[entry.Key]);
            }

            public SolidEdgeSource For(Surface member)
            {
                var scan = OwnerOf(scans, member);
                SolidEdgeSource source;
                if (opened.TryGetValue(scan.Selection, out source)) return source;
                if (activeScan == null) activeScan = scan;
                if (scan.Window != activeScan.Window || scan.Document != activeScan.Document)
                    throw new InvalidOperationException("The results span different documents. Run checks again.");
                source = OpenResult(scan,activation,true,true);
                opened.Add(scan.Selection, source);
                Verify(source, scan);
                return source;
            }

            public object Item(Surface member)
            {
                object item;
                var key = Key(member);
                if (items.TryGetValue(key, out item)) return item;
                var source = For(member);
                if (source.externalTube)
                    item = source.nested.Count==0 ? (object)source.occurrence : source.nested[source.nested.Count-1];
                else item = source.FaceReference(source.Resolve(member));
                items.Add(key, item);
                return item;
            }

            // A hardware mate can be outside the selected passage scans.
            // Keep it active until its magenta highlight has been deleted.
            public void AddMate(F.HighlightSet set, IntegrityFinding hit)
            {
                mate = new SolidEdgeSource(hit.Mate.Name,activation,true,true);
                var location = mate.Location(hit.Mate.Name);
                if (location.Document != activeScan.Document || location.Window != activeScan.Window ||
                    !hit.Mate.Pose.SamePlacement(location.Placement))
                    throw new InvalidOperationException("The mating component moved. Inspect again.");
                set.Color = ColorTranslator.ToWin32(Color.Magenta);
                set.AddItem(mate.FaceReference(mate.Resolve(hit.MateFace)));
                if (set.Count != 1) throw new InvalidOperationException("Could not display the mating face.");
                mate.VerifyCurrent();
            }

            public void AddFaces(F.HighlightSet set, Surface[] members, Color color)
            {
                set.Color = ColorTranslator.ToWin32(color);
                var included = new HashSet<Tuple<string,int>>();
                foreach (var member in members)
                    if (included.Add(Key(member))) set.AddItem(Item(member));
                if (included.Count == 0 || set.Count != included.Count)
                    throw new InvalidOperationException("Solid Edge could not highlight every face. Run checks again.");
            }

            public void Dispose()
            {
                items.Clear();
                foreach (var source in opened.Values) source.Dispose();
                opened.Clear();
                if (mate!=null) mate.Dispose();
                activation.Dispose();
            }
        }
    }
}
