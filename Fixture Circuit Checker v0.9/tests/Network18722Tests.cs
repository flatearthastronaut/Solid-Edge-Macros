using System;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Hammill.Automation;
using A=SolidEdge.Assembly.Interop;
using F=SolidEdge.Framework.Interop;

namespace FixtureChecker
{
    internal static partial class WindowSmoke
    {
        // Hole_70 is plain on the plate. Each matching recess belongs to a
        // different, unpainted stop. All six use the same legacy ring file.
        static IntegrityFinding CheckBlueSeals(CombinedScan scan,bool manual)
        {
            var rows=scan.Integrity.Where(r=>r.First!=null && r.First.Feature=="Hole_70" &&
                r.First.Selection.StartsWith("MTG PLATE") && r.Circuit=="Blue").ToList();
            var joints=rows.Where(r=>r.Check=="Connection").ToArray();
            var seals=rows.Where(r=>r.Check=="O-ring").ToArray();
            Console.WriteLine("18722 {0} parts. Blue joints={1}, rings={2}, open ends={3}.",
                scan.Locations.Count,joints.Length,seals.Count(r=>r.Status=="Matched"),rows.Count(r=>r.Check=="Open end"));
            foreach (var row in rows.Where(r=>r.Check!="Trace"))
                Console.WriteLine(row.First.Caption+" "+row.Status+" "+row.Check+" "+row.Detail);
            Require(!rows.Any(r=>r.Check=="Open end") && joints.Length==6 && seals.Length==6 &&
                joints.All(j=>j.Status=="Matched" && j.Against!=null && j.Against.Feature=="Hole_18" &&
                    j.Against.Selection.Contains("PART STOP_18722.par") && j.Against.Diameter(.500) &&
                    scan.PreviewLocations.ContainsKey(j.Against.Selection) &&
                    scan.Locations.ContainsKey(j.Against.Selection)!=manual &&
                    seals.Count(s=>s.First==j.First && s.Status=="Matched" && s.Against==j.Against)==1) &&
                joints.Select(j=>j.Against.Selection).Distinct().Count()==6,
                "All six blue openings need unique matching part stops and seated rings, including rotated instances.");
            return joints.Single(j=>j.First.Id==4567);
        }

        // The two grippers reuse both local port IDs. Verify the full parent
        // occurrence and the individual ring so a swapped pair cannot pass.
        static void CheckGripperSeals(CheckerWindow form,int previewSeat,F.HighlightSets sets,int before,F.View view,Camera start)
        {
            var scan=form.TestSnapshot;
            var expected=new[] {
                new { Seat=3941, Hole="Hole_54", Gripper=1, Port=1954, Ring=1 },
                new { Seat=4099, Hole="Hole_56", Gripper=1, Port=1994, Ring=2 },
                new { Seat=4020, Hole="Hole_54", Gripper=2, Port=1954, Ring=3 },
                new { Seat=4178, Hole="Hole_56", Gripper=2, Port=1994, Ring=4 }
            };
            IntegrityFinding preview=null;
            foreach(var e in expected)
            {
                string body="ASS'Y-PART_18722.asm:"+e.Gripper+" / GRS33-5-32x8-L11-UB99-FSR2_Open-Extend.asm:1"+
                    " / BODY_GRS33-5-32x8-L11-UB99-FSR2_Open-Extend.par:1";
                var rows=scan.Integrity.Where(r=>r.First!=null && r.First.Selection.StartsWith("MTG PLATE") &&
                    r.First.Feature==e.Hole && r.First.Id==e.Seat).ToArray();
                foreach(var row in rows.Where(r=>r.Check!="Trace"))
                    Console.WriteLine(row.First.Caption+" "+row.Status+" "+row.Check+" "+row.Detail);
                var joint=rows.SingleOrDefault(r=>r.Check=="Connection");
                var seal=rows.SingleOrDefault(r=>r.Check=="O-ring");
                Require(joint!=null && joint.Status=="Matched" && joint.First.Diameter(.250) &&
                    joint.Against!=null && joint.Against.Selection==body && joint.Against.Id==e.Port &&
                    joint.Against.Diameter(2.0/25.4) && !rows.Any(r=>r.Check=="Open end" || r.MissingMate),
                    "Expected an aligned gripper port for plate seat "+e.Seat+" at "+body+".");
                Require(seal!=null && seal.Status=="Matched" && seal.First==joint.First &&
                    seal.Detail.EndsWith("O-RING 250 OD.par:"+e.Ring,StringComparison.OrdinalIgnoreCase),
                    "Wrong or unverified .250 O-ring at plate seat "+e.Seat+".");
                Require(scan.PreviewLocations.ContainsKey(body) && scan.PreviewLocations[body].ExcludedMate &&
                    !scan.Locations.ContainsKey(body) && !scan.Integrity.Any(r=>r.Check=="Trace" &&
                        r.Members.Any(m=>m.Selection==body)) &&
                    !scan.Measurements.Concat(scan.WithCounterbores).Any(g=>g.First.Selection==body || g.Second.Selection==body),
                    "The excluded gripper body must be available for joint previews only, outside both clearance lists.");
                if(e.Seat==previewSeat) preview=joint;
            }
            form.PreviewForTest(preview);
            Require(sets.Count==before+2,"Gripper port preview failed. "+Status(form));
            CheckSet(sets,before+1,1,Color.Cyan);
            CheckSet(sets,before+2,1,Color.Magenta);
            Press(form,"RestoreView");
            Require(sets.Count==before && start.Matches(new Camera(view)) && form.TestSnapshot==scan,
                "Reset view must clear the gripper port preview without losing the scan.");
        }

