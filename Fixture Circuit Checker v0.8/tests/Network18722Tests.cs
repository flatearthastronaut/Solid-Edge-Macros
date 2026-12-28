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
                CheckAssemblyWindow("18722",missing=>Require(missing.All(s=>s.Feature!="External tube"),
                    "Every external line has an occurrence color."),(form,scan)=>{
                    Require(scan.HardwareChecked && scan.ExternalChecked && scan.TubeCount==15,
                        "The full run should find all 15 visible tubes.");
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
                },true);
                Require(states.SequenceEqual(ComponentStates(doc)) && sets.Count==before && start.Matches(new Camera(view)),
                    "Assembly activation, camera or highlight state changed.");
                Console.WriteLine("PASS 18722 external routes, sockets, ports, distinct finishes, alternate inlets, highlights and cleanup.");
            }
        }
    }
}
