using System;
using System.Collections.Generic;
using System.Linq;

namespace FixtureChecker
{
    internal static class SensingTests
    {
        const string Outlet="Air sensing outlet";

        static void Require(bool ok,string reason)
        {
            if (!ok) throw new Exception(reason);
        }

        static Surface Face(string part,int id,double diameter,double bottom,double top,params int[] edges)
        {
            double r=diameter/2, half=r>0 ? r : edges.Length==2 ? .25 : 1;
            return new Surface { Selection=part,Id=id,Feature="Drill",Edges=edges,
                Kind=r>0 ? Surface.Cylinder : Surface.Plane,Inside=r>0,Radius=r,
                Axis=new[]{0.0,0,1},Origin=new[]{0.0,0,bottom},
                Low=new[]{-half,-half,bottom},High=new[]{half,half,top} };
        }

        // The two parts meet at z=0. Only the fixture feed carries paint.
        // With the recess in the fixture, both ends of a short outlet belong
        // to the very same cylinder. Only its free end may count as an outlet.
        sealed class Sample
        {
            readonly List<Surface> plate=new List<Surface>();
            readonly Inventory hardware=new Inventory();
            public readonly List<Surface> Stop=new List<Surface>();
            public readonly Surface Tip;

            public Sample(double diameter=.040,bool stepped=false,bool plateSeat=false)
            {
                plate.Add(Face("base",1,0,0,0,1,20,21));
                Stop.Add(Face("tip",1,0,0,0,1,20,21));
                var side=plateSeat ? plate : Stop;
                double floor=plateSeat ? -.052 : .052;
                side.Add(Face(side[0].Selection,2,.500,Math.Min(0,floor),Math.Max(0,floor),1,2));
                side.Add(Face(side[0].Selection,3,0,floor,floor,2,3));
                var feed=Face("base",4,.250,-1,plateSeat ? floor : 0,4,plateSeat ? 3 : 1);
                feed.Color="Green";
                plate.Add(feed);
                plate.Add(Face("base",5,0,-1,-1,4,22,23));
                int start=plateSeat ? 1 : 3;
                if (stepped)
                {
                    Stop.Add(Face("tip",4,.190,.052,.8,start,4));
                    var taper=Face("tip",5,0,.8,.845,4,5);
                    taper.Kind=Surface.Cone;
                    Stop.Add(taper);
                    start=5;
                }
                Tip=Face("tip",6,diameter,stepped ? .845 : plateSeat ? 0 : floor,1,start,6);
                Stop.Add(Tip);
                Stop.Add(Face("tip",7,0,1,1,6,22,23));
                hardware.Parts.Add(new Hardware {Name="ring",Family="P4300 500",
                    Pose=new Pose {Offset=new V(0,0,floor)},Center=new V(0,0,floor/2)});
            }

            public List<IntegrityFinding> Scan(double? limit=null,bool seals=true,bool colors=false)
            {
                var parts=new Dictionary<string,List<Surface>> {{"base",plate},{"tip",Stop}};
                var locations=parts.Keys.ToDictionary(n=>n,n=>new ScanLocation {Selection=n,Placement=new Pose()});
                var hw=seals ? hardware : null;
                return limit.HasValue ? TraceEngine.CheckAssembly(parts,locations,hw,null,null,
                    requireColors:colors,includeHardware:seals,maxSensingDiameter:limit.Value) :
                    TraceEngine.CheckAssembly(parts,locations,hw,null,null,requireColors:colors,includeHardware:seals);
            }

            public void BadSeal(bool missing)
            {
                if (missing) hardware.Parts.Clear();
                else hardware.Parts[0].Family="P4300 438";
                var rows=Scan();
                Require(rows.Any(r=>r.Check=="O-ring" && r.Status=="Error") &&
                    !rows.Any(r=>r.Check==Outlet && r.Status=="Matched"),
                    "A missing or incorrect fixture seal must fail independently of the sensing diameter.");
            }
        }

        public static void Run()
        {
            foreach (var sample in new[]{new Sample(),new Sample(stepped:true),new Sample(plateSeat:true),new Sample(.0625)})
            {
                var rows=sample.Scan(colors:true);
                var tip=rows.Single(r=>r.Check==Outlet);
                Require(tip.Status=="Matched" && tip.First==sample.Tip && tip.Circuit=="Green" &&
                    Math.Abs(tip.Focus.Z-1)<1e-8 && rows.Single(r=>r.Check=="O-ring").Status=="Matched" &&
                    !rows.Any(r=>r.DeadEnd || (r.Check=="Open end" && r.First==sample.Tip)),
                    "Recognize exactly one open tip and keep the inlet seal check.");
                Require(rows.Any(r=>r.Check=="Open end" && r.First.Selection=="base"),
                    "A sensing outlet must not clear the unresolved supply.");
            }
            var early=new Sample().Scan(seals:false,colors:true);
            Require(early.Any(r=>r.Check==Outlet) && !early.Any(r=>r.Check=="O-ring"),
                "An early scan should recognize the geometry without verifying hardware.");
            var large=new Sample(.06251);
            Require(large.Scan().Any(r=>r.Check=="Open end" && r.First==large.Tip) &&
                large.Scan(.063).Any(r=>r.Check==Outlet && r.Status=="Matched") &&
                !new Sample().Scan(.039).Any(r=>r.Check==Outlet),
                "Compare the actual diameter against the adjustable inclusive maximum before rounding.");
            new Sample().BadSeal(true);
            new Sample().BadSeal(false);
            // Same diameter and same paint as the live circuit, but no
            // connected fixture-side seat at this other drill location.
            var loose=new Sample();
            var drill=Face("tip",8,.040,0,1,20,22);
            drill.Origin[0]=.65;
            drill.Low[0]+=.65;
            drill.High[0]+=.65;
            drill.Color="Green";
            loose.Stop.Add(drill);
            var separate=loose.Scan(colors:true);
            Require(separate.Single(r=>r.Check==Outlet).First==loose.Tip &&
                separate.Any(r=>r.Check=="Open end" && r.First==drill),
                "An isolated small hole must not inherit another drill's seal.");
            var tapped=new Sample();
            tapped.Tip.Thread="M1.2 x 0.25";
            Require(!tapped.Scan().Any(r=>r.Check==Outlet),"A small threaded opening still needs review.");
            var branch=new Sample(stepped:true);
            branch.Stop.Single(s=>s.Id==4).Edges=new[]{3,4,30};
            var side=Face("tip",8,.040,.38,.42,30,31);
            side.Axis=new[]{1.0,0,0};
            side.Origin=new[]{0.0,0,.4};
            side.Low[0]=.093;
            side.High[0]=1;
            var deck=Face("tip",9,0,0,1,31,32,33);
            deck.Low[0]=deck.High[0]=1;
            branch.Stop.AddRange(new[]{side,deck});
            Require(!branch.Scan().Any(r=>r.Check==Outlet),"A branched path cannot prove a sensing outlet.");
            Console.WriteLine("PASS stepped and straight sensing outlets, maximum diameter, fixture seals and competing openings.");
        }
    }
}
