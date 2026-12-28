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
                    SwitchView(form,true);
                    Press(form,"IntegrityTab");
                    Find<CheckBox>(form,"IssuesOnly").Checked=false;
                    var filter=Find<ComboBox>(form,"CheckType");
                    filter.SelectedIndex=filter.FindStringExact("Connections");
                    var grid=Find<DataGridView>(form,"IntegrityGrid");
                    Click(grid,grid.Rows.Cast<DataGridViewRow>().Single(r=>r.Tag==target));
                    Require(sets.Count==before+2,"Preview must include the unselected, nested seat. "+Status(form));
                    CheckSet(sets,before+1,1,Color.Cyan);
                    CheckSet(sets,before+2,1,Color.Magenta);
                    Press(form,"RestoreView");
                    Require(sets.Count==before && start.Matches(new Camera(view)),"Mating port preview cleanup failed.");
                }
                finally { form.Close(); }
            }
        }

        static void Check18722Recesses(CheckerWindow form,F.HighlightSets sets,int before,F.View view)
        {
            Press(form,"ClearancesTab");
            var grid=Find<DataGridView>(form,"ClearancesGrid");
            var option=Find<CheckBox>(form,"ExcludeCounterbores");
            var snapshot=form.TestSnapshot;
            int[] recesses={3928,3941,4007,4020,4086,4099,4165,4178};
            foreach (bool exclude in new[]{true,false})
            {
                option.Checked=exclude;
                var rows=Findings<Finding>(grid);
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
                Require(Status(form).Contains("Cyan "+CheckerWindow.GapSurface(pair.First)) &&
                    Status(form).Contains("Magenta "+CheckerWindow.GapSurface(pair.Second)),
                    "Preview should identify the two measured faces.");
                Press(form,"RestoreView");
            }
            SwitchView(form,false);
            var basic=Find<CheckBox>(form,"BasicExcludeCounterbores");
            Require(!basic.Checked,"Basic View lost the counterbore choice.");
            basic.Checked=true;
            SwitchView(form,true);
            Require(option.Checked && snapshot==form.TestSnapshot && Findings<Finding>(grid).Any(r=>
                r.First.Id==6294 && r.Second.Id==3775),"Basic View failed to restore the drill without rescanning.");
        }

        static void CheckSensing18722(Form form,CombinedScan scan,DataGridView grid,ComboBox filter,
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
            filter.SelectedIndex=filter.FindStringExact("Connections");
            var displayed=Findings<IntegrityFinding>(grid);
            Require(tips.All(displayed.Contains),"Matched sensing outlets are missing from Connections.");
            Click(grid,grid.Rows.Cast<DataGridViewRow>().Single(r=>r.Tag==tips[0]));
            Require(sets.Count==before+1,"Sensing outlet preview failed. "+Status(form));
            CheckSet(sets,before+1,1,Color.Cyan);
            Capture(form,"18722-sensing");
            Press(form,"RestoreView");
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
                    var rows=scan.Integrity;
                    var sockets=rows.Where(r=>r.Detail.StartsWith("External tube end aligns")).ToList();
                    var stems=rows.Where(r=>r.Detail.StartsWith("Fitting reaches")).ToList();
                    var routes=rows.Where(r=>r.Check=="Trace" && r.Members.Any(s=>s.Feature=="External tube")).ToList();
                    foreach (var row in routes.Concat(rows.Where(r=>r.Check=="Connection" && r.Status!="Matched")))
                        Console.WriteLine(row.Circuit+" "+row.Status+" "+(row.First==null?"":row.First.Selection)+" "+row.Detail);
                    Console.WriteLine("External sockets="+sockets.Count+" stems="+stems.Count+" routes="+routes.Count);
                    var grid=Find<DataGridView>(form,"IntegrityGrid");
                    var filter=Find<ComboBox>(form,"CheckType");
                    Find<CheckBox>(form,"IssuesOnly").Checked=false;
                    CheckSensing18722(form,scan,grid,filter,sets,before);
                    filter.SelectedIndex=filter.FindStringExact("External lines");
                    Require(filter.SelectedIndex>0 && Findings<IntegrityFinding>(grid).Length==rows.Count(r=>r.External),
                        "The external lines filter should include every tube and fitting result.");
                    var end=sockets.First(r=>r.Circuit=="Blue");
                    Click(grid,grid.Rows.Cast<DataGridViewRow>().Single(r=>r.Tag==end));
                    Require(sets.Count==before+2,"Tube joint preview failed. "+Status(form));
                    CheckSet(sets,before+1,1,Color.Cyan);
                    CheckSet(sets,before+2,1,Color.Magenta);
                    Press(form,"RestoreView");
                    filter.SelectedIndex=filter.FindStringExact("Trace");
                    var blue=routes.Single(r=>r.Circuit=="Blue");
                    var stops=blue.Members.Where(s=>s.Selection.Contains("PART STOP_18722.par")).ToArray();
                    Require(stops.Count(s=>s.Feature=="Hole_19" && s.Diameter(.040))==6 &&
                        stops.All(s=>s.Feature=="Hole_18" || s.Feature=="Hole_19"),
                        "The blue trace must reach all six outlets without following the outside chamfer into screw holes.");
                    Click(grid,grid.Rows.Cast<DataGridViewRow>().Single(r=>r.Tag==blue));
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
