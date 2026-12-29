using System;
using System.Collections.Generic;
using System.Linq;

namespace FixtureChecker
{
    internal sealed partial class TraceEngine
    {
        // A stationary assembly can establish only the modeled position. The
        // .002 in matching tolerance is the same as for other assembly joints.
        // It is not an O-ring squeeze or piston running-clearance specification.
        sealed class Groove
        {
            public TraceEngine Owner;
            public Surface Floor;
            public double Land, Width;
            public V Center, Axis;
        }

        sealed class Chamber
        {
            public Surface Wall;
            public HashSet<Surface> Skin;
            public List<Surface> Ports;
            public bool Stepped;
        }

        static double SpanAlong(Surface face,V direction)
        {
            var d=new V(face.High)-new V(face.Low);
            return d.X*Math.Abs(direction.X)+d.Y*Math.Abs(direction.Y)+d.Z*Math.Abs(direction.Z);
        }

        // Exact native bounds describe a turned profile without projection
        // error when its axis is a part coordinate axis. A rotated assembly
        // is fine. Oblique or trimmed profiles need independent evidence.
        static int LatheAxis(V a)
        {
            return Math.Abs(a.X)>.99999999 ? 0 : Math.Abs(a.Y)>.99999999 ? 1 :
                Math.Abs(a.Z)>.99999999 ? 2 : -1;
        }

        static bool RoundSection(Surface f, Surface axis)
        {
            int z=LatheAxis(axis.Normal);
            if (z<0 || (f.Mid-axis.Point).Radial(axis.Normal)>Position) return false;
            int x=(z+1)%3, y=(z+2)%3;
            double dx=f.High[x]-f.Low[x], dy=f.High[y]-f.Low[y];
            return dx>0 && Math.Abs(dx-dy)<Position &&
                (f.Kind!=Surface.Cylinder || (axis.Coaxial(f) && Math.Abs(dx-2*f.Radius)<Position));
        }

        // A turned OD groove must have two annular shoulders leading to
        // matching cylindrical lands on opposite sides. No filename or
        // feature label, including "piston", is evidence for an empty seat.
        IEnumerable<Groove> Grooves()
        {
            foreach (var floor in adjacent.Keys.Where(f=>f.Kind==Surface.Cylinder && !f.Inside &&
                f.Axis!=null && f.Origin!=null && adjacent[f].Count==2 && RoundSection(f,f)))
            {
                var shoulders=adjacent[floor];
                if (shoulders.Any(s=>s.Kind!=Surface.Plane || adjacent[s].Count!=2 ||
                    SpanAlong(s,floor.Normal)>.00001 || !RoundSection(s,floor))) continue;
                var lands=shoulders.Select(s=>adjacent[s].First(f=>f!=floor)).ToArray();
                if (lands.Any(f=>f.Kind!=Surface.Cylinder || f.Inside || f.Radius<=floor.Radius ||
                    !RoundSection(f,floor)) || Math.Abs(lands[0].Radius-lands[1].Radius)>.0001) continue;
                double width=SpanAlong(floor,floor.Normal);
                double depth=lands[0].Radius-floor.Radius;
                if (width<=0 || depth<width*.25 || depth>width*1.5 ||
                    (lands[0].Mid-floor.Mid).Dot(floor.Normal)*(lands[1].Mid-floor.Mid).Dot(floor.Normal)>=0) continue;
                yield return new Groove { Owner=this, Floor=floor, Land=lands[0].Radius, Width=width,
                    Center=placement.World(floor.Mid), Axis=placement.Rotate(floor.Normal) };
            }
        }

        bool Encloses(Groove groove,Surface bore)
        {
            if (groove.Owner==this || bore.Kind!=Surface.Cylinder || !bore.Inside ||
                bore.Radius<groove.Land-.00001 || bore.Radius-groove.Land>Position ||
                !RoundSection(bore,bore)) return false;
            var axis=placement.Rotate(bore.Normal);
            var delta=placement.World(bore.Mid)-groove.Center;
            return Math.Abs(axis.Dot(groove.Axis))>=Parallel &&
                delta.Radial(axis)<=Math.Min(Position,bore.Radius-groove.Land+.0001) &&
                Math.Abs(delta.Dot(axis))+groove.Width*.5<=SpanAlong(bore,bore.Normal)*.5+.0001;
        }

