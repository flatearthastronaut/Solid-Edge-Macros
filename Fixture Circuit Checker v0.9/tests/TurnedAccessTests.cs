using System;
using System.Collections.Generic;
using System.Linq;

namespace FixtureChecker
{
    internal static class TurnedAccessTests
    {
        static void Require(bool ok,string reason)
        {
            if (!ok) throw new InvalidOperationException(reason);
        }

        // A straight drill runs in -X, offset from the turning axis by .450.
        // Its entry on the OD is curved, but its inner shoulder is complete.
        static Surface Drill(int id,string name,double diameter,double z,double low,double high,params int[] edges)
        {
            double r=diameter/2;
            return new Surface {Id=id,Feature=name,Kind=Surface.Cylinder,Inside=true,NativeHole=true,
                Origin=new[]{high,.450,z},Axis=new[]{-1.0,0,0},Radius=r,Edges=edges,
                Low=new[]{low,.450-r,z-r},High=new[]{high,.450+r,z+r}};
        }

        public static void Run()
        {
            var skin=new Surface {Id=1,Feature="Turned body",Kind=Surface.Cylinder,Radius=2,
                Origin=new[]{0.0,0,0},Axis=new[]{0.0,0,1},Low=new[]{-2.0,-2,-1},High=new[]{2.0,2,1},
                Edges=new[]{10,20,30,31}};
            const double diameter=6.05/25.4;
            double entry=Math.Sqrt(4-Math.Pow(.450-diameter/2,2));
            var seat=Drill(2,"Access",diameter,-.35,1.55,entry,10,11);
            var cone=Drill(3,"Access",diameter,-.35,1.50,1.55,11,12);
            cone.Kind=Surface.Cone;
            var feed=Drill(4,"Access",.156,-.35,0,1.50,12,13);
            seat.Counterdrill=true;
            seat.ClosedEdges=new[]{10,11};
            seat.Color=feed.Color="Green";
            var breakout=Drill(5,"Unrelated",.100,.20,1.0,Math.Sqrt(4-.4*.4),20,21);
            breakout.Color="Red";
            var blind=Drill(6,"Blind",.100,.70,.8,Math.Sqrt(1.94*1.94-.5*.5),22,23);
            blind.Color="Blue";
            var part=new List<Surface>{skin,seat,cone,feed,breakout,blind};

            // The common metal skin must not connect the two drilled paths.
            var hardware=new Inventory();
            var rows=TraceEngine.Check(part,hardware);
            const string check="Koenig 6 mm plug";
            var missing=rows.Single(r=>r.Check==check);
            Require(missing.First==seat && missing.Status=="Error" && missing.Detail.Contains("No matching plug"),
                "A missing 6 mm plug on a curved opening must still be an error.");
            var trace=rows.Single(r=>r.Check=="Trace" && r.Members.Contains(seat));
            Require(trace.Members.Contains(feed) && !trace.Members.Contains(skin) && !trace.Members.Contains(breakout),
                "The outside wall connected independent drills.");
            var datum=new V(1.55-.3/25.4,.450,-.35);
            var plug=new Hardware {Name="Plug",Family="Koenig 5 mm",Pose=new Pose {Offset=datum}};
            hardware.Parts.Add(plug);
            Func<IntegrityFinding> verify=()=>TraceEngine.Check(part,hardware).Single(r=>r.Check==check);
            var wrong=verify();
            Require(wrong.Status=="Error" && wrong.Detail.Contains("Wrong plug"),"A different plug size passed.");
            plug.Family="Koenig 6 mm";
            plug.Pose.Offset=datum+new V(.020,0,0);
            Require(verify().Status=="Error","Placement alone cannot prove a displaced plug is in the bore.");
            // The local sleeve projects in +X from the library reference.
            // The assembly can be right on axis and still need a depth edit.
            var sleeve=Drill(8,"Sleeve",6.0/25.4,0,.3/25.4,.249,55,56);
            sleeve.Inside=false;
            sleeve.Origin=new double[3];
            sleeve.Low[1]=-sleeve.Radius;
            sleeve.High[1]=sleeve.Radius;
            plug.Bores.Add(sleeve);
            var depth=verify();
            Require(depth.Status=="Review" && depth.PlugDepthReview &&
                depth.Detail.Contains(.020.ToString("0.000")+" in outward"),
                "A plug inside the seat needs a directional depth warning.");
            var group=Advice.Groups(new[]{depth,missing},new Finding[0]);
            Require(group.Count==2 && group.First().Error && group.First().Items.Single()==missing &&
                !group.Last().Error && group.Last().Tab==1 && group.Last().Key=="plugDepth.review" &&
                group.Last().Items.Single()==depth,"Depth warnings must be separate from missing plug fixes.");
            plug.Pose.Offset=datum-new V(.006,0,0);
            var inward=verify();
            Require(inward.Status=="Review" && inward.Detail.Contains("inward"),"Inward depth warning.");
            plug.Pose.Offset=datum+new V(.006,.010,0);
            Require(verify().Status=="Error","A laterally displaced plug cannot be a depth warning.");
            plug.Pose.Offset=datum+new V(.016,0,0);
            hardware.Parts.Add(new Hardware {Family=plug.Family,Pose=plug.Pose,Bores=plug.Bores});
            Require(verify().Status=="Error","Two displaced plugs cannot verify each other.");
            hardware.Parts.RemoveAt(1);
            plug.InvalidPlugBody=true;
            Require(verify().Status=="Error","Invalid geometry cannot establish engagement.");
            plug.InvalidPlugBody=false;
            sleeve.Inside=true;
            Require(verify().Status=="Error","An internal socket cannot stand in for the plug sleeve.");
            sleeve.Inside=false;
            // Move only the detached mock seat entrance, leaving the plug
            // outside the solid but well within the diagnostic search radius.
            seat.High[0]=1.65;
            plug.Pose.Offset=datum+new V(.12,0,0);
            Require(verify().Status=="Error","A nearby plug entirely outside the hole must remain a fix.");
            seat.High[0]=entry;
            plug.Pose.Offset=datum;
            plug.Pose.X=new V(-1,0,0);
            Require(verify().Status=="Error","A reversed plug passed.");
            plug.Pose.X=new V(1,0,0);
            Require(verify().Status=="Matched","The plug datum must follow the inner shoulder of the offset seat.");

            // The independent blind drill has .060 in of stock to the same OD.
            // Check both cached clearance modes, including after the rim changes.
            Func<bool,List<Finding>> scan=exclude=>Scan.Run(
                TraceEngine.ClearanceFaces(part,()=>false,exclude),new Targets(),
                (a,b)=>Scan.FacePair(a,b)==Scan.FacePair(blind.Id,skin.Id) ? .060 : 1,
                ()=>false,p=>{});
            foreach (bool exclude in new[]{true,false})
            {
                var gaps=scan(exclude);
                Require(gaps.Count==2 && gaps.Any(r=>r.First==breakout && r.Second==skin && r.Status=="Contact") &&
                    gaps.Any(r=>r.First==blind && r.Second==skin && r.Gap==.060),
                    "Only the confirmed access mouth may be exempt from clearance checks.");
            }
            Func<bool> contact=()=>scan(true).Any(r=>r.First==seat && r.Second==skin && r.Status=="Contact");
            seat.ClosedEdges=new[]{11};
            Require(contact(),"An interrupted outside rim was treated as a complete opening.");
            seat.ClosedEdges=new[]{10,11};
            seat.Counterdrill=false;
            Require(contact(),"A simple hole borrowed a native counterdrill exemption.");
            seat.Counterdrill=true;
            part[3]=Drill(4,"Access",.156,-.33,0,1.50,12,13);
            Require(contact(),"A noncoaxial drill verified the seat.");
            // A through drill opening unexpectedly on the far side still
            // shares the same pair of bores as the intentional entry.
            part[3]=Drill(4,"Access",.156,-.35,-Math.Sqrt(4-Math.Pow(.450-.078,2)),1.50,12,13);
            part[3].Color="Green";
            skin.Edges=new[]{10,13,20,30,31};
            Require(scan(true).Any(r=>r.First==part[3] && r.Second==skin && r.Status=="Contact"),
                "A second breakout in the same bore pair was hidden by the access opening.");
            Console.WriteLine("PASS turned access rims, metric seats, plug checks, separate traces, contacts and wall gaps.");
        }
    }
}
