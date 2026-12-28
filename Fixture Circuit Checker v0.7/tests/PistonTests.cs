using System;
using System.Collections.Generic;
using System.Linq;

namespace FixtureChecker
{
    // Synthetic parts have no recognizable filenames. Both fluids meet a
    // single cylindrical wall. A second independent edge between the drills
    // represents a genuine bypass which the piston must never suppress.
    internal static class PistonTests
    {
        static Surface Turn(int id,double radius,double a,double b,params int[] edges)
        {
            return new Surface { Id=id, Kind=a==b ? Surface.Plane : Surface.Cylinder,
                Low=new[] {-radius,-radius,a}, High=new[] {radius,radius,b}, Edges=edges,
                Radius=radius, Axis=new double[] {0,0,1}, Origin=new double[3], Feature="Profile" };
        }

        static Surface Port(int id,double z,string color,bool bypass)
        {
            return new Surface { Id=id, Kind=Surface.Cylinder, Inside=true, Radius=.045, Color=color,
                Low=new[] {.74,-.045,z-.045}, High=new[] {1.2,.045,z+.045}, Feature="Feed",
                Axis=new double[] {1,0,0}, Origin=new[] {.75,0,z}, Edges=bypass ? new[] {id,99} : new[] {id} };
        }

        static List<IntegrityFinding> RunCase(double other=.25, bool bypass=false, bool piston=true,
            bool ring=true, double inner=.65, double shift=0, bool duplicate=false, bool hardware=true,
            bool extraTip=false, bool multiFace=false)
        {
            var parts=new Dictionary<string,List<Surface>>();
            var locations=new Dictionary<string,ScanLocation>();
            var bore=Turn(1,.75,-.45,.45,2,3);
            bore.Inside=true;
            parts.Add("A",new List<Surface> { bore, Port(2,-.26,"Orange",bypass),Port(3,other,"Blue",bypass) });
            if (extraTip)
            {
                var tip=Port(4,.32,"Yellow",false);
                tip.Kind=Surface.Cone;
                bore.Edges=new[] {2,3,4};
                parts["A"].Add(tip);
            }
            if (piston)
                parts.Add("B",new List<Surface> { Turn(1,.65,-.075,.075,1,2), Turn(2,.749,-.075,-.075,1,3),
                    Turn(3,.749,.075,.075,2,4),Turn(4,.749,-.2,-.075,3),Turn(5,.749,.075,.2,4) });
            if (ring)
            {
                var seal=Turn(1,.75,-.075,.075);
                seal.Kind=0;
                seal.RingInsideRadius=inner;
                parts.Add("C",new List<Surface> {seal});
                if (multiFace) parts["C"].Add(Turn(2,.65,-.075,.075));
                if (duplicate) parts.Add("D",new List<Surface> {seal.ForOccurrence("D")});
            }
            foreach (var pair in parts)
            {
                foreach (var face in pair.Value) face.Selection=pair.Key;
                var pose=new Pose { X=new V(0,1,0), Y=new V(0,0,1), Z=new V(1,0,0),
                    Offset=new V(10, 2+(pair.Key=="C" ? shift : 0), -1) };
                locations.Add(pair.Key,new ScanLocation { Selection=pair.Key, Placement=pose });
            }
            return TraceEngine.CheckAssembly(parts,locations,hardware ? new Inventory() : null,null,null,
                includeHardware:hardware);
        }

        static bool Mixed(List<IntegrityFinding> rows)
        {
            return rows.Any(r=>r.Check=="Trace" && r.Circuit.Contains(" + ") && r.Status=="Error");
        }

        static void CheckOpenings(List<IntegrityFinding> rows, bool matched)
        {
            var openings=new HashSet<long>(rows.Where(r=>r.ChamberOpenings!=null).SelectMany(r=>r.ChamberOpenings));
            if (matched ? !openings.SetEquals(new[] { Scan.FacePair(1,2), Scan.FacePair(1,3) }) : openings.Count!=0)
                throw new Exception("Only verified feed-to-chamber edges may be exempt.");
            if (!matched) return;

            // Same local face IDs on a second body with a missing seal must
            // not inherit the installed body's clearance exceptions.
            var local=new CombinedScan.LocalPart { ChamberOpenings=openings };
            if (local.SameOpenings(null) || local.SameOpenings(new HashSet<long> {Scan.FacePair(1,2)}) ||
                !local.SameOpenings(new HashSet<long>(openings.Reverse())))
                throw new Exception("Repeated bodies must agree on the exact chamber openings.");

            var wall=Turn(1,.75,-.45,.45,2,3,7);
            var a=Port(2,-.26,"Orange",true);
            var b=Port(3,.25,"Blue",true);
            // A second step belongs to the same turned bore, but the edge
            // to this step is outside the matched chamber. Keep it and the
            // independent bypass between the drills in the results.
            var step=Turn(4,.7,-.55,-.45,7,8);
            a.Edges=new[] {2,8,99};
            var faces=new List<Surface> {a,b,wall,step};
            var full=new List<Surface>(faces) {Port(5,.33,"",false)};
            List<Finding> included;
            var drilled=Scan.Run(faces,full,new Targets(),(x,y)=>.09,()=>false,p=>{},out included,openings);
            foreach (var set in new[] {drilled,included})
            {
                var contacts=set.Where(r=>r.Gap==0).Select(r=>Scan.FacePair(r.First.Id,r.Second.Id)).ToArray();
                if (contacts.Length!=2 || !contacts.Contains(Scan.FacePair(2,4)) || !contacts.Contains(Scan.FacePair(2,3)))
                    throw new Exception("Lost an unrelated contact or retained a matched chamber opening.");
            }
            if (!included.Any(r=>r.Gap==.09 && r.Second.Id==5))
                throw new Exception("Piston feed lost its positive gap to another hole.");
        }

        public static void Run()
        {
            var installed=RunCase();
            CheckOpenings(installed,true);
            if (Mixed(installed) || installed.Count(r=>r.Check=="Trace")!=2 ||
                installed.Single(r=>r.Check=="Piston O-ring").Status!="Matched")
                throw new Exception("Rotated piston assembly failed to separate its two feeds.");
            var missing=RunCase(ring:false);
            CheckOpenings(missing,false);
            if (!Mixed(missing) || missing.Single(r=>r.Check=="Piston O-ring").Status!="Error")
                throw new Exception("A missing ring must leave the chamber unverified.");
            var early=RunCase(ring:false,hardware:false);
            CheckOpenings(early,true);
            if (Mixed(early) || early.Any(r=>r.Check=="Piston O-ring"))
                throw new Exception("Geometry-only piston check asserted seal installation.");
            var uncertain=RunCase(multiFace:true);
            CheckOpenings(uncertain,false);
            if (!Mixed(uncertain) || uncertain.Single(r=>r.Check=="Piston O-ring").Status!="Review")
                throw new Exception("A multi-face candidate needs confirmation.");
            foreach (var rows in new[] { RunCase(other:-.15),RunCase(other:0),RunCase(bypass:true),RunCase(piston:false),
                RunCase(inner:0),RunCase(inner:.62),RunCase(shift:.006),RunCase(duplicate:true),RunCase(extraTip:true) })
                if (!Mixed(rows)) throw new Exception("Ambiguous seal, bypass or same-side connection was cleared.");
            Console.WriteLine("PASS chamber openings, repeated bodies, other contacts, bypasses and measured gaps.");
            Console.WriteLine("PASS piston rotation, missing and displaced rings, wrong ID, duplicates, overlapping and same-side ports and bypasses.");
        }
    }
}