        static void Manual18722(F.HighlightSets sets,int before,F.View view,Camera start)
        {
            using (var form=new CheckerWindow(false,true,true))
            {
                form.Show();
                try
                {
                    WaitForWork(form);
                    var picker=Find<PartPicker>(form,"Part");
                    WithChecklist(form,dialog=>{
                        Press(dialog,"SelectCircuits");
                        Press(dialog,"ConfirmParts");
                    });
                    Require(!picker.AllVisibleSelected && picker.SelectedNames.Length==13,
                        "Expected only the plate, six clamps and six spacers.");
                    RunChecks(form,"18722-selected-drills",null,true,missing=>Require(
                        missing.All(s=>!s.Selection.Contains("PART STOP_18722.par")),
                        "The mating component is not a selected circuit part."));
                    var scan=form.TestSnapshot;
                    Require(scan!=null && scan.Locations.Count==13 && scan.TubeCount==15 && scan.HardwareChecked &&
                        !scan.Measurements.Any(g=>g.First.Selection.Contains("PART STOP_18722.par")),
                        "Checking the seal must not change the selection or add clearance parts. "+Status(form));
                    var target=CheckBlueSeals(scan,true);
                    // Successful joints are deliberately absent from the issue list.
                    // Exercise their original CAD preview through the test build only.
                    form.PreviewForTest(target);
                    Require(sets.Count==before+2,"Preview must include the unselected, nested seat. "+Status(form));
                    CheckSet(sets,before+1,1,Color.Cyan);
                    CheckSet(sets,before+2,1,Color.Magenta);
                    Press(form,"RestoreView");
                    Require(sets.Count==before && start.Matches(new Camera(view)),"Mating port preview cleanup failed.");
                    CheckGripperSeals(form,3941,sets,before,view,start);
                }
                finally { form.Close(); }
            }
        }

