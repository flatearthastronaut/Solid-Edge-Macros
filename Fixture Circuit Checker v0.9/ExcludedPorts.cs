using System;
using System.Collections.Generic;
using System.Linq;

namespace FixtureChecker
{
    internal delegate List<Tuple<ScanLocation,List<Surface>>> ExcludedPortReader(IEnumerable<V> sealCenters);

    internal sealed partial class TraceEngine
    {
        // An imported body can end its modeled port at a flat drill bottom.
        // Inspect the actual opening on the mounting face, without requiring
        // the vendor to model its internal passages or paint their walls.
        static IEnumerable<Mouth> MountingPorts(ScanLocation location,List<Surface> shapes)
        {
            if (!location.ExcludedMate || location.Placement==null) yield break;
            var decks=shapes.Where(f=>f.Kind==Surface.Plane && f.Edges.Length>2)
                .SelectMany(f=>f.Edges.Select(e=>new { Edge=e, Face=f })).ToLookup(t=>t.Edge,t=>t.Face);
            var pose=location.Placement;
            foreach (var bore in shapes.Where(f=>f.Kind==Surface.Cylinder && f.Inside && f.Radius>0))
            {
                if (!RoundSection(bore,bore) || SpanAlong(bore,bore.Normal)<=.00001) continue;
                foreach (var deck in bore.Edges.SelectMany(e=>decks[e]).Distinct())
                {
                    V point,inward;
                    if (!EndPlane(deck,bore,out point,out inward)) continue;
                    // Sharing an edge and reaching the deck are both required.
                    // Do not use the origin of the untrimmed cylinder as an end.
                    if (Math.Abs((bore.Mid-point).Dot(inward)-SpanAlong(bore,inward)*.5)>Position) continue;
                    yield return new Mouth { Face=bore, Local=point, Point=pose.World(point), Flat=true,
                        Inward=pose.Rotate(inward), Path=new Path(), ExcludedPort=true };
                }
            }
        }

        static void PairExcludedPorts(IEnumerable<Path> connected,ExcludedPortReader read,Func<bool> cancel)
        {
            // Only a connected, drilled seal seat can request this extra read.
            // Give selected mates, blocked ends and conflicting joints priority.
            var seats=connected.Where(p=>!p.ClampPort && !p.Tube && !p.Fitting && !p.Cap)
                .SelectMany(p=>p.Ends).Where(m=>m.Flat && m.Ring!=null && m.Peer==null &&
                    m.Backing==null && m.SealMate==null && m.Nearby.Count==0 &&
                    m.Path.Body.HasSealFeed(m.Face)).ToArray();
            if (seats.Length==0) return;
            foreach (var part in read(seats.Select(m=>m.Point)))
            {
                if (cancel!=null && cancel()) throw new OperationCanceledException();
                foreach (var port in MountingPorts(part.Item1,part.Item2))
                    foreach (var seat in seats)
                    {
                        var d=port.Point-seat.Point;
                        if (seat.Inward.Dot(port.Inward)>-.98 || Math.Abs(d.Dot(seat.Inward))>.03 ||
                            d.Radial(seat.Inward)>seat.Face.Radius+port.Face.Radius) continue;
                        seat.Nearby.Add(port);
                        port.Nearby.Add(seat);
                    }
            }
            // Assigning Peer would join two paths. Instead, the normal
            // Joint logic verifies the ring on the selected side
            // independently, and the trace ends at the mating opening.
            foreach (var seat in seats.Where(m=>m.Nearby.Count==1))
            {
                var port=seat.Nearby[0];
                var d=port.Point-seat.Point;
                if (port.Nearby.Count!=1 || d.Length>Position || seat.Inward.Dot(port.Inward)>-Parallel) continue;
                seat.SealMate=port;
                // A larger opening may encroach on the seal. Keep a review
                // unless the port fits within the known drilled feed.
                var feed=seat.Path.Body.SealFeed(seat.Face);
                double outer=port.Face.Radius+d.Radial(seat.Inward);
                seat.UnverifiedFeed=outer>=seat.Face.Radius || outer>feed.Radius+Position;
            }
        }
    }
}
