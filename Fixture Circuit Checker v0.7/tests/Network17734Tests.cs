using System;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Hammill.Automation;
using A = SolidEdge.Assembly.Interop;
using F = SolidEdge.Framework.Interop;

namespace FixtureChecker
{
    // Only the opt-in test assembly needs access to the current witness.
    internal sealed partial class CheckerWindow
    {
        internal GapOverlay TestDistanceLine { get { return preview==null ? null : preview.DistanceLine; } }
    }

    internal static partial class WindowSmoke
    {
        static Point ProjectGapPoint(F.View view,V point)
        {
            int x,y;
            view.TransformModelToDC(point.X,point.Y,point.Z,out x,out y);
            return new Point(x,y);
        }

        static void CheckGapProjection(GapOverlay line,F.View view)
        {
            // Let the form STA handle its redraw timer after zooming. An
            // end-on segment can legitimately project to a single pixel.
            var clock=Stopwatch.StartNew();
            do
            {
                Application.DoEvents();
                if (line.Visible && !line.IsDisposed && line.FirstPixel==ProjectGapPoint(view,line.First) &&
                    line.SecondPixel==ProjectGapPoint(view,line.Second)) return;
                System.Threading.Thread.Sleep(25);
            } while (clock.ElapsedMilliseconds<3000);
            throw new InvalidOperationException("The gap line did not follow the Solid Edge view.");
        }

        static GapOverlay InspectGap(CheckerWindow form,DataGridView grid,DataGridViewRow row,
            F.HighlightSets sets,int before,F.View view)
        {
            var pair=(Finding)row.Tag;
            Click(grid,row);
            var line=form.TestDistanceLine;
            Require(line!=null && sets.Count==before+2,"No measured gap preview. "+Status(form));
            CheckSet(sets,before+1,FaceCount(pair.FirstFaces),Color.Cyan);
            CheckSet(sets,before+2,FaceCount(pair.SecondFaces),Color.Magenta);
            // Compare the actual segment, in assembly metres, to the raw
            // stored gap. The three-place display text is rounded.
            Require(Math.Abs(line.GapInches-pair.Gap.Value)<.000001 &&
                Math.Abs((line.Second-line.First).Length/.0254-pair.Gap.Value)<.000001,
                "The witness does not span the measured minimum distance.");
            CheckGapProjection(line,view);
            return line;
        }

        static GapOverlay Check17734Gaps(CheckerWindow form,F.HighlightSets sets,int before,F.View view,Camera start)
        {
            Press(form,"ClearancesTab");
            var gaps=Find<DataGridView>(form,"ClearancesGrid");
            var rows=gaps.Rows.Cast<DataGridViewRow>().Where(r=>((Finding)r.Tag).Gap>0).ToArray();
            Require(rows.Length>=2,"Expected at least two measurable 17734 gaps.");
            var first=(Finding)rows[0].Tag;
            var line=InspectGap(form,gaps,rows[0],sets,before,view);
            var second=rows.Select(r=>(Finding)r.Tag).First(p=>Math.Abs(p.Gap.Value-first.Gap.Value)>.0001);
            SwitchView(form,false);
            var list=Find<DataGridView>(form,"IssueList");
            Require(form.TestDistanceLine==line && !line.IsDisposed,"View switch replaced the distance line.");
            var next=InspectGap(form,list,list.Rows.Cast<DataGridViewRow>().Single(r=>
                CheckerWindow.SameFinding(r.Tag,second)),sets,before,view);
            Require(line.IsDisposed && next!=line,"Changing gap rows left the first line open.");

            // Zoom the actual CAD view independently of the checker. Always
            // restore it, even if the screen-coordinate assertion fails.
            try
            {
                var p=(next.First+next.Second)*.5;
                const double d=.009;
                view.RangeZoomCamera(p.X-d,p.Y-d,p.Z-d,p.X+d,p.Y+d,p.Z+d);
                view.Update();
                CheckGapProjection(next,view);
            }
            finally { Press(form,"RestoreView"); }
            Require(next.IsDisposed && form.TestDistanceLine==null && sets.Count==before && start.Matches(new Camera(view)),
                "Reset view left the gap line, highlights or zoom behind.");

            // Leave a preview active when CheckAssemblyWindow closes the
            // checker. This also exercises shutdown without an explicit reset.
            SwitchView(form,true);
            return InspectGap(form,gaps,gaps.Rows.Cast<DataGridViewRow>().Single(r=>
                CheckerWindow.SameFinding(r.Tag,first)),sets,before,view);
        }