        static void Check18722Recesses(CheckerWindow form,F.HighlightSets sets,int before,F.View view)
        {
            var grid=ExpandedList(form);
            var option=Find<CheckBox>(form,"ExcludeCounterbores");
            var snapshot=form.TestSnapshot;
            int[] recesses={3928,3941,4007,4020,4086,4099,4165,4178};
            foreach (bool exclude in new[]{true,false})
            {
                option.Checked=exclude;
                var rows=Findings<Finding>(ExpandedList(form));
                foreach(var child in grid.Rows.Cast<DataGridViewRow>().Where(r=>r.Tag is Finding))
                {
                    var finding=(Finding)child.Tag;
                    string hover=child.Cells[0].ToolTipText;
                    var a=finding.First.Selection;
                    var b=finding.Second.Selection;
                    int left=hover.IndexOf(a,StringComparison.Ordinal);
                    Require(left>=0 && hover.IndexOf(b,left+a.Length,StringComparison.Ordinal)>=0 &&
                        hover.Contains(finding.First.Caption) && hover.Contains(finding.Second.Caption),
                        "Both occurrence paths and feature IDs must survive on each gap or contact row.");
                }
                var targets=rows.Where(r=>r.First.Feature=="Hole_56" && r.Second.Feature=="Hole_50").ToList();
                Require(targets.Count==2 && targets.All(r=>r.Gap.HasValue &&
                    Math.Abs(r.Gap.Value-(exclude ? .112786512 : .032786512))<.000001),
                    "Both Hole_56 drills must be measured separately from their face-seal recesses.");
                if (exclude)
                    Require(!ClearanceResults.Members(rows).Any(f=>f.Selection.StartsWith("MTG PLATE") &&
                        recesses.Contains(f.Id)) && targets.All(r=>r.First.Diameter(.090)),
                        "An excluded wall or floor still contributes to a gap or highlight.");
                var pair=targets.Single(r=>r.Second.Id==3775);
                Console.WriteLine("Hole_56 [{0}] to Hole_50 [3775], exclude={1}, gap={2:0.000000} in",
                    pair.First.Id,exclude,pair.Gap);
                InspectGap(form,grid,grid.Rows.Cast<DataGridViewRow>().Single(r=>r.Tag==pair),sets,before,view);
                var visible=grid.GetRowDisplayRectangle(grid.CurrentCell.RowIndex,false);
                Require(visible.Top>=0 && visible.Height==grid.CurrentRow.Height && visible.Bottom<=grid.ClientSize.Height,
                    "The measured row was clipped during preview.");
                if(exclude) Capture(form,"18722-gap");
                string hint=form.TestToolTip(Find<Button>(form,"RestoreView"));
                Require(!Find<Control>(form,"MessageBar").Visible &&
                    hint.Contains("Cyan "+CheckerWindow.GapSurface(pair.First)) &&
                    hint.Contains("Magenta "+CheckerWindow.GapSurface(pair.Second)),
                    "Preview should identify the measured faces without a footer.");
                Press(form,"RestoreView");
            }
            option.Checked=true;
            grid=ExpandedList(form);
            Require(option.Checked && snapshot==form.TestSnapshot && Findings<Finding>(grid).Any(r=>
                r.First.Id==6294 && r.Second.Id==3775),"Basic View failed to restore the drill without rescanning.");
        }

        static void CheckSensing18722(Form form,CombinedScan scan,
            F.HighlightSets sets,int before)
        {
            var tips=scan.Integrity.Where(r=>r.Check==TraceEngine.SensingCheck).ToArray();
            var blue=scan.Integrity.Single(r=>r.Check=="Trace" && r.Circuit=="Blue" &&
                r.Members.Any(f=>f.Feature=="External tube"));
            Console.WriteLine("Sensing limit {0:0.0000}, outlets {1}. {2}",scan.MaxSensingDiameter,tips.Length,blue.Detail);
            foreach (var r in scan.Integrity.Where(r=>r.Circuit=="Blue" && r.Check=="Open end"))
                Console.WriteLine("Remaining opening: "+r.First.Selection+" "+r.First.Caption);
            Require(scan.MaxSensingDiameter==.0625 && !scan.AllowedUncoloredDrills.HasValue &&
                tips.Length==6 && tips.Select(t=>t.First.Selection).Distinct().Count()==6 &&
                tips.All(t=>t.Status=="Matched" && t.Circuit=="Blue" && t.First.Feature=="Hole_19" &&
                    t.First.Diameter(.040) && t.First.Circuit=="" && t.First.ClearanceCircuit=="Blue" &&
                    !scan.Uncolored.Contains(t.First.Selection) && blue.Members.Contains(t.First)) &&
                !blue.DeadEnd && !scan.Integrity.Any(r=>r.Check=="Open end" && r.First.Feature=="Hole_19"),
                "Six sensing tips should inherit only their fixture feed and remain in the blue trace and gap checks.");
            var displayed=Findings<IntegrityFinding>(ExpandedList(form));
            Require(!tips.Any(displayed.Contains),"Successful sensing tips should not appear as issues.");
            ((CheckerWindow)form).PreviewForTest(tips[0]);
            Require(sets.Count==before+1,"Sensing outlet preview failed. "+Status(form));
            CheckSet(sets,before+1,1,Color.Cyan);
            Capture(form,"18722-sensing");
            Press(form,"RestoreView");
        }

