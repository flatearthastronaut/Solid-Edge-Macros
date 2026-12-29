using System;
using System.Collections.Generic;
using System.Linq;

namespace FixtureChecker
{
    internal sealed partial class TraceEngine
    {
        // A running bore is a mechanical feature. Prove its relationship to
        // a feed in the part, then prove the moving member in this occurrence.
        // Neither part names nor a standard bore diameter establish a match.
        sealed class PlungerBore
        {
            public Surface Wall, Feed;
            public Surface[] Sides;
            public List<Surface> Profile=new List<Surface>();
        }

        readonly HashSet<Surface> plungerFeeds=new HashSet<Surface>();

        // Follow only a simple unpainted radial hole or its coaxial screw
        // steps out to the exterior. A branch, seal, plug seat or a second
        // circuit here must preserve the ordinary contact and trace checks.
        bool PlainSide(Surface wall,Surface hole)
        {
            if (!hole.Inside || hole.Radius>=wall.Radius*.5 ||
                Math.Abs(hole.Normal.Dot(wall.Normal))>.00001) return false;
            var seen=new HashSet<Surface>{wall};
            var face=hole;
            while (seen.Add(face))
            {
                if (face.Circuit!="" || face.Edges.Length!=2 || adjacent[face].Count!=2) return false;
                if (face.Kind==Surface.Cylinder)
                {
                    if (!face.Inside || !hole.Coaxial(face) || FluidOpening(face)) return false;
                }
                else if (face.Kind!=Surface.Plane && face.Kind!=Surface.Cone) return false;
                face=adjacent[face].FirstOrDefault(f=>!seen.Contains(f));
                if (face==null) return false;
                if (face.Kind==Surface.Plane && Boundary(face)) return true;
                if (face.Kind==Surface.Cylinder && !face.Inside)
                    return face.Radius>hole.Radius && !hole.Coaxial(face);
            }
            return false;
        }

        // Walk from the bottom of the large bore toward the feed. Allow a
        // corner radius and intermediate diameters, never a common deck.
        Surface PlungerFeed(PlungerBore bore,Surface shoulder)
        {
            var wall=bore.Wall;
            var face=shoulder;
            double radius=wall.Radius;
            var seen=new HashSet<Surface>{wall};
            while (seen.Add(face) && !Boundary(face) && RoundSection(face,wall))
            {
                if (face.Kind==Surface.Cylinder)
                {
                    if (!face.Inside || face.Radius>=radius || Koenig(face)) return null;
                    if (face.Circuit!="") return face;
                    radius=face.Radius;
                }
                else if (face.Kind!=Surface.Plane && face.Kind!=8 && face.Kind!=Surface.Cone) return null;
                if (face.Circuit!="" || face.Edges.Length!=2 || adjacent[face].Count!=2) return null;
                // Only detach the running wall and its corner/shoulder.
                // Smaller steps still belong to the live feed.
                if (radius==wall.Radius) bore.Profile.Add(face);
                face=adjacent[face].FirstOrDefault(f=>!seen.Contains(f));
                if (face==null) return null;
            }
            return null;
        }

        IEnumerable<PlungerBore> PlungerCandidates(Func<bool> cancel)
        {
            foreach (var wall in adjacent.Keys.Where(w=>w.Kind==Surface.Cylinder && w.Inside &&
                w.Circuit=="" && !Boundary(w) && !relief.Contains(w) && adjacent[w].Count>=3 && RoundSection(w,w)))
            {
                if (cancel!=null && cancel()) throw new OperationCanceledException();
                var ends=adjacent[wall].Where(f=>f.Kind!=Surface.Cylinder).ToArray();
                if (ends.Length!=2 || ends.Count(f=>f.Kind==Surface.Plane && Boundary(f))!=1) continue;
                var shoulder=ends.First(f=>f.Kind!=Surface.Plane || !Boundary(f));
                var bore=new PlungerBore { Wall=wall, Sides=adjacent[wall].Except(ends).ToArray() };
                bore.Profile.Add(wall);
                bore.Feed=PlungerFeed(bore,shoulder);
                if (bore.Feed!=null && bore.Sides.All(s=>PlainSide(wall,s))) yield return bore;
            }
        }

        // Check both the running diameter covering every side port and a
        // smaller nose on that same solid entering the narrow feed. A dowel,
        // an empty bore or an adjacent copy cannot satisfy this test.
        bool FitsPlunger(PlungerBore bore,TraceEngine other,Surface land)
        {
            var wall=bore.Wall;
            double gap=wall.Radius-land.Radius;
            if (gap<0 || gap>Position || !RoundSection(land,land)) return false;
            V axis=placement.Rotate(wall.Normal), center=other.placement.World(land.Mid);
            if (Math.Abs(axis.Dot(other.placement.Rotate(land.Normal)))<Parallel ||
                (center-placement.World(wall.Point)).Radial(axis)>gap+.0001) return false;
            double half=SpanAlong(land,land.Normal)*.5;
            foreach (var port in bore.Sides)
                if (Math.Abs((placement.World(port.Mid)-center).Dot(axis))+
                    SpanAlong(port,wall.Normal)*.5>half+.0001) return false;
            var feed=bore.Feed;
            return other.adjacent.Keys.Any(tip=>tip.Kind==Surface.Cylinder && !tip.Inside &&
                tip.Radius<feed.Radius && land.Coaxial(tip) && RoundSection(tip,tip) &&
                (other.placement.World(tip.Mid)-placement.World(feed.Point)).Radial(axis)<feed.Radius-tip.Radius &&
                Math.Abs((other.placement.World(tip.Mid)-placement.World(feed.Mid)).Dot(axis))<
                    (SpanAlong(tip,tip.Normal)+SpanAlong(feed,feed.Normal))*.5-Position);
        }

        void IdentifyPlungers(List<TraceEngine> equipment,Func<bool> cancel)
        {
            foreach (var bore in PlungerCandidates(cancel))
            {
                var matches=equipment.Where(b=>b!=this).SelectMany(b=>b.adjacent.Keys.Where(f=>
                    f.Kind==Surface.Cylinder && !f.Inside && FitsPlunger(bore,b,f))).Take(2).ToArray();
                if (matches.Length!=1) continue;
                relief.UnionWith(bore.Profile);
                plungerFeeds.Add(bore.Feed);
                var row=Add("Matched","Plunger",bore.Wall,
                    "Feed reaches a fitted plunger. Check travel and sealing separately.");
                row.Against=matches[0];
                row.Circuit=bore.Feed.Circuit;
                row.PlungerProfile=bore.Profile.Select(f=>f.Id).ToArray();
            }
        }
    }
}
