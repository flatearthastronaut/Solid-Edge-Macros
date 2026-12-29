using System;
using System.Collections.Generic;
using System.Linq;

namespace FixtureChecker
{
    internal sealed partial class TraceEngine
    {
        // A matching diameter or a ring in space cannot prove a fluid port.
        // Require the actual recess wall and the smaller bore to share the
        // two edges of the same annular floor. A blind pocket is not a feed.
        Surface SealFeed(Surface seat)
        {
            if (!seat.Inside || seat.Edges.Length!=2) return null;
            var floors=adjacent[seat].Where(f=>f.Kind==Surface.Plane && f.Edges.Length==2).ToArray();
            if (floors.Length!=1) return null;
            var inner=adjacent[floors[0]].Where(f=>f!=seat).ToArray();
            return inner.Length==1 && inner[0].Inside && seat.Coaxial(inner[0]) && inner[0].Radius<seat.Radius ?
                inner[0] : null;
        }

        bool HasSealFeed(Surface seat) { return SealFeed(seat)!=null; }

        static void PairSealMates(IEnumerable<Path> connected,Inventory hardware,HashSet<string> accessories,
            Func<string,Tuple<ScanLocation,List<Surface>>> readMate,Func<bool> cancel)
        {
            // Selected joints, overlap diagnostics, fittings, plug seats and
            // supply ports take precedence. SupportRanges contains eligible
            // unselected part occurrences, including nested instances. Skip
            // hardware with dedicated checks (rings, clamps and transfers).
            var ends=connected.Where(p=>!p.ClampPort && !p.Tube && !p.Fitting && !p.Cap)
                .SelectMany(p=>p.Ends).Where(m=>m.Flat && m.Face.Inside && m.Ring==null &&
                    m.Peer==null && m.Backing==null && m.Nearby.Count==0 &&
                    m.Path.Body.Supply(m.Face)==null && m.Path.Body.AccessSeat(m.Face)==null &&
                    !SaeLip(m.Face)).ToArray();
            if (ends.Length==0) return;
            foreach (var box in hardware.SupportRanges)
            {
                if (cancel!=null && cancel()) throw new OperationCanceledException();
                if (accessories.Contains(box.Name) || !ends.Any(m=>box.Covers(m.Point,m.Inward,m.Face.Radius,Position)))
                    continue;
                var part=readMate(box.Name);
                if (part==null) continue;
                var body=new TraceEngine(part.Item2,null) { placement=part.Item1.Placement, selection=box.Name };
                foreach (var seat in body.Paths(cancel).SelectMany(p=>p.Ends).Where(m=>m.Flat && m.Ring!=null))
                    foreach (var m in ends)
                    {
                        V d=seat.Point-m.Point;
                        if (m.Inward.Dot(seat.Inward)>-.98 || Math.Abs(d.Dot(m.Inward))>.03 ||
                            d.Radial(m.Inward)>m.Face.Radius+seat.Face.Radius) continue;
                        m.Nearby.Add(seat);
                        seat.Nearby.Add(m);
                    }
            }
            // Compare both directions before accepting a seat. Competing,
            // misaligned or blind pockets must remain visible for review.
            foreach (var m in ends.Where(e=>e.Nearby.Count==1))
            {
                var seat=m.Nearby[0];
                if (seat.Nearby.Count!=1 || (seat.Point-m.Point).Length>Position ||
                    m.Inward.Dot(seat.Inward)>-Parallel) continue;
                m.SealMate=seat;
                m.UnverifiedFeed=m.Face.Radius>=seat.Face.Radius || !seat.Path.Body.HasSealFeed(seat.Face);
            }
        }
    }
}