        // Verify native evidence at each actual joint. Counting the same
        // repeated fitting 22 times would miss the split elbow and the
        // angled ports on both handed clamp models.
        static void CheckFittingThreads18722(CheckerWindow form,CombinedScan scan,
            F.HighlightSets sets,int before,F.View view,Camera start)
        {
            var rows=scan.Integrity.Where(r=>r.External &&
                (r.Check=="Thread mismatch" || r.Check=="Fitting")).ToArray();
            foreach(var r in rows)
                Console.WriteLine("{0} {1} [{2}] / {3} [{4}] {5}",r.Check,r.First.Selection,
                    r.First.Id,r.Against.Selection,r.Against.Id,r.Detail);
            Require(rows.Length==22 && rows.Select(r=>r.Against.Selection).Distinct().Count()==22 &&
                rows.All(r=>r.Check=="Fitting" && r.Status=="Matched" && r.First.Inside && !r.Against.Inside &&
                    r.First.Thread=="7/16-20 UNF" && r.Against.Thread==r.First.Thread &&
                    r.First.ThreadLeft==false && r.Against.ThreadLeft==false && r.Against.Diameter(.4375) &&
                    !CombinedScan.Issue(r) && r.Detail.StartsWith("Threads match")),
                "All 22 fitting threads should match without creating warnings.");
            var clamp=rows.Where(r=>r.First.Selection.Contains("14-6209-01")).ToArray();
            Require(clamp.Length==10 && clamp.All(r=>r.First.Diameter(.392) &&
                    (r.First.Color=="Green" || r.First.Color=="Red")) &&
                rows.Count(r=>r.First.Selection.StartsWith("MTG PLATE") && r.First.Diameter(.3906))==12,
                "The twelve tapped plate walls and ten colored clamp walls must keep their original roles.");
            foreach(var row in new[]{clamp.First(),rows.First(r=>r.First.Selection.StartsWith("MTG PLATE"))})
            {
                form.PreviewForTest(row);
                Require(sets.Count==before+2 && !Find<Control>(form,"MessageBar").Visible,
                    "Preview must highlight both threads without a duplicate footer.");
                CheckSet(sets,before+1,1,Color.Cyan);
                CheckSet(sets,before+2,1,Color.Magenta);
                Press(form,"RestoreView");
                Require(sets.Count==before && start.Matches(new Camera(view)),"Thread preview cleanup failed.");
            }
            Console.WriteLine("PASS 18722 silent thread matches on 12 plate and 10 clamp ports with paired previews.");
        }