        List<Surface> ChamberFeeds(IEnumerable<Surface> skin,Surface wall)
        {
            return skin.SelectMany(s=>adjacent[s]).Where(f=>f.Kind==Surface.Cylinder && f.Inside &&
                !f.Coaxial(wall) && !Boundary(f) && !relief.Contains(f)).Distinct().ToList();
        }

        // A second feed may enter the enlarged end of the piston chamber.
        // Follow one annular shoulder or taper to that diameter, including
        // any split faces of the same cylinder. Never jump an intervening
        // surface, cross a painted wall or follow a second change in size.
        // The smaller running bore still has to enclose the piston groove.
        IEnumerable<Chamber> SteppedChambers(Surface wall,HashSet<Surface> skin,Surface feed)
        {
            var visited=new HashSet<Surface>();
            foreach (var shoulder in skin.Where(s=>s!=wall && adjacent[s].Count==2))
            {
                var step=adjacent[shoulder].First(s=>s!=wall);
                if (!step.Inside || !wall.Coaxial(step) || step.Radius<=wall.Radius ||
                    step.Circuit!="" || Boundary(step) || relief.Contains(step) ||
                    !RoundSection(step,wall) || !visited.Add(step)) continue;
                var extension=new List<Surface> { step };
                for (int i=0;i<extension.Count;++i)
                    foreach (var next in adjacent[extension[i]])
                        if (next.Inside && wall.Coaxial(next) && Math.Abs(next.Radius-step.Radius)<.00001 &&
                            next.Circuit=="" && !Boundary(next) && !relief.Contains(next) &&
                            RoundSection(next,wall) && visited.Add(next)) extension.Add(next);
                var ports=ChamberFeeds(extension,wall);
                if (ports.Count==0 || ports.Contains(feed) || ports.Any(p=>p.Circuit=="")) continue;
                ports.Add(feed);
                yield return new Chamber { Wall=wall, Stepped=true, Ports=ports,
                    Skin=new HashSet<Surface>(skin.Concat(extension)) };
            }
        }

        // Include turned transitions next to the bore. A drilling may open
        // into a taper or a corner radius instead of the cylindrical wall.
        // Do not walk through the rest of the machined body or a broad deck.
        IEnumerable<Chamber> Chambers(Func<bool> cancel)
        {
            foreach (var wall in adjacent.Keys.Where(f=>f.Kind==Surface.Cylinder && f.Inside &&
                f.Circuit=="" && !Boundary(f) && RoundSection(f,f)))
            {
                if (cancel!=null && cancel()) throw new OperationCanceledException();
                var skin=new HashSet<Surface> { wall };
                foreach (var next in adjacent[wall])
                    if ((next.Kind==Surface.Cone || next.Kind==8 || next.Kind==Surface.Plane) &&
                        next.Circuit=="" && !Boundary(next) && RoundSection(next,wall)) skin.Add(next);
                var ports=ChamberFeeds(skin,wall);
                if (!ports.Any(p=>p.Circuit!="")) continue;
                if (ports.Count>1)
                    yield return new Chamber { Wall=wall, Skin=skin, Ports=ports };
                else
                    foreach (var chamber in SteppedChambers(wall,skin,ports[0])) yield return chamber;
            }
        }

        // Limit additional manual-selection reads to components close to
        // an actual candidate. All Visible Parts already has their geometry.
        internal static IEnumerable<Surface> PistonTargets(List<Surface> faces,Func<bool> cancel)
        {
            if (!faces.Any(f=>f.Kind==Surface.Cylinder && f.Circuit!="")) yield break;
            var engine=new TraceEngine(faces,null);
            foreach (var chamber in engine.Chambers(cancel)) yield return chamber.Wall;
            foreach (var plunger in engine.PlungerCandidates(cancel)) yield return plunger.Wall;
        }

