using System;
using System.Collections.Generic;
using System.Linq;

namespace FixtureChecker
{
    internal sealed partial class TraceEngine
    {
        internal const double DefaultSensingDiameter=.0625;
        internal const string SensingCheck="Air sensing outlet";

        // Classify the opening, never the feature. On a short stop both ends
        // can share one cylindrical face, with the recess in the fixture.
        static void IdentifySensingOutlets(List<Path> network,List<TraceEngine> solids,double limit,
            Func<Surface,V,V,bool> hasFace,Func<bool> cancel)
        {
            foreach (var path in network)
            {
                if (cancel!=null && cancel()) throw new OperationCanceledException();
                if (path.Tube || path.Fitting || path.ClampPort || path.Chambers.Count!=0 ||
                    path.Ends.Count!=2 || path.Ends.Count(m=>m.OpenJoin)!=1) continue;
                var inlet=path.Ends.First(m=>m.OpenJoin);
                var exit=path.Ends.First(m=>m!=inlet);
                var feed=inlet.Peer;
                if (!inlet.Flat || !feed.Flat || !exit.Flat || !feed.Face.Inside ||
                    feed.Path.Tube || feed.Path.Fitting || feed.Path.ClampPort ||
                    (inlet.Ring==null)==(feed.Ring==null) || exit.Ring!=null ||
                    exit.Nearby.Count!=0 || exit.Peer!=null || exit.SealMate!=null ||
                    exit.Backing!=null || exit.AlignedRecess!=null) continue;
                var seat=inlet.Ring!=null ? inlet : feed;
                var plain=seat==inlet ? feed : inlet;
                if (!seat.Path.Body.HasSealFeed(seat.Face) || plain.Face.Radius>=seat.Face.Radius ||
                    !SensingBore(path,inlet,exit,limit)) continue;

                // An apparently free end can face a solid surface. Use the
                // existing trimmed-face query, not a rectangular extent alone.
                if (hasFace!=null && solids.Any(b=>b!=path.Body && b.PossibleBacking(exit,hasFace)!=null))
                    continue;
                path.SensingExit=exit;
                // A plain tip can take its identity from one directly connected
                // feed. Mixed colors still require the usual cross-feed review.
                var color=ColorLabel(feed.Path.Faces.Where(f=>f.Kind==Surface.Cylinder));
                if (color!="" && !color.Contains(" + ") &&
                    path.Faces.All(f=>f.Circuit=="" || f.Circuit==color)) path.SensingColor=color;
            }
        }

        static bool SensingBore(Path path,Mouth inlet,Mouth exit,double limit)
        {
            var tip=exit.Face;
            // Use the measured diameter rather than a nominal-hole matching
            // tolerance. The epsilon only covers inch/metre round-off.
            if (tip.Radius<=0 || 2*tip.Radius>limit+1e-12 || inlet.Inward.Dot(exit.Inward)>-Parallel ||
                (exit.Point-inlet.Point).Dot(inlet.Inward)<=0 || SaeLip(tip) ||
                path.Body.AccessSeat(tip)!=null || path.Body.Supply(tip)!=null) return false;
            // Shared edges establish continuity. Accept a straight bore or
            // successively smaller coaxial steps, never threads, branches,
            // side breakouts or a small opening into an arbitrary cavity.
            var axis=exit.Local-inlet.Local;
            double previous=Double.PositiveInfinity;
            foreach (var face in path.Faces.OrderBy(f=>(f.Mid-inlet.Local).Dot(axis)))
            {
                if (face.Edges.Length!=2) return false;
                if (face.Kind==Surface.Plane || face.Kind==Surface.Cone) continue;
                if (!face.Inside || !tip.Coaxial(face) || face.Radius>previous+1e-10 ||
                    face.Counterdrill || !String.IsNullOrWhiteSpace(face.Thread)) return false;
                previous=face.Radius;
            }
            return true;
        }

        static bool ReportSensingOutlet(Path path,bool includeHardware)
        {
            var exit=path.SensingExit;
            var inlet=path.Ends.First(m=>m!=exit);
            var seat=inlet.Ring!=null ? inlet : inlet.Peer;
            // Joint owns the O-ring and its error. Never claim a second ring
            // or mark a failed joint as a verified delivery.
            if (includeHardware && !seat.SealMatched) return false;
            string detail=String.Format("Open sensing tip, Ø{0:0.0000####} in. ",2*exit.Face.Radius)+
                (includeHardware ? "Fixture-side O-ring matched." : "Seal recess aligned. Hardware not checked.");
            bool inferred=exit.Face.Circuit=="" && path.SensingColor!=null;
            if (inferred) detail+=" Color from the fixture feed.";
            var row=path.Body.Add("Matched",SensingCheck,exit.Face,detail);
            if (inferred) row.SensingFeedColor=path.SensingColor;
            row.Focus=exit.Local;
            return true;
        }
    }
}
