using System;
using System.Collections.Generic;
using System.Linq;

namespace FixtureChecker
{
    internal static class ExternalClosureTests
    {
        static void Require(bool ok,string reason)
        {
            if (!ok) throw new InvalidOperationException(reason);
        }

        static Surface Face(string part,int id,double diameter,double low,double high,params int[] edges)
        {
            double r=diameter/2;
            return new Surface { Selection=part, Feature=part, Id=id, Edges=edges,
                Kind=r>0 ? Surface.Cylinder : Surface.Plane, Inside=r>0, Radius=r,
                Origin=new[]{0.0,0.0,low}, Axis=new[]{0.0,0.0,1.0},
                Low=new[]{-r,-r,low}, High=new[]{r,r,high} };
        }

        static Surface Horizontal(string part,double d,double x1,double x2,double z)
        {
            var wall=Face(part,4,d,x1,x2,40,41);
            wall.Color="Green";
            wall.Axis=new[]{1.0,0.0,0.0};
            wall.Origin=new[]{x1,0.0,z};
            wall.Low=new[]{x1,-d/2,z-d/2};
            wall.High=new[]{x2,d/2,z+d/2};
            return wall;
        }

        static List<Surface> Adapter(string name)
        {
            var skin=Face(name,6,.4375,-.5,.5,80,81);
            skin.Inside=false;
            return new List<Surface> { Face(name,1,0,-.5,-.5,10,80), Face(name,2,.255,-.5,-.25,10,11),
                Face(name,3,0,-.25,-.25,11,12), Face(name,4,.200,-.25,.5,12,13),
                Face(name,5,0,.5,.5,13,81),skin };
        }