        // A drill tip can break into a chamber without its cylindrical wall
        // reaching the bore. A private tip attached only to one known feed
        // and the turned skin is accounted for by that feed. A separate
        // breakout cannot simply disappear when the turned wall is removed.
        bool UnknownBreakout(Chamber c)
        {
            foreach (var face in c.Skin.SelectMany(f=>adjacent[f]).Distinct())
            {
                if (c.Skin.Contains(face) || c.Ports.Contains(face) || Boundary(face)) continue;
                if (face.Circuit=="" && RoundSection(face,c.Wall)) continue;
                if (face.Kind==Surface.Cone)
                {
                    var rest=adjacent[face].Where(f=>!c.Skin.Contains(f)).ToList();
                    if (rest.Count==1 && c.Ports.Contains(rest[0])) continue;
                }
                return true;
            }
            return false;
        }

        // The profile is sampled on the single native ring face. Its axis,
        // center, ID, OD and section width are matched to this occurrence in
        // assembly coordinates. Nearby rings cannot stand in for this seal.
        sealed class PistonRing
        {
            public Surface Face;
            public V Center, Axis;
            public double Radius, Width;

            public bool Near(Groove groove,Surface wall)
            {
                var d=Center-groove.Center;
                return Math.Abs(Width-groove.Width)<groove.Width*.5 &&
                    d.Radial(groove.Axis)<Position*4 && Math.Abs(d.Dot(groove.Axis))<groove.Width*.5 &&
                    Math.Abs(Radius-wall.Radius)<groove.Width*.5;
            }

            public bool Fits(Groove groove,Surface wall)
            {
                var offset=Center-groove.Center;
                if (Face==null || Math.Abs(Axis.Dot(groove.Axis))<Parallel ||
                    Math.Abs(Radius-wall.Radius)>Position || !(Face.RingInsideRadius>0) ||
                    Math.Abs(Face.RingInsideRadius-groove.Floor.Radius)>Position) return false;
                if (Math.Abs(Width-groove.Width)<=Position) return offset.Length<=Position;

                // An uncompressed round section can sit against one shoulder
                // of a wider groove. Verify its measured section and require
                // the entire ring to stay between the two groove shoulders.
                return Width<groove.Width && Math.Abs(Width-(Radius-Face.RingInsideRadius))<=Position &&
                    offset.Radial(groove.Axis)<=Position &&
                    Math.Abs(offset.Dot(groove.Axis))+Width*.5<=groove.Width*.5+Position;
            }
        }

        PistonRing RingGeometry()
        {
            if (adjacent.Count==0) return null;
            // A multi-face part with matching overall size could be an
            // unsupported seal. Report it for review, never as a match.
            var lo=new[] {Double.MaxValue,Double.MaxValue,Double.MaxValue};
            var hi=new[] {Double.MinValue,Double.MinValue,Double.MinValue};
            foreach (var partFace in adjacent.Keys)
                for (int i=0;i<3;++i)
                {
                    lo[i]=Math.Min(lo[i],partFace.Low[i]);
                    hi[i]=Math.Max(hi[i],partFace.High[i]);
                }
            var d=new V(hi)-new V(lo);
            var axis=d.X<d.Y && d.X<d.Z ? new V(1,0,0) : d.Y<d.Z ? new V(0,1,0) : new V(0,0,1);
            if (d.Dot(axis)>=.5*Math.Max(d.X,Math.Max(d.Y,d.Z))) return null;
            var f=adjacent.Count==1 ? adjacent.Keys.First() : null;
            return new PistonRing { Face=f, Center=placement.World((new V(hi)+new V(lo))*.5),Axis=placement.Rotate(axis),
                Radius=Math.Max(d.X,Math.Max(d.Y,d.Z))*.5, Width=d.Dot(axis) };
        }
    }
}