        // The invalid clamp has two readable recesses. Neither recess is
        // proof of an internal feed, and neither can supply a preview face.
        // Keep the known part numbers and face IDs in this fixture test.
        public static void Network17734()
        {
            const string plate="mounting plate 17734.par:1";
            const string invalid="16-6206-00.par:1";
            const string valid="14-6209-01-L.par:2";
            using (var scope=new ComScope())
            {
                var app=(F.Application)scope.Own(Marshal.GetActiveObject("SolidEdge.Application"));
                var doc=(object)scope.Own((object)app.ActiveDocument) as A.AssemblyDocument;
                Require(doc!=null && String.Equals(doc.Name,"Assembly 17734.asm",StringComparison.OrdinalIgnoreCase),
                    "Activate Assembly 17734.asm before running this test.");
                var states=ComponentStates(doc);
                var sets=(F.HighlightSets)scope.Own(doc.HighlightSets);
                var window=(F.Window)scope.Own((object)app.ActiveWindow);
                var view=(F.View)scope.Own(window.View);
                int before=sets.Count;
                var start=new Camera(view);
                var elapsed=Stopwatch.StartNew();
                GapOverlay finalLine=null;
                var scan=CheckAssemblyWindow("17734",missing=>{
                    throw new InvalidOperationException("Unexpected uncolored drill prompt on 17734.");
                },(form,result)=>{
                    var rows=result.Integrity;
                    Require(result.Assembly && result.HardwareChecked && result.Locations.ContainsKey(plate) &&
                        result.VisibleChoices.Any(p=>p.Name==invalid && p.Visible && p.UnsupportedSolid) &&
                        rows.Any(r=>r.Check=="Component" && r.Status=="Review" && r.Detail.Contains("16-6206-00.par") &&
                            r.Detail.Contains("Invalid solid")),
                        "Keep the invalid solid warning for the visible clamp.");
                    var ports=rows.Where(r=>r.AlignedPort && r.Detail.Contains(invalid)).ToArray();
                    Require(ports.Length==2 && ports.All(r=>r.Check=="Connection" && r.Status=="Review" &&
                        Advice.TabFor(r)==0 && r.First!=null && r.First.Selection==plate && r.Against==null && r.Mate==null),
                        "Expected two alignment reviews with only the mounting plate available for preview.");
                    SwitchView(form,false);
                    Press(form,"CollapseAll");
                    var list=Find<DataGridView>(form,"IssueList");
                    Click(list,list.Rows.Cast<DataGridViewRow>().Single(r=>r.Tag is Advice &&
                        ((Advice)r.Tag).Key=="alignedPort.review"));
                    Require(ports.All(p=>list.Rows.Cast<DataGridViewRow>().Any(r=>r.Tag==p)),
                        "Both aligned port locations should be available in Basic View.");
                    Capture(form,"17734-aligned");
                    SwitchView(form,true);
                    Press(form,"IntegrityTab");
                    var grid=Find<DataGridView>(form,"IntegrityGrid");
                    var filter=Find<ComboBox>(form,"CheckType");
                    filter.SelectedIndex=filter.FindStringExact("Connections");
                    Require(filter.SelectedIndex>0 && ports.All(p=>Findings<IntegrityFinding>(grid).Contains(p)),
                        "The Connections filter lost an aligned port.");
                    Capture(form,"17734-connections");
                    foreach (var feed in new[] { new { Color="Red", Id=5300, X=2.631 },
                                                new { Color="Green", Id=5357, X=4.569 } })
                    {
                        var port=ports.SingleOrDefault(p=>p.Circuit==feed.Color && p.First.Id==feed.Id);
                        Require(port!=null && !rows.Any(r=>r.First==port.First &&
                            (r.Check=="Open end" || r.Status=="Matched")),
                            "Unexpected open end or confirmed flow/seal at plate face "+feed.Id);
                        var route=rows.Single(r=>r.Check=="Trace" && r.Members.Contains(port.First));
                        Require(route.Circuit==feed.Color && !route.DeadEnd && route.Detail.Contains("2 external ports") &&
                            !route.Members.Any(f=>f.Selection==invalid),
                            "An alignment became a flow terminal or bridged the two clamp circuits. "+route.Detail);
                        Require(rows.Any(r=>r.Check=="Connection" && r.Circuit==feed.Color && r.Status=="Review" &&
                            r.ClampSealReview && !r.AlignedPort && r.Against!=null && r.Against.Selection==valid),
                            "Lost the existing "+feed.Color+" feed and seal review on the valid clamp.");

                        // Focus on the actual mating plane, even if the CAD
                        // cylinder origin lies beyond the end of the drill.
                        var point=result.Locations[plate].Placement.World(port.Focus);
                        Require((point-new V(feed.X,-4.925,-1.856)).Length<.0001,
                            "Incorrect zoom location at plate face "+feed.Id);
                        Click(grid,grid.Rows.Cast<DataGridViewRow>().Single(r=>r.Tag==port));
                        Require(((CheckerWindow)form).TestDistanceLine==null,"A port review drew a gap line.");
                        Require(sets.Count==before+1 && !start.Matches(new Camera(view)),
                            "Cannot preview the "+feed.Color+" feed. "+Status(form));
                        CheckSet(sets,before+1,1,Color.Cyan);
                        Press(form,"RestoreView");
                        Require(sets.Count==before && start.Matches(new Camera(view)),
                            "Reset view failed after the "+feed.Color+" port preview.");
                    }
                    finalLine=Check17734Gaps((CheckerWindow)form,sets,before,view,start);
                });
                Require(finalLine!=null && finalLine.IsDisposed,"Closing the checker left a gap line open.");
                Require(states.SequenceEqual(ComponentStates(doc)) && sets.Count==before && start.Matches(new Camera(view)),
                    "17734 test changed activation, visibility, highlights or camera.");
                Console.WriteLine("PASS 17734 in {0:0.0}s. {1} solids, two aligned port reviews, retained invalid solid warning, separate traces, clamp seal reviews, gap lines, CAD zoom, reset and close.",
                    elapsed.Elapsed.TotalSeconds,scan.Locations.Count);
            }
        }
    }
}