        public static void Run()
        {
            // A vertical spacer is blocked by the plate at z=0. Its upper
            // end reaches the same clamp as a tube along X at z=1.35.
            var deck=Face("plate",1,0,0,0,1,2,3);
            deck.Low=new[]{-4.0,-4,0};
            deck.High=new[]{4.0,4,0};
            var seat=Face("spacer",2,.440,0,.052,10,11);
            var drill=Face("spacer",4,.190,.052,1,12,13);
            var feed=Face("clamp",3,.125,.005,.418,30,31);
            seat.Color=drill.Color=feed.Color="Green";
            var parts=new Dictionary<string,List<Surface>> {
                {"plate",new List<Surface>{deck}},
                {"spacer",new List<Surface>{Face("spacer",1,0,0,0,10,20,21),seat,
                    Face("spacer",3,0,.052,.052,11,12),drill,Face("spacer",5,0,1,1,13,22,23)}},
                {"clamp",new List<Surface>{Face("clamp",1,0,0,0,10,20,21),Face("clamp",2,.438,0,.105,10,11),
                    feed,Horizontal("clamp",.392,.2,.8,.35)}},
                {"remote",new List<Surface>{Horizontal("remote",.392,.2,.8,.35)}}
            };
            var locations=new[]{"plate","spacer","clamp","remote","line","near","far"}.ToDictionary(n=>n,
                n=>new ScanLocation {Selection=n, Part=n+".par", Placement=new Pose()});
            locations["clamp"].Part=locations["remote"].Part="14-6209-01-L.par";
            locations["clamp"].Placement.Offset=new V(0,0,1);
            locations["remote"].Placement=new Pose { X=new V(-1,0,0),Y=new V(0,-1,0),Offset=new V(-2,0,1) };
            var data=new ExternalInventory();
            foreach (string name in new[]{"near","far"})
            {
                int sign=name=="near" ? 1 : -1;
                locations[name].Placement=new Pose { X=new V(0,sign,0),Y=new V(0,0,1),Z=new V(sign,0,0),
                    Offset=new V(sign-1,0,1.35) };
                data.Candidates.Add(name);
                data.Extra[name]=Adapter(name);
            }
            var wall=Horizontal("line",.180,-1.5,-.5,1.35);
            var near=new ExternalEnd {Face=wall,Point=new V(-.5,0,1.35),Inward=new V(-1,0,0),Outside=.125};
            var line=new ExternalTube {Name="line",Color=wall.Color,Location=locations["line"],
                Faces=new List<Surface>{wall},Ends=new List<ExternalEnd>{near,
                    new ExternalEnd {Face=wall,Point=new V(-1.5,0,1.35),Inward=new V(1,0,0),Outside=.125}}};
            data.Tubes.Add(line);
            var hw=new Inventory();
            bool backed=true;
            Func<ExternalInventory,bool,List<IntegrityFinding>> scan=(lines,full)=>TraceEngine.CheckAssembly(
                parts,locations,full?hw:null,null,null,(f,p,d)=>backed && f==deck,includeHardware:full,external:lines);
            Func<List<IntegrityFinding>,IntegrityFinding> branch=rows=>rows.Single(r=>r.Check=="Trace" && r.Members.Contains(drill));
            Func<List<IntegrityFinding>,IntegrityFinding> seal=rows=>rows.Single(r=>r.Check=="O-ring" && r.First==seat);
            Require(branch(scan(null,false)).DeadEnd,"An unchecked side port cannot justify the blocked branch.");
            var rowsEarly=scan(data,false);
            Require(!branch(rowsEarly).DeadEnd && !rowsEarly.Any(r=>r.Check=="O-ring" || r.BlockedJoint),
                "Circuits only should recognize the side line without checking rings.");
            var rowsFull=scan(data,true);
            Require(!branch(rowsFull).DeadEnd && !rowsFull.Any(r=>r.BlockedJoint) && seal(rowsFull).Status=="Error",
                "Externally supplied clamp still requires a seal on its blocked branch.");
            FittingThreadTests.Clamp(scan,data,parts["clamp"].Last());
            var ring=new Hardware {Name="seal",Family="P4300 500",Pose=new Pose {Offset=new V(0,0,.052)},
                Center=new V(0,0,.026)};
            hw.Parts.Add(ring);
            Require(seal(scan(data,true)).Status=="Error","A wrong ring cannot seal the unused port.");
            ring.Family="P4300 438";
            rowsFull=scan(data,true);
            Require(seal(rowsFull).Status=="Matched" && !branch(rowsFull).DeadEnd && !rowsFull.Any(r=>r.BlockedJoint) &&
                !branch(rowsFull).Detail.Contains("No confirmed supply"),"A sealed branch still requested a second flow opening.");
            backed=false;
            Require(scan(data,true).Any(r=>r.First==seat && r.MissingMate && r.Status=="Error"),
                "A correct ring alone cannot close an exposed port.");
            // Substitute a plug seat for the open gland on the same branch.
            // Accepting the stop must not bypass the independent plug check.
            var access=Face("spacer",2,.238,0,.052,10,11);
            access.Color="Green";
            access.Counterdrill=true;
            parts["spacer"][1]=access;
            parts["spacer"][2].Kind=Surface.Cone;
            rowsFull=scan(data,true);
            Require(rowsFull.Any(r=>r.First==access && r.Check=="Koenig 6 mm plug" && r.Status=="Error") &&
                !branch(rowsFull).DeadEnd,"The unused inlet still needs a plug.");
            parts["spacer"][1]=seat;
            parts["spacer"][2].Kind=Surface.Plane;
            backed=true;
            wall.Color=line.Color="Green (dull)";
            Require(branch(scan(data,false)).DeadEnd,"A different tube style excused the blocked branch.");
            wall.Color=line.Color="Green";
            near.Point=new V(-.5,.01,1.35);
            Require(branch(scan(data,false)).DeadEnd,"A disconnected tube excused the blocked branch.");
            near.Point=new V(-.5,0,1.35);
            // Keep the entire tube connected, but to a different occurrence
            // of the same clamp model. The spacer follows its original clamp.
            locations["other"]=new ScanLocation {Selection="other",Part=locations["clamp"].Part,
                Placement=new Pose {Offset=new V(0,0,1)}};
            parts["other"]=parts["clamp"].Select(f=>f.ForOccurrence("other")).ToList();
            locations["clamp"].Placement.Offset=new V(0,2,1);
            locations["spacer"].Placement.Offset=new V(0,2,0);
            Require(branch(scan(data,false)).DeadEnd,"A different clamp occurrence excused the blocked branch.");
            Console.WriteLine("PASS external clamp branch, ring checks, missing mate, style, disconnected line and occurrence identity.");
        }
    }
}
