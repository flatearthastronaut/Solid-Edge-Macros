using System;
using System.Collections.Generic;
using System.Linq;

namespace FixtureChecker
{
    internal static class SaeClearanceTests
    {
        static void Require(bool ok, string reason)
        {
            if (!ok) throw new InvalidOperationException(reason);
        }

        static Surface Face(int id, int kind, double x, double diameter, double start, double end, params int[] edges)
        {
            double r = diameter / 2;
            return new Surface {
                Id=id, Kind=kind, Selection="plate", Feature="Port group", Edges=edges,
                Origin=new[] { x,0.0,start }, Axis=new[] { 0.0,0.0,1.0 },
                Radius=kind==Surface.Cylinder ? r : 0,
                Low=new[] { x-r,-r,start }, High=new[] { x+r,r,end }
            };
        }

        public static void Run()
        {
            // Only the two outer walls are painted. A legacy #2 single taper
            // and a #4 two-taper entrance with a short land share the deck.
            // All faces share one feature name so a preview cannot hide an
            // incorrectly retained lip behind feature-name filtering.
            const int wall=Surface.Cylinder, flat=Surface.Plane, cone=Surface.Cone;
            var plate = new List<Surface> {
                Face(1,flat,0,4,0,0,10,20,30),
                Face(10,wall,0,.682,0,.030,10,11),
                Face(11,flat,0,.682,.030,.030,11,12),
                Face(12,cone,0,.358,.030,.109,12,13),
                Face(13,wall,0,.2674,.109,.60,13,14),
                Face(14,cone,0,.2674,.60,.63,14,15),
                Face(15,wall,0,.1875,.63,1.8,15),
                Face(20,wall,.8,.838,0,.130,20,21),
                Face(21,flat,.8,.838,.130,.130,21,22),
                Face(22,cone,.8,.488,.130,.156,22,23),
                Face(23,wall,.8,.4475,.156,.190,23,24),
                Face(24,cone,.8,.4475,.190,.222,24,25),
                Face(25,wall,.8,.3834,.222,.60,25,26),
                Face(26,cone,.8,.3834,.60,.64,26,27),
                Face(27,wall,.8,.250,.64,1.8,27),
                // An ordinary opening with the same diameter as the #2
                // spotface, plus a separate neighbor near each deep feed.
                Face(30,wall,-.72,.682,0,.35,30),
                Face(31,wall,-.3,.100,1.1,1.6,31),
                Face(32,wall,1.1,.100,1.1,1.6,32)
            };
            var byId=plate.ToDictionary(f=>f.Id);
            byId[10].Color="Green";
            byId[20].Color="Red";
            // The tap's cosmetic style must not mask the port's real color.
            byId[13].Color=" Thread ";
            byId[13].Thread="5/16-24 UNF";
            byId[25].Thread="7/16-20 UNF";
            var dry=new HashSet<int> { 10,11,12,20,21,22,23,24 };
            var faces=TraceEngine.ClearanceFaces(plate,()=>false);
            Require(!faces.Any(f=>dry.Contains(f.Id)), "An SAE wall, floor, taper or short land remained in the clearance input.");
            Require(new[] { 13,15,25,27,30 }.All(id=>faces.Contains(byId[id])),
                "A tap, feed or ordinary same-size bore was discarded.");
            Require(byId[13].ClearanceCircuit=="Green" && byId[15].ClearanceCircuit=="Green" &&
                    byId[25].ClearanceCircuit=="Red" && byId[27].ClearanceCircuit=="Red" &&
                    byId[30].ClearanceCircuit=="" && byId[13].Circuit=="" && byId[25].Circuit=="",
                "The retained bores did not inherit the spotface color independently of actual paint.");

            var measured=new HashSet<int>();
            var rows=Scan.Run(faces,new Targets(.65,.65),(i,j)=>{
                measured.Add(i);
                measured.Add(j);
                // Parallel axes, all centers on X. A rectangular gap is exact
                // between the overlapping cylindrical segments tested here.
                var a=byId[i];
                var b=byId[j];
                double dx=Math.Max(0,Math.Max(a.Low[0]-b.High[0],b.Low[0]-a.High[0]));
                double dz=Math.Max(0,Math.Max(a.Low[2]-b.High[2],b.Low[2]-a.High[2]));
                return Math.Sqrt(dx*dx+dz*dz);
            },()=>false,p=>{});
            Require(!measured.Overlaps(dry) && rows.All(r=>r.Gap.HasValue &&
                !dry.Contains(r.First.Id) && !dry.Contains(r.Second.Id)),
                "Dry SAE entrance geometry was compared on one side of a gap.");
            Require(rows.Any(r=>r.First.Id==13 && r.Second.Id==25 && Math.Abs(r.Gap.Value-.4746)<1e-8),
                "The two tapped walls should be the closest pair between circuits.");
            Require(rows.Any(r=>r.First.Id==15 && r.Second.Id==31) &&
                    rows.Any(r=>r.First.Id==27 && r.Second.Id==32) &&
                    rows.Any(r=>r.First.Id==13 && r.Second.Id==30),
                "Deeper feeds or a non-SAE opening escaped measurement.");
            Require(rows.All(r=>r.FirstFaces.Concat(r.SecondFaces).All(f=>!dry.Contains(f.Id))) &&
                    !ClearanceResults.Members(rows).Any(f=>dry.Contains(f.Id)),
                "A single or bulk clearance preview retained the SAE entrance.");
            CheckLargePort(.979,.5748,.5156,"9/16-18 UNF");
            CheckLargePort(1.181,.7616,.6823,"3/4-16 UNF");
            Console.WriteLine("PASS SAE #2/#4/#6/#8 entrances, retained bores, ambiguous threads and previews.");
        }

        static void CheckLargePort(double spot, double land, double drill, string thread)
        {
            var faces = new List<Surface> {
                Face(1,Surface.Plane,0,4,0,0,10,20,30),
                Face(2,Surface.Cylinder,0,spot,0,.052,10,11),
                Face(3,Surface.Plane,0,spot,.052,.052,11,12),
                Face(4,Surface.Cone,0,land+.05,.052,.07,12,13),
                Face(5,Surface.Cylinder,0,land,.07,.1,13,14),
                Face(6,Surface.Cone,0,land,.1,.14,14,15),
                Face(7,Surface.Cylinder,0,drill,.14,.80,15,16)
            };
            faces[1].Color="Blue";
            var tap = faces.Last();
            tap.Thread = "1/2-13 UNC";
            Require(TraceEngine.ClearanceFaces(faces,null).Count==faces.Count,
                "Conflicting thread evidence incorrectly suppressed an entrance.");
            tap.Thread = thread;
            var measured = TraceEngine.ClearanceFaces(faces,null);
            Require(measured.SequenceEqual(new[]{faces[0],tap}) && tap.ClearanceCircuit=="Blue",
                "Expected the original tapped bore under the .052 deep spotface for "+thread);
        }
    }
}