        // Run only against the open example, never as part of offline tests.
        public static void Network18722()
        {
            using (var scope=new ComScope())
            {
                var app=(F.Application)scope.Own(Marshal.GetActiveObject("SolidEdge.Application"));
                var doc=(object)scope.Own((object)app.ActiveDocument) as A.AssemblyDocument;
                Require(doc!=null && String.Equals(doc.Name,"ASSEMBLY_18722.asm",StringComparison.OrdinalIgnoreCase),
                    "Activate ASSEMBLY_18722.asm before running this test.");
                var states=ComponentStates(doc);
                var sets=(F.HighlightSets)scope.Own(doc.HighlightSets);
                var window=(F.Window)scope.Own((object)app.ActiveWindow);
                var view=(F.View)scope.Own(window.View);
                int before=sets.Count;
                var start=new Camera(view);
                Manual18722(sets,before,view,start);
                Require(states.SequenceEqual(ComponentStates(doc)),"Manual check did not restore activation.");
                CheckAssemblyWindow("18722",missing=>Require(missing.All(s=>s.Feature!="External tube" &&
                    s.Feature!="Hole_16" && s.Feature!="Pattern_3" && s.Feature!="Round_5"),
                    "Unrelated mounting holes or external tubes were flagged for color."),(form,scan)=>{
                    Require(scan.HardwareChecked && scan.ExternalChecked && scan.TubeCount==15,
                        "The full run should find all 15 visible tubes.");
                    CheckBlueSeals(scan,false);
                    CheckGripperSeals((CheckerWindow)form,4178,sets,before,view,start);
                    var rows=scan.Integrity;
                    var sockets=rows.Where(r=>r.Detail.StartsWith("External tube end aligns")).ToList();
                    var stems=rows.Where(r=>r.Detail.StartsWith("Fitting reaches")).ToList();
                    var routes=rows.Where(r=>r.Check=="Trace" && r.Members.Any(s=>s.Feature=="External tube")).ToList();
                    foreach (var row in routes.Concat(rows.Where(r=>r.Check=="Connection" && r.Status!="Matched")))
                        Console.WriteLine(row.Circuit+" "+row.Status+" "+(row.First==null?"":row.First.Selection)+" "+row.Detail);
                    Console.WriteLine("External sockets="+sockets.Count+" stems="+stems.Count+" routes="+routes.Count);
                    var grid=ExpandedList(form);
                    int gaps=Findings<Finding>(grid).Length;
                    int circuits=Findings<IntegrityFinding>(grid).Length+gaps;
                    int fix=Findings<IntegrityFinding>(grid).Count(r=>r.Status=="Error");
                    Console.WriteLine("18722 circuit findings={0}, fix={1}, clearance pairs={2}",circuits,fix,gaps);
                    Require(gaps==65 && circuits==72 && fix==2 && scan.Locations.Count==156 &&
                        !scan.Integrity.Any(r=>r.Check=="Open end"),
                        "Expected four resolved gripper openings and unchanged gap and cross-feed counts on 156 parts.");
                    Press(form,"HardwareTab");
                    var second=ExpandedList(form);
                    var hardware=Findings<IntegrityFinding>(second);
                    Require(hardware.Length==17 && !Findings<Finding>(second).Any() &&
                        hardware.Count(r=>r.Status=="Error" && CombinedScan.IsPlug(r) && r.Detail.StartsWith("No matching plug"))==5 &&
                        hardware.Count(r=>r.Status=="Review" && r.ClampSealReview)==12,
                        "Expected only five missing plugs and twelve independent clamp seal reviews.");
                    Capture(form,"18722-hardware");
                    CheckFittingThreads18722((CheckerWindow)form,scan,sets,before,view,start);
                    Press(form,"CircuitTab");
                    CheckSensing18722(form,scan,sets,before);
                    var end=sockets.First(r=>r.Circuit=="Blue");
                    ((CheckerWindow)form).PreviewForTest(end);
                    Require(sets.Count==before+2,"Tube joint preview failed. "+Status(form));
                    CheckSet(sets,before+1,1,Color.Cyan);
                    CheckSet(sets,before+2,1,Color.Magenta);
                    Press(form,"RestoreView");
                    var blue=routes.Single(r=>r.Circuit=="Blue");
                    var stops=blue.Members.Where(s=>s.Selection.Contains("PART STOP_18722.par")).ToArray();
                    Require(stops.Count(s=>s.Feature=="Hole_19" && s.Diameter(.040))==6 &&
                        stops.All(s=>s.Feature=="Hole_18" || s.Feature=="Hole_19"),
                        "The blue trace must reach all six outlets without following the outside chamfer into screw holes.");
                    // Exercise the operator's Trace circuit button via an actual sensing gap.
                    var stopGap=grid.Rows.Cast<DataGridViewRow>().First(r=>r.Tag is Finding &&
                        ((Finding)r.Tag).First.Selection.Contains("PART STOP_18722.par") &&
                        ((Finding)r.Tag).First.Feature=="Hole_18");
                    Click(grid,stopGap);
                    Press(form,"TraceIssue");
                    Require(sets.Count==before+1,"Combined trace failed. "+Status(form));
                    Capture(form,"18722-trace");
                    Press(form,"RestoreView");
                    Require(sets.Count==before && start.Matches(new Camera(view)),"Reset view failed.");
                    Require(sockets.Count==30 && sockets.GroupBy(r=>r.First.Selection).Count(g=>g.Count()==2)==15,
                        "Each routed occurrence should have two distinct mates.");
                    Require(stems.Count==22 && stems.Select(r=>r.Against.Selection).Distinct().Count()==22,
                        "Every elbow, straight and tee should reach one port.");
                    Require(blue.Members.Where(f=>f.Feature=="External tube").Select(f=>f.Selection).Distinct().Count()==3 &&
                        blue.Members.Any(f=>f.Selection.StartsWith("MTG PLATE")),"Incomplete blue circuit.");
                    foreach (var style in new[]{"Green","Red"})
                    {
                        var conflict=routes.Single(r=>CombinedScan.Includes(r,style+" (dull)"));
                        Require(conflict.Status=="Error" && CombinedScan.Includes(conflict,style+" plastic") &&
                            !CombinedScan.Includes(conflict,style) && conflict.Detail.Contains("cross-feed"),
                            "Dull and plastic styles must stay separate from each other and the plain style.");
                    }
                    var backed=rows.Where(r=>r.Check=="Block-off" && r.First!=null &&
                        r.First.Selection.Contains("SPACER-ALT")).ToArray();
                    Console.WriteLine("Spacer stops="+backed.Length+" errors="+rows.Count(r=>r.DeadEnd));
                    Require(backed.Length==6 && backed.All(r=>r.Status=="Matched" &&
                        rows.Any(seal=>seal.Check=="O-ring" && seal.First==r.First && seal.Status=="Matched") &&
                        rows.Any(t=>t.Check=="Trace" && t.Members.Contains(r.First) && !t.DeadEnd &&
                            t.Status=="Traced" && t.Detail.Contains("Alternate inlet"))),
                        "The six externally plumbed spacer stops still need six matched closures.");
                    Require(routes.Count(r=>r.Status=="Review" && r.Detail.Contains("Only clamp ports"))==2,
                        "Check the source of both green clamp-to-clamp lines.");
                    CheckBulk(form,grid,sets,before,start,view);
                    // The temporary highlight button must restore the two typed limits
                    // and release its CAD set without starting another scan.
                    Press(form,"HighlightAll");
                    Require(sets.Count==before+1 && Find<Button>(form,"HighlightAll").Text.Trim()=="Clear highlights",
                        "No clear action after highlighting.");
                    Capture(form,"18722-slider");
                    Press(form,"HighlightAll");
                    Require(sets.Count==before && Findings<Finding>(grid).Length==gaps &&
                        ((CheckerWindow)form).TestSnapshot==scan && !Find<Control>(form,"MessageBar").Visible,
                        "Clear highlights failed to recover the configured list.");
                    Check18722Recesses((CheckerWindow)form,sets,before,view);
                    Capture(form,"18722-limits");
                    // Lower the limit below the actual tips. They should
                    // again require paint. Close the prompt without override.
                    Find<TextBox>(form,"MaxSensingDiameter").Text=".039";
                    var missingTips=RunChecks(form,"18722-below-limit");
                    Require(missingTips!=null && missingTips.Length==6 &&
                        missingTips.All(f=>f.Feature=="Hole_19" && f.Diameter(.040)),
                        "A smaller maximum must stop recognizing the six .040 tips on the next scan.");
                    Console.WriteLine("PASS 18722 six .040 sensing tips at .0625, six ordinary tips at .039.");
                },true);
                Require(states.SequenceEqual(ComponentStates(doc)) && sets.Count==before && start.Matches(new Camera(view)),
                    "Assembly activation, camera or highlight state changed.");
                Console.WriteLine("PASS 18722 external routes, sockets, ports, distinct finishes, alternate inlets, highlights and cleanup.");
            }
        }
    }
}
