using System;
using System.Collections.Generic;
using System.Linq;

namespace FixtureChecker
{
    internal static class FittingThreadTests
    {
        static void Require(bool ok,string reason)
        {
            if (!ok) throw new InvalidOperationException(reason);
        }

        // Exercise the actual tube -> adapter -> plate path. In particular,
        // thread evidence has to come from the OD and the tap, not the flow
        // bore, spotface, socket or a thread on the other end of the adapter.
        public static void Run(Dictionary<string,List<Surface>> parts,Dictionary<string,ScanLocation> locations,
            ExternalInventory data)
        {
            var original=data.Extra["adapter"];
            var adapter=data.Extra["adapter"]=original.Select(f=>f.ForOccurrence("adapter")).ToList();
            var port=parts["plate"].Select(f=>f.ForOccurrence("plate")).ToList();
            var bodies=new Dictionary<string,List<Surface>> { {"plate",port} };
            var tap=port[4];
            var male=adapter[5];
            tap.ThreadStandard="inch";
            tap.ThreadLeft=false;
            port[1].Thread="9/16-18 UNF";
            adapter[3].Thread=tap.Thread;
            adapter[3].ThreadLeft=false;
            male.ThreadStandard="ANSI Inch";
            male.ThreadLeft=false;
            male.Low=new[]{-male.Radius,-male.Radius,.24};
            male.High=new[]{male.Radius,male.Radius,.47};
            Func<bool,List<IntegrityFinding>> scan=full=>TraceEngine.CheckAssembly(
                bodies,locations,full?new Inventory():null,null,null,requireColors:true,includeHardware:full,external:data);
            Func<IntegrityFinding,bool> joint=r=>r.External &&
                (r.Check=="Fitting" || r.Check=="Thread mismatch");
            Func<IntegrityFinding> check=()=>scan(true).Single(joint);
            Action<string> unverified=reason=>{
                var r=check();
                Require(r.Check=="Fitting" && r.Status=="Review" && r.Detail.StartsWith("Thread unverified."),reason);
            };
            unverified("An unthreaded OD borrowed a designation from a flow bore.");
            male.Thread="7/16-20 UNF-2A";
            Require(!scan(false).Any(joint),"Circuits only must not check fitting threads.");
            var rows=scan(true);
            var row=rows.Single(joint);
            Require(row.Check=="Fitting" && row.Status=="Matched" && row.Detail.StartsWith("Threads match") &&
                row.First==tap && row.Against==male && CombinedScan.TraceFor(rows,row)!=null &&
                !Advice.Groups(rows,new Finding[0]).Any(g=>g.Items.Contains(row)),
                "Retain both matching walls and trace lookup without a routine fitting warning.");
            foreach (var wrong in new[]{"9/16-20 UNF","7/16-18 UNF","7/16-20 UNS"})
            {
                male.Thread=wrong;
                row=check();
                Require(row.Status=="Error" && row.Check=="Thread mismatch" && row.Detail.Contains(wrong) &&
                    row.Detail.Contains(tap.Thread),"A nominal, pitch or series mismatch was lost.");
            }
            male.Thread="7/16-20";
            unverified("An incomplete thread series passed.");
            male.Thread=tap.Thread;
            male.ThreadLeft=true;
            Require(check().Check=="Thread mismatch","Opposite hands matched.");
            male.ThreadLeft=null;
            unverified("Missing hand was assumed right-handed.");
            male.ThreadLeft=false;
            tap.ThreadConflict=true;
            unverified("Conflicting native port evidence passed.");
            tap.ThreadConflict=false;

            var second=male.ForOccurrence("adapter");
            second.Id=7;
            second.Edges=new[]{90,91};
            adapter.Add(second);
            Require(check().Against==male,"Matching halves of a split OD must have a deterministic highlight.");
            second.Thread="3/4-16 UNF";
            unverified("Different tags on a split cylinder resolved by enumeration order.");
            second.Low=new[]{-second.Radius,-second.Radius,-.48};
            second.High=new[]{second.Radius,second.Radius,-.25};
            Require(check().Status=="Matched","The tube-end thread interfered with a port-end match.");
            male.Thread=null;
            unverified("A remote thread was accepted in place of a missing stem thread.");
            data.Extra["adapter"]=original;
            Console.WriteLine("PASS fitting thread evidence, mismatch, ambiguity, split and remote surfaces.");
        }

        // This fixture rotates the fitting into a clamp side inlet. The same
        // tube reaches a second occurrence with a different fitting.
        public static void Clamp(Func<ExternalInventory,bool,List<IntegrityFinding>> scan,ExternalInventory data,
            Surface wall)
        {
            var male=data.Extra["near"][5];
            wall.Thread="M12 x 1.50";
            male.Thread="M12X1.5";
            wall.ThreadStandard="ISO Metric";
            male.ThreadStandard="Metric";
            male.ThreadLeft=wall.ThreadLeft=false;
            var rows=scan(data,true);
            Require(rows.Any(r=>r.First==wall && r.Against==male && r.Check=="Fitting" && r.Status=="Matched") &&
                rows.Any(r=>r.Check=="O-ring" && r.Status=="Error") &&
                rows.Any(r=>r.Check=="Fitting" && r.First!=null && r.First.Selection=="remote" && r.Status=="Review"),
                "A rotated metric joint must not certify another occurrence or suppress a missing ring.");
            male.Thread="M12X1.25";
            Require(scan(data,true).Any(r=>r.First==wall && r.Check=="Thread mismatch"),"Different metric pitches matched.");
            male.Thread="M12";
            Require(scan(data,true).Any(r=>r.First==wall && r.Check=="Fitting" && r.Status=="Review"),
                "An implicit metric pitch passed.");
            male.Thread=wall.Thread=male.ThreadStandard=wall.ThreadStandard=null;
            male.ThreadLeft=wall.ThreadLeft=null;
        }
    }
}
