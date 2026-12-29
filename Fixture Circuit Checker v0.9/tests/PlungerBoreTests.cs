using System;
using System.Collections.Generic;
using System.Linq;

namespace FixtureChecker
{
    internal static class PlungerBoreTests
    {
        static Surface Axial(int id,double radius,double start,double end,params int[] edges)
        {
            return new Surface { Id=id,Feature="Turn",Kind=start==end ? Surface.Plane : Surface.Cylinder,
                Radius=radius,Origin=new double[3],Axis=new[]{0.0,0,1},Edges=edges,
                Low=new[]{-radius,-radius,start},High=new[]{radius,radius,end} };
        }

        // No feature, occurrence, diameter or color from the live example
        // should be necessary to recognize a fitted plunger in a rotated part.
        static void Fixture(bool installed=true,double shift=0,bool duplicate=false,bool painted=false,
            bool shortLand=false,bool missingNose=false,bool branch=false,bool hardware=true)
        {
            var feed=Axial(1,.080,0,.18,10,11);
            feed.Inside=true;
            feed.Color="Orange";
            var wall=Axial(3,.300,.18,1.10,12,13,14);
            wall.Inside=true;
            var side=new Surface {Id=4,Feature="Cross hole",Radius=.040,Kind=Surface.Cylinder,Inside=true,
                Axis=new[]{1.0,0,0},Origin=new[]{0.0,0,.80},Edges=branch ? new[]{14,15,16} : new[]{14,15},
                Low=new[]{.297,-.040,.76},High=new[]{.55,.040,.84},Color=painted ? "Cyan" : ""};
            var outer=Axial(5,.6,0,1.1,15,60,61);
            outer.Kind=Surface.Plane;
            var housing=new List<Surface> {feed,Axial(2,.3,.18,.18,11,12),wall,side,outer,
                Axial(6,1.2,1.1,1.1,13,50,51),Axial(7,1.2,0,0,10,52,53)};
            var pin=new List<Surface>{Axial(8,.2995,shortLand ? .78 : .50,1.04,20,21)};
            if (!missingNose) pin.Add(Axial(9,.050,.04,.24,22,23));
            var parts=new Dictionary<string,List<Surface>> {{"A",housing}};
            if (installed) parts.Add("B",pin);
            if (duplicate) parts.Add("C",pin.Select(f=>f.ForOccurrence("C")).ToList());
            var locations=new Dictionary<string,ScanLocation>();
            foreach (var pair in parts)
            {
                foreach (var f in pair.Value) f.Selection=pair.Key;
                locations.Add(pair.Key,new ScanLocation { Selection=pair.Key,Placement=new Pose {
                    X=new V(0,1,0),Y=new V(0,0,1),Z=new V(1,0,0),Offset=new V(2,pair.Key=="A" ? 0 : shift,1) } });
            }
            var rows=TraceEngine.CheckAssembly(parts,locations,hardware ? new Inventory() : null,null,null,
                includeHardware:hardware);
            var match=rows.SingleOrDefault(r=>r.PlungerProfile!=null);
            bool fitted=installed && shift==0 && !duplicate && !painted && !shortLand && !missingNose && !branch;
            if (fitted!=(match!=null)) throw new Exception("Plunger recognition lost installation or side-port evidence.");
            if (fitted && !rows.Any(r=>r.Check=="Trace" && r.Members.Contains(feed) &&
                !r.Members.Contains(wall) && !r.Members.Contains(side) && r.Detail.Contains("1 plunger")))
                throw new Exception("The live feed must stop at the plunger.");
            if (painted && !rows.Any(r=>r.Check=="Trace" && r.Status=="Error" && r.Members.Contains(side)))
                throw new Exception("A painted side circuit disappeared.");

            // A separate drill must still be checked against the mechanical
            // wall and the feed. A wall exemption must not follow a repeat
            // occurrence of this housing with no plunger installed.
            var other=Axial(80,.05,.05,.70,99);
            other.Color="Violet";
            other.Inside=true;
            other.Low[0]=.36; other.High[0]=.46; other.Origin[0]=.41;
            housing.Add(other);
            var local=new CombinedScan.LocalPart {Faces=housing,
                PlungerProfile=match==null ? null : new HashSet<int>(match.PlungerProfile)};
            local.Measure(new Targets(.5,.5),(a,b)=>Scan.FacePair(a,b)==Scan.FacePair(3,80) ? .06 : .45,
                ()=>false,p=>{});
            if (local.Pairs.Any(r=>r.Gap==0 && Scan.FacePair(r.First.Id,r.Second.Id)==Scan.FacePair(3,4))==fitted)
                throw new Exception("Incorrect contact on the side hole.");
            if (fitted && (local.SameOpenings(null) || !local.Pairs.Any(r=>r.Second==wall && r.First==other &&
                r.Other=="Other" && r.Gap==.06) || !local.Pairs.Any(r=>r.First==feed && r.Second==other)))
                throw new Exception("The mechanical wall must remain independent of its feed and local to this occurrence.");
        }

        public static void Run()
        {
            Fixture();
            Fixture(hardware:false);
            Fixture(installed:false);
            Fixture(shift:.01);
            Fixture(duplicate:true);
            Fixture(shortLand:true);
            Fixture(missingNose:true);
            Fixture(painted:true);
            Fixture(branch:true);
            Console.WriteLine("PASS plunger delivery, missing or ambiguous hardware, side branches and unrelated clearances.");
        }
    }
}
