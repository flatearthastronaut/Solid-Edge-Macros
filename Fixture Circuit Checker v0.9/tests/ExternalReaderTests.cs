using System;
using System.Collections.Generic;
using System.Linq;

namespace FixtureChecker
{
    internal static class ExternalReaderTests
    {
        static void Require(bool ok,string text)
        {
            if (!ok) throw new Exception(text);
        }

        static double[] XYZ(V p) { return new[] {p.X,p.Y,p.Z}; }

        static Surface Shape(int id,int kind,V center,V half,int first,int last)
        {
            return new Surface { Id=id, Kind=kind, Edges=new[] {first,last},
                Low=XYZ(center-half),High=XYZ(center+half) };
        }

        static Surface Wall(int id,bool inside,V position,V inward,int first,int last)
        {
            var s=Shape(id,Surface.Cylinder,position+inward*.00875,new V(.2,.2,.2),first,last);
            s.Origin=XYZ(position-inward*3);
            s.Axis=XYZ(inward*(inside ? -1 : 1));
            s.Inside=inside;
            s.Radius=inside ? .14 : .2;
            return s;
        }

        // A short straight section at either end and a bend. The far annulus
        // is tilted. The input ordering deliberately alternates inner and OD.
        static List<Surface> Elbow()
        {
            V start=new V(0,0,0),a=new V(0,0,1),end=new V(3,4,5),b=new V(-.6,-.8,0);
            return new List<Surface> {
                Shape(1,Surface.Plane,start,new V(.2,.2,0),1,2),
                Shape(2,Surface.Plane,end,new V(.16,.12,.2),8,7),
                Wall(3,true,start,a,1,3),Wall(4,false,start,a,2,4),
                Shape(5,8,end,a,3,5),Shape(6,8,end,a,4,6),
                Wall(7,false,end,b,6,8),Wall(8,true,end,b,5,7) };
        }

        public static void Run()
        {
            var tube=SolidEdgeSource.TubeFromShapes("Stock:1","Custom air",Elbow(),null);
            Require(tube!=null && tube.Ends.Count==2 && tube.Ends[0].Face.Id==3 && tube.Ends[1].Face.Id==8 &&
                tube.Ends[0].Inward.Z==1 && Math.Abs(tube.Ends[1].Outside-.2)<1e-10 &&
                (tube.Ends[1].Inward-new V(-.6,-.8,0)).Length<1e-10,
                "Annular mouths should retain their own inside wall, direction and OD.");
            Require(tube.Faces.All(s=>s.Selection=="Stock:1" && s.Color==(s.Inside ? "Custom air" : "")),
                "Occurrence color must label just the bore.");
            var bounds=new[] {
                new MateRange { Name="Close",Low=new V(-.4,-.2,-.3),High=new V(-.0049,.3,.3) },
                new MateRange { Name="Outside",Low=new V(2,4.0051,4),High=new V(4,5,6) },
                new MateRange { Name="Far end",Low=new V(2,3,4),High=new V(4,5,6) },
                new MateRange { Name="Unreadable" } };
            var lines=new ExternalInventory();
            SolidEdgeSource.FindFittings(lines,bounds,null);
            Require(lines.Candidates.Count==0,"No tubes should not trigger a fitting scan.");
            lines.Tubes.Add(tube);
            SolidEdgeSource.FindFittings(lines,bounds,null);
            Require(lines.Candidates.SetEquals(new[] {"Close","Far end","Unreadable"}),
                "Fitting prefilter lost an end, skipped an unavailable range or exceeded .005 inch.");
            var parent=new Pose { Offset=new V(11,12,13), X=new V(0,1,0), Y=new V(-1,0,0) };
            var placed=SolidEdgeSource.TubeFromShapes("Child:1 / Stock:1","Thread",Elbow(),parent);
            Require(placed.Color=="" && placed.Ends[0].Face.Circuit=="" &&
                (placed.Ends[1].Point-new V(7,15,18)).Length<1e-10 &&
                (placed.Ends[1].Inward-new V(.8,-.6,0)).Length<1e-10 &&
                (placed.Ends[1].Point-placed.Faces[1].Mid).Length<1e-10 &&
                (placed.Ends[1].Face.Point-placed.Ends[1].Point).Radial(placed.Ends[1].Inward)<1e-10,
                "A nested tube must use its enclosing assembly placement exactly once.");
            foreach (Action<List<Surface>> edit in new Action<List<Surface>>[] {
                f=>f.RemoveAt(0), f=>f[0].Edges=new[] {1}, f=>f[1].High[0]+=.01,
                f=>f[2].Origin[0]+=.01, f=>f[3].Inside=true, f=>f[3].Radius=.1,
                f=>f[7].Radius=.11, f=>f[4].Kind=Surface.Cone, f=>f[4].Edges[0]=11,
                f=>{ f[4].Edges[1]=6; f[5].Edges[1]=5; },
                f=>{ f[4].Edges[1]=4; f[5].Edges[0]=5; } })
            {
                var altered=Elbow();
                edit(altered);
                Require(SolidEdgeSource.TubeFromShapes("Stock:1","Blue",altered,null)==null,
                    "An invalid or interrupted wall became a continuous route.");
            }
            Console.WriteLine("PASS external tube ends, tilt, nested placement, fitting bounds, paint and disconnected wall rejection.");
        }
    }
}
