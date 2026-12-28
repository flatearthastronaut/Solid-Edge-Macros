using System;
using System.Collections.Generic;
using System.Linq;

namespace FixtureChecker
{
    // An invalid component contributes only a potential inlet at a specific
    // assembly position. It cannot supply a trace, seal, clearance or preview.
    internal sealed class PortRecess
    {
        public ScanLocation Location;
        public V Point, Inward;
        public double OpeningRadius;
        public int FaceId;
    }

    internal sealed partial class TraceEngine
    {
        // Recognize the local cross section of an integrated face seal.
        // A washer, circular fillet or counterbored screw hole alone is not
        // evidence. The turned seal must surround the axis, extend out to
        // the mounting plane and sit inside a full circular recess. A tangent
        // seal and wall in a supplier model need not share a native edge.
        static bool RingInRecess(Surface ring,Surface wall,V mouth,V inward,double depth)
        {
            if (!(ring.RingInsideRadius>0 && ring.RingInsideRadius<ring.Radius &&
                Math.Abs(ring.Normal.Dot(inward))>=Parallel && RoundSection(ring,wall))) return false;
            double radial=(ring.Point-mouth).Radial(inward);
            double center=(ring.Point-mouth).Dot(inward);
            double half=SpanAlong(ring,inward)*.5;
            double mid=(ring.Mid-mouth).Dot(inward);
            int transverse=(LatheAxis(wall.Normal)+1)%3;
            return radial<=Position && center>0 && center<depth &&
                ring.Radius+radial<=wall.Radius+Position &&
                Math.Abs(ring.High[transverse]-ring.Low[transverse]-2*ring.Radius)<=Position &&
                mid-half<=Position && mid+half>=depth-Position && mid+half<=depth+Position;
        }

        internal static IEnumerable<PortRecess> PortRecesses(List<Surface> faces,ScanLocation location)
        {
            var rings=faces.Where(s=>s.Kind==8 && s.RingInsideRadius>0).ToArray();
            if (rings.Length==0) yield break;
            var decks=faces.Where(s=>s.Kind==Surface.Plane && s.Edges.Length>2)
                .SelectMany(s=>s.Edges.Select(e=>new { Edge=e, Plane=s })).ToLookup(x=>x.Edge,x=>x.Plane);
            var pose=location.Placement;
            foreach (var wall in faces.Where(s=>s.Kind==Surface.Cylinder && s.Inside && s.Edges.Length==2))
            {
                if (!RoundSection(wall,wall)) continue;
                double depth=SpanAlong(wall,wall.Normal);
                if (!(depth>0 && depth<wall.Radius)) continue;
                foreach (var deck in wall.Edges.SelectMany(e=>decks[e]).Distinct())
                {
                    V point,inward;
                    if (!EndPlane(deck,wall,out point,out inward) ||
                        Math.Abs((wall.Mid-point).Dot(inward)-depth*.5)>Position) continue;
                    var found=rings.Where(r=>RingInRecess(r,wall,point,inward,depth)).Take(2).ToArray();
                    if (found.Length!=1) continue;
                    yield return new PortRecess { Location=location, FaceId=wall.Id, Point=pose.World(point),
                        Inward=pose.Rotate(inward), OpeningRadius=found[0].RingInsideRadius };
                }
            }
        }

        // Existing joints and overlap diagnostics always take priority. Match
        // in both directions so a double placement or two competing feeds
        // cannot both claim the same port. Never connect these to the graph.
        static void PairRecesses(List<Path> paths,List<PortRecess> recesses,Func<bool> cancel)
        {
            if (recesses==null || recesses.Count==0) return;
            var mouths=paths.Where(p=>!p.ClampPort && !p.Cap).SelectMany(p=>p.Ends).Where(m=>m.Flat).ToList();
            var pairs=new List<Tuple<Mouth,PortRecess>>();
            foreach (var r in recesses)
            {
                if (cancel!=null && cancel()) throw new OperationCanceledException();
                foreach (var m in mouths)
                    if (m.Inward.Dot(r.Inward)<=-Parallel && (m.Point-r.Point).Length<=Position)
                        pairs.Add(Tuple.Create(m,r));
            }
            var byPort=pairs.ToLookup(p=>p.Item2);
            foreach (var group in pairs.GroupBy(p=>p.Item1))
            {
                var m=group.Key;
                if (group.Count()!=1 || !m.Face.Inside || !m.Path.Painted || m.Nearby.Count!=0 ||
                    m.Backing!=null || m.Ring!=null) continue;
                var r=group.Single().Item2;
                if (byPort[r].Count()==1 && (m.Point-r.Point).Radial(m.Inward)+m.Face.Radius<r.OpeningRadius)
                    m.AlignedRecess=r;
            }
        }

        void ReportAlignedPort(Mouth m)
        {
            var recess=m.AlignedRecess;
            var row=Add("Review","Connection",m.Face,"Port aligned with "+recess.Location.Selection+
                "  ["+recess.FaceId+"]. Internal flow and sealing unverified. Solid Edge reports an invalid solid.");
            row.AlignedPort=true;
            row.Focus=m.Local;
        }
    }
}
