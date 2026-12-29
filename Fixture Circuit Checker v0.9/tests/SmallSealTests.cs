using System;
using System.Collections.Generic;
using System.Linq;

namespace FixtureChecker
{
    internal static class SmallSealTests
    {
        static void Require(bool ok,string reason)
        {
            if (!ok) throw new InvalidOperationException(reason);
        }

        static Surface Face(string part,int id,double diameter,double low,double high,params int[] edges)
        {
            double r=diameter/2, span=r>0 ? r : edges.Length==2 ? .125 : 1;
            return new Surface { Selection=part,Id=id,Feature="Drill",Edges=edges,
                Kind=r>0 ? Surface.Cylinder : Surface.Plane,Inside=r>0,Radius=r,
                Axis=new[]{0.0,0,1},Origin=new[]{0.0,0,low},
                Low=new[]{-span,-span,low},High=new[]{span,span,high} };
        }

        public static void Run()
        {
            // A colored fixture feed opens through an unpainted annular
            // pocket. The opposite part has a plain, smaller inlet at z=0.
            var seat=Face("plate",2,.250,-.052,0,1,2);
            var floor=Face("plate",3,0,-.052,-.052,2,3);
            var feed=Face("plate",4,.090,-1,-.052,3,4);
            var inlet=Face("mate",2,.080,0,.3,1,2);
            feed.Color=inlet.Color="Green";
            var plate=new List<Surface> {Face("plate",1,0,0,0,1,20,21),seat,floor,feed};
            var parts=new Dictionary<string,List<Surface>> {
                {"plate",plate},{"mate",new List<Surface> {Face("mate",1,0,0,0,1,20,21),inlet}} };
            var poses=parts.Keys.ToDictionary(n=>n,n=>new ScanLocation {Selection=n,Placement=new Pose()});
            var hardware=new Inventory();
            Func<bool,List<IntegrityFinding>> check=full=>TraceEngine.CheckAssembly(parts,poses,full?hardware:null,
                null,null,requireColors:true,includeHardware:full);
            var rows=check(false);
            Require(rows.Any(r=>r.Check=="Connection" && r.Status=="Matched") && !rows.Any(r=>r.Check=="O-ring"),
                "An early geometry check must not require an installed seal.");
            Func<IntegrityFinding> seal=()=>check(true).Single(r=>r.Check=="O-ring");
            var missing=seal();
            Require(missing.Status=="Error" && missing.Detail.Contains("Missing O-ring"),
                "A quarter-inch seat must require an O-ring even when none is modeled.");

            var ring=new Hardware { Name="seal",FileName="O-RING 250 OD.par",
                Pose=new Pose {Offset=new V(0,0,-.052)},Center=new V(0,0,-.026) };
            ring.Family=Hardware.FamilyOf(ring.FileName,ring.Name);
            hardware.Parts.Add(ring);
            Require(seal().Status=="Error","A legacy file name alone cannot prove a seal.");
            ring.LocalRingSpan=new V(.250,.250,.052);
            rows=check(true);
            Require(rows.Single(r=>r.Check=="O-ring").Status=="Matched" &&
                rows.Single(r=>r.Check=="Connection").Status=="Matched" && !rows.Any(r=>r.Check=="Open end"),
                "An aligned .250 seal with matching native dimensions must be recognized.");
            ring.LocalRingSpan=new V(.250,.244,.052);
            Require(seal().Status=="Error","Both ring diameters must match.");
            ring.LocalRingSpan=new V(.250,.250,.0625);
            Require(seal().Status=="Error","A legacy ring at the wrong modeled thickness was accepted.");
            ring.FileName="O-RING .250 OD P4300.par";
            ring.Family=Hardware.FamilyOf(ring.FileName,ring.Name);
            ring.LocalRingSpan=null;
            Require(seal().Status=="Matched","The size-specific P4300 ring was missed.");
            ring.Center=new V(.004,0,-.026);
            Require(seal().Status=="Error","A displaced small seal cannot pass on size alone.");
            ring.Center=new V(0,0,-.026);
            ring.Family="P4300 438";
            Require(seal().Status=="Error","The wrong ring family passed in a quarter-inch seat.");

            // Trace and clearance must reject the same lookalike pockets.
            Action ordinary=()=>Require(!TraceEngine.Check(plate,hardware).Any(r=>r.Check=="O-ring") &&
                TraceEngine.ClearanceFaces(plate,null).Contains(seat),"An ordinary bore was classified as a .250 gland.");
            seat.Color="Green";
            seat.Low[2]=-.060;
            ordinary();
            seat.Low[2]=-.052;
            feed.Origin[0]=.020;
            ordinary();
            feed.Origin[0]=0;
            plate.Remove(feed);
            floor.Edges=new[]{2};
            ordinary();
            Console.WriteLine("PASS quarter-inch face seals, legacy dimensions, missing and incorrect rings, and ordinary bores.");
        }
    }
}
