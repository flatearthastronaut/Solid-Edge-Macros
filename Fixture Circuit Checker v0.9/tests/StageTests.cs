using System;
using System.Collections.Generic;
using System.Linq;

namespace FixtureChecker
{
    // Geometry and closure checks share the same topology and placements.
    // Run without Solid Edge so a missing, renamed or broken accessory cannot
    // be mistaken for missing passage geometry during early design.
    internal static class StageTests
    {
        static void Require(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }

        static Surface Face(string part, int id, double d, double z, double end, params int[] edges)
        {
            double r=d/2;
            return new Surface {Selection=part, Id=id, Feature="Drill", Edges=edges,
                Kind=d>0 ? Surface.Cylinder : Surface.Plane, Radius=r, Color=d>0 ? "Blue" : "",
                Low=new[]{-r,-r,z}, High=new[]{r,r,end}, Axis=new[]{0.0,0.0,1.0}, Origin=new[]{0.0,0.0,z}};
        }

        static List<Surface> Through(string part)
        {
            return new List<Surface> {
                Face(part,1,0,0,0,1,3,4), Face(part,2,.25,0,1,1,2), Face(part,3,0,1,1,2,5,6)
            };
        }

        public static void Run()
        {
            var skipped = new List<PartChoice> {
                new PartChoice { Name="Chuck:1 / Stop:1", SourceFile="Stop.par", UnsupportedSolid=true },
                new PartChoice { Name="Chuck:2 / Stop:1", SourceFile="Stop.par", UnsupportedSolid=true },
                new PartChoice { Name="Hidden:1 / Stop:1", SourceFile="Stop.par", UnsupportedSolid=true, Visible=false },
                new PartChoice { Name="Chuck:1 / Plug:1", SourceFile="Plug.par", UnsupportedSolid=true }
            };
            var known = new List<IntegrityFinding> { new IntegrityFinding { InvalidSolidName=skipped[3].Name } };
            var warning = CombinedScan.SkippedSolids(skipped,known).Single();
            Require(warning.Status=="Review" && warning.Detail.Contains("2 occurrences") &&
                warning.Detail.Contains("Chuck:1") && warning.Detail.Contains("Chuck:2") && !warning.Detail.Contains("Hidden"),
                "Repeated unsupported solids should have one review per file. Exclude hidden and reported hardware.");
            var plate=Through("plate");
            var block=Through("block");
            var parts=new Dictionary<string,List<Surface>> {{"plate",plate},{"block",block}};
            var b=new Pose {Offset=new V(0,0,1)};
            var poses=new Dictionary<string,ScanLocation> {
                {"plate",new ScanLocation {Placement=new Pose()}},{"block",new ScanLocation {Placement=b}}
            };
            Func<List<IntegrityFinding>> early=()=>TraceEngine.CheckAssembly(parts,poses,null,null,null,
                requireColors:true,includeHardware:false);
            var rows=early();
            var trace=rows.Single(r=>r.Check=="Trace");
            Require(rows.Count==2 && trace.Status=="Traced" && !trace.DeadEnd &&
                trace.Detail.Contains("Geometry only") && trace.Members.Contains(block[1]) &&
                rows.Any(r=>r.Check=="Connection" && r.Status=="Matched" && r.Against!=null),
                "Aligned drills must continue without reporting a missing seal design or hardware.");
            block[1].Color="Red";
            Require(early().Single(r=>r.Check=="Trace").Status=="Error","Circuit-only missed a cross-feed.");
            block[1].Color="";
            try
            {
                early();
                throw new Exception("Early design cannot bypass required circuit colors.");
            }
            catch (CircuitColorException ex)
            {
                Require(ex.Missing.Single()==block[1],"Wrong uncolored continuation.");
            }
            block[1].Color="Blue";
            b.Offset=new V(.006,0,1);
            rows=early();
            Require(rows.Any(r=>r.Check=="Connection" && r.Status=="Error") && !rows.Any(r=>r.DeadEnd),
                "Misaligned mouths must be reported as a connection problem.");
            b.Offset=new V(0,0,1);

            // A selected plug's unpainted drive socket may sit at the joint.
            // With no inventory, the detached part file must still exclude it.
            var plug=Through("renamed");
            plug[1].Color="";
            parts.Add("renamed",plug);
            poses.Add("renamed",new ScanLocation {Placement=b,Part="SAE PLUG-4.par"});
            Require(early().Single(r=>r.Check=="Trace").Members.Length==2,"Drive socket altered the path.");
            parts.Remove("renamed");
            poses.Remove("renamed");

            // A checked joint remains a geometric match even if the subsequent
            // assembly check finds an empty seal recess on its mating side.
            block[1]=Face("block",2,.440,0,.052,1,7);
            block.Add(Face("block",4,0,.052,.052,7,8));
            block.Add(Face("block",5,.25,.052,1,8,2));
            var inventory=new Inventory();
            inventory.Warnings.Add("Unresolved component");
            var full=TraceEngine.CheckAssembly(parts,poses,inventory,null,null);
            rows=TraceEngine.CheckAssembly(parts,poses,inventory,null,null,includeHardware:false);
            Require(full.Any(r=>r.Check=="O-ring" && r.Status=="Error") && full.Any(r=>r.Check=="Component") &&
                rows.Count==2 && rows.All(r=>r.Check=="Connection" || r.Check=="Trace") &&
                rows.All(r=>!CombinedScan.Issue(r)) && rows.Single(r=>r.Check=="Trace").Members.SequenceEqual(
                    full.Single(r=>r.Check=="Trace").Members),"Deferred hardware changed geometry or leaked results.");

            // The same rectangular deck may contain a cutout. A physical
            // stop matters at both stages, an absent mating part does not.
            var backing=Face("plate",20,0,1,1,21,22,23);
            backing.Low=new[]{-1.0,-1.0,1.0};
            backing.High=new[]{1.0,1.0,1.0};
            parts["plate"]=new List<Surface> {backing};
            rows=TraceEngine.CheckAssembly(parts,poses,null,null,null,(f,p,d)=>f==backing,includeHardware:false);
            Require(rows.Any(r=>r.Check=="Connection" && r.Against==backing && r.Status=="Review" &&
                r.BlockedJoint && Advice.TabFor(r)==0 && r.Detail.Contains("dead end")) &&
                rows.Single(r=>r.Check=="Trace").DeadEnd,"An actual blocked port must stay visible.");

            // Add a side outlet so the main path can still flow. Only the
            // branch facing the solid plate should need a dead-end review.
            var tee=new List<Surface>(block);
            tee[4]=Face("block",5,.25,.052,1,8,2,9);
            var side=Face("block",6,.125,0,.5,9,10);
            side.Axis=new[]{1.0,0,0};
            side.Origin=new[]{0.0,0,.5};
            side.Low=new[]{0.0,-.0625,.4375};
            side.High=new[]{.5,.0625,.5625};
            var deck=Face("block",7,0,0,0,10,12,13);
            deck.Low=new[]{.5,-1.0,0};
            deck.High=new[]{.5,1.0,1};
            tee.Add(side);
            tee.Add(deck);
            parts["block"]=tee;
            rows=TraceEngine.CheckAssembly(parts,poses,null,null,null,(f,p,d)=>f==backing,includeHardware:false);
            Require(!rows.Single(r=>r.Check=="Trace").DeadEnd &&
                rows.Single(CombinedScan.Issue).BlockedJoint && rows.Single(CombinedScan.Issue).Against==backing,
                "An open route through a tee must not hide the local dead end or fail the whole path.");
            parts["block"]=block;
            parts.Remove("plate");
            poses["block"].Placement=null;
            Require(early().Single().Status=="Traced","An isolated part cannot prove its mate is missing.");
            poses["block"].Placement=b;
            block.RemoveAt(2);
            rows=early();
            Require(rows.Count==1 && rows.Single().DeadEnd && rows.Single().Status=="Error" &&
                !rows.Single().MissingMate,"A blind feed needs a trace error even with the mate check deferred.");

            // One opening plus a verified access seat still gives no possible
            // delivery route. A diameter alone cannot establish the seat.
            block[1]=Face("block",2,.238,0,.30,1,7);
            block[2]=Face("block",4,0,.30,.35,7,8);
            block[2].Kind=Surface.Cone;
            block[3]=Face("block",5,.125,.35,1,8,2);
            block.Add(Face("block",3,0,1,1,2,5,6));
            Require(!early().Single().DeadEnd,"Unconfirmed access seat treated as a plug.");
            block[1].Counterdrill=true;
            trace=early().Single();
            Require(trace.DeadEnd && trace.Detail.Contains("1 access seat") && !trace.Detail.Contains("matched plug"),
                "A known counterdrill cannot supply fluid or prove a plug is installed.");
            Require(TraceEngine.CheckAssembly(parts,poses,new Inventory(),null,null)
                .Any(r=>r.Status=="Error" && CombinedScan.IsPlug(r)), "Full mode must still check the empty seat.");
            Console.WriteLine("PASS circuits before hardware, joint geometry, color checks, accessory exclusion and dead ends.");
        }
    }
}
