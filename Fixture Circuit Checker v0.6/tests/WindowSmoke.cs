using System;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Hammill.Automation;
using A = SolidEdge.Assembly.Interop;
using F = SolidEdge.Framework.Interop;

namespace FixtureChecker
{
    // Opt-in test against the four-part 21922 assembly.
    // Use the actual form, STA worker, grid events and CAD preview. Never open a
    // different file, change component state or clear another tool's highlight sets.
    internal static class WindowSmoke
    {
        static void Require(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }

        static T Find<T>(Control form, string name) where T : Control
        {
            return (T)form.Controls.Find(name, true).Single();
        }

        static T[] Findings<T>(DataGridView grid) where T : class
        {
            return grid.Rows.Cast<DataGridViewRow>().Where(r => r.Visible && !r.IsNewRow)
                .Select(r => (T)r.Tag).ToArray();
        }

        static void Press(Control form, string name)
        {
            var button = Find<Button>(form, name);
            Require(button.Visible && button.Enabled, name + " is unavailable.");
            button.PerformClick();
            Application.DoEvents();
        }

        static void Capture(Form form, string name)
        {
            Application.DoEvents();
            using (var image = new Bitmap(form.Width, form.Height))
            {
                form.DrawToBitmap(image, new Rectangle(Point.Empty, form.Size));
                image.Save(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, name + ".png"));
            }
        }

        static readonly string[] Expected = {
            "base plate 21922.par:1", "manifold, front 21922.par:1",
            "manifold, LH 21922.par:1", "manifold, RH 21922.par:1"
        };

        static string Status(Form form)
        {
            return Find<Label>(form,"Status").Text + " / " + Find<Label>(form,"Detail").Text;
        }

        static void WaitForWork(Form form)
        {
            var reading = Find<ReadingTimeline>(form, "ReadingTimeline");
            var load = Find<Button>(form, "LoadParts");
            var clock = Stopwatch.StartNew();
            bool sawProgress = reading.Visible;
            do
            {
                Application.DoEvents();
                sawProgress |= reading.Visible;
                if (load.Enabled && !reading.Visible && sawProgress) break;
                if (clock.Elapsed.TotalSeconds > 480)
                    throw new TimeoutException("Timed out reading 21922. " + Status(form));
                System.Threading.Thread.Sleep(25);
            } while (true);
            Console.WriteLine(Status(form));
        }

        // This is a real modal checklist. A UI timer enters its message loop
        // and always dismisses the dialog, including on assertion failures.
        static void WithChecklist(Form form, Action<Form> exercise)
        {
            Exception failure = null;
            bool visited = false;
            using (var timer = new Timer { Interval = 150 })
            {
                timer.Tick += delegate {
                    var dialog = Application.OpenForms.Cast<Form>().FirstOrDefault(f => f.Name=="PartChecklist");
                    if (dialog == null) return;
                    timer.Stop();
                    visited = true;
                    try { exercise(dialog); }
                    catch (Exception ex) { failure = ex; }
                    finally { if (dialog.Visible) dialog.Close(); }
                };
                timer.Start();
                Press(form,"ChooseParts");
            }
            if (failure != null) throw new InvalidOperationException("Checklist test failed.", failure);
            Require(visited, "Checklist did not open.");
        }

        static void CheckSelectAll(Form dialog, string query, bool capture)
        {
            var grid = Find<DataGridView>(dialog,"PartChoices");
            var search = Find<TextBox>(dialog,"SearchParts");
            var all = Findings<PartChoice>(grid);
            int available = all.Count(x => x.Available);
            Press(dialog, "ClearParts");
            Require(!Find<Button>(dialog,"ConfirmParts").Enabled, "Empty selection allowed.");
            search.Text = query;
            int visible = Findings<PartChoice>(grid).Count(x => x.Available);
            Require(visible > 0 && visible < available, "Search must hide at least one available occurrence.");
            Press(dialog,"SelectAllParts");
            Require(Find<Button>(dialog,"ConfirmParts").Enabled, "Select all did not enable OK.");
            // Clear the search to expose every previously hidden checkmark.
            // Compare the checkmark on each row against its availability.
            search.Clear();
            Require(grid.RowCount == all.Length && grid.Rows.Cast<DataGridViewRow>().All(row =>
                Convert.ToBoolean(row.Cells[0].Value) == ((PartChoice)row.Tag).Available),
                "Select all missed an available part or selected an unavailable one.");
            if (capture) Capture(dialog,"parts-all");
            Console.WriteLine("PASS Select all: {0} available, {1} hidden by search, {2} unavailable.",
                available, available-visible, all.Length-available);
            Press(dialog, "SelectCircuits");
            Require(grid.Rows.Cast<DataGridViewRow>().All(row => {
                var p = (PartChoice)row.Tag;
                return Convert.ToBoolean(row.Cells[0].Value) == (p.Available && p.Colors.Length > 0);
            }), "Select circuit parts did not restore exactly the detected subset.");
            Press(dialog, "ClearParts");
            Require(!Find<Button>(dialog,"ConfirmParts").Enabled &&
                !grid.Rows.Cast<DataGridViewRow>().Any(r => Convert.ToBoolean(r.Cells[0].Value)),
                "Clear left a pending selection.");
        }

        static void Choose(Form form, bool confirm)
        {
            var picker = Find<PartPicker>(form, "Part");
            var prior = picker.SelectedNames;
            WithChecklist(form, dialog => {
                CheckSelectAll(dialog, Expected[0], !confirm);
                if (!confirm) { Press(dialog,"CancelParts"); return; }
                var grid = Find<DataGridView>(dialog,"PartChoices");
                var search = Find<TextBox>(dialog,"SearchParts");
                // Search each occurrence separately. All previous checks
                // must survive filtering, including out-of-view entries.
                foreach (var name in Expected)
                {
                    search.Text = name;
                    var row = grid.Rows.Cast<DataGridViewRow>().Single(r =>
                        String.Equals(((PartChoice)r.Tag).Name, name, StringComparison.OrdinalIgnoreCase));
                    Require(((PartChoice)row.Tag).Available, name + " is unavailable.");
                    Click(grid, row, 1);
                    Require(Convert.ToBoolean(row.Cells[0].Value), name + " was not checked.");
                }
                search.Text = "21922";
                Require(grid.Rows.Cast<DataGridViewRow>().Count(r => Convert.ToBoolean(r.Cells[0].Value)) == 4,
                    "Checklist forgot selections after filtering.");
                Capture(dialog,"parts");
                Press(dialog,"ConfirmParts");
            });
            if (confirm)
                Require(picker.SelectedNames.Length == 4 &&
                    !Expected.Except(picker.SelectedNames, StringComparer.OrdinalIgnoreCase).Any(),
                    "Incorrect four-part selection.");
            else Require(prior.SequenceEqual(picker.SelectedNames), "Cancelling changed the selection.");
        }

        static int FaceCount(System.Collections.Generic.IEnumerable<Surface> members)
        {
            return members.Select(x => Tuple.Create(x.Selection,x.Id)).Distinct().Count();
        }

        static void Click(DataGridView grid, DataGridViewRow row, int column = 0)
        {
            grid.CurrentCell = row.Cells[column];
            row.Selected = true;
            var args = new DataGridViewCellMouseEventArgs(column, row.Index, 4, 4,
                new MouseEventArgs(MouseButtons.Left, 1, 4, 4, 0));
            typeof(DataGridView).GetMethod("OnCellMouseClick", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(grid, new object[] { args });
            Application.DoEvents();
        }

        static void CheckSet(F.HighlightSets sets, int index, int size, Color expected)
        {
            using (var scope = new ComScope())
            {
                var set = (F.HighlightSet)scope.Own(sets.Item(index));
                Require(set.Count == size && set.Color == ColorTranslator.ToWin32(expected),
                    "Wrong highlighted face count or color for " + expected.Name + ".");
            }
        }

        static void CheckHelp(Form form)
        {
            Press(form,"HowTo");
            var help=form.OwnedForms.Single(f=>f.Name=="MacroHelp");
            Require(help.Visible && form.Enabled, "Help should leave the checker available.");
            Press(form,"HowTo");
            Require(form.OwnedForms.Single(f=>f.Name=="MacroHelp")==help,"Duplicate help window.");
            for(int i=0;i<6;i++)
            {
                if (i>0) Press(help,"Next");
                Require(Find<Button>(help,"Topic"+i).ForeColor==Color.White,"Wrong help topic");
                Capture(help,"help-"+i);
            }
            Press(help,"Previous");
            Press(help,"Topic0");
            Press(help,"CloseHelp");
            Require(help.IsDisposed && form.Enabled,"Help did not close normally.");
        }

        static void Offline()
        {
            // Host the real modal picker in a plain form. No checker Shown
            // handler runs, so these tests can never start a CAD scan.
            using (var host = new Form { ShowInTaskbar=false })
            {
                var picker = new PartPicker();
                host.Controls.Add(picker);
                picker.LoadChoices(new System.Collections.Generic.List<PartChoice> {
                    new PartChoice { Name="plate-A.par:1", Available=true, Colors=new[] {"Green"} },
                    new PartChoice { Name="plate-A.par:2", Available=true, Colors=new[] {"Green"} },
                    new PartChoice { Name="block-B.par:1", Available=true },
                    new PartChoice { Name="missing.par:1", Available=false, Colors=new[] {"Red"} }
                });
                host.Show();
                WithChecklist(host, dialog => {
                    CheckSelectAll(dialog,"plate-A.par:1",false);
                    Press(dialog,"SelectAllParts");
                    Press(dialog,"ConfirmParts");
                });
                Require(picker.SelectedNames.SequenceEqual(new[] {"plate-A.par:1","plate-A.par:2","block-B.par:1"}),
                    "OK did not commit every available occurrence.");
                host.Close();
            }
            // Do not show the window. Shown would start the Solid Edge worker.
            using (var form = new CheckerWindow(false))
            {
                var picker = Find<PartPicker>(form, "Part");
                picker.LoadChoices(new System.Collections.Generic.List<PartChoice> {
                    new PartChoice { Name="a", Available=true, Colors=new[] {"Red"} },
                    new PartChoice { Name="b", Available=true, Colors=new[] {"Cyan"} },
                    new PartChoice { Name="c", Available=true },
                    new PartChoice { Name="d", Available=false, Colors=new[] {"Green"} }
                });
                Require(picker.SelectedNames.SequenceEqual(new[] { "a", "b" }), "Incorrect automatic detection.");
                picker.SelectNames("C","d","c");
                Require(picker.SelectedNames.SequenceEqual(new[] { "c" }), "Manual selection included an unavailable part.");
                var slider = Find<TrackBar>(form, "Cutoff");
                Require(slider.Minimum == 0 && slider.Maximum == 500 && slider.Value == 250,
                    "Unexpected cutoff limits or initial position.");
                var limits = Targets.Parse(Find<TextBox>(form, "Passages").Text, Find<TextBox>(form, "Holes").Text);
                Require(limits.Passages == .25 && limits.Holes == .25, "Unexpected clearance defaults.");
                foreach (string name in new[] { "OverviewTab", "ClearancesTab", "IntegrityTab", "QuickGuide", "HowTo", "Reset" })
                    Require(Find<Button>(form, name) != null, "Missing " + name);
                foreach (string key in new[] { "gap", "plug", "seal", "trace" })
                using (var sketch = GraphicsKit.Sketch(key, 205, 96))
                {
                    var colors = new System.Collections.Generic.HashSet<int>();
                    for (int y = 0; y < sketch.Height; y += 2)
                        for (int x = 0; x < sketch.Width; x += 2)
                            colors.Add(sketch.GetPixel(x,y).ToArgb());
                    Require(colors.Count > 3, "Empty guide diagram for " + key);
                }
            }
            Console.WriteLine("PASS window defaults, tab controls and guide diagrams without CAD.");
        }

        static void CheckBulk(Form form, DataGridView grid, F.HighlightSets sets, int before, Camera start, F.View view)
        {
            var slider = Find<TrackBar>(form, "Cutoff");
            var restore = Find<Button>(form, "RestoreView");
            var original = Findings<Finding>(grid);
            Require(slider.Enabled && slider.Value == 250, "Missing .250 slider.");
            Press(form, "HighlightAll");
            foreach (int cutoff in new[] { 250, 125 })
            {
                // Move the actual slider and let the form's timer coalesce
                // changes. Never invoke a private scan or highlight method.
                var expected = original.Where(x => (x.Gap ?? x.LowerBound) < cutoff / 1000.0).ToArray();
                slider.Value = cutoff;
                var clock = Stopwatch.StartNew();
                while (true)
                {
                    Application.DoEvents();
                    var rows = Findings<Finding>(grid);
                    if (restore.Enabled && rows.Length == expected.Length &&
                        rows.All(r => (r.Gap ?? r.LowerBound) < cutoff / 1000.0 && r.Target == cutoff / 1000.0)) break;
                    if (clock.Elapsed.TotalSeconds > 90)
                        throw new TimeoutException("Bulk preview stalled. " + Find<Label>(form,"Status").Text);
                    System.Threading.Thread.Sleep(20);
                }
                Require(sets.Count == before + 1 && start.Matches(new Camera(view)), "Bulk preview moved camera or leaked sets.");
                var faces = expected.Where(x => x.Gap.HasValue).SelectMany(x => x.FirstFaces.Concat(x.SecondFaces));
                CheckSet(sets, before + 1, FaceCount(faces), Color.Magenta);
            }
            Press(form, "RestoreView");
            Require(sets.Count == before && grid.RowCount == original.Length && start.Matches(new Camera(view)),
                "Slider did not restore the configured limits or camera.");
        }

        public static void Run(bool live, bool allParts)
        {
            if (!live) { Offline(); return; }
            using (new OleMessageFilter())
            using (var scope = new ComScope())
            {
                var app = (F.Application)scope.Own(Marshal.GetActiveObject("SolidEdge.Application"));
                var doc = (object)scope.Own((object)app.ActiveDocument) as A.AssemblyDocument;
                Require(doc != null && String.Equals(doc.Name, "Assembly 21922.asm", StringComparison.OrdinalIgnoreCase), "Activate Assembly 21922.asm first.");
                var sets = (F.HighlightSets)scope.Own(doc.HighlightSets);
                var window = (F.Window)scope.Own((object)app.ActiveWindow);
                var view = (F.View)scope.Own(window.View);
                int before = sets.Count;
                var start = new Camera(view);
                using (var form = new CheckerWindow(false))
                {
                    form.Show();
                    try
                    {
                        var overview = Find<DataGridView>(form, "OverviewGrid");
                        WaitForWork(form);
                        Choose(form,false);
                        Choose(form,true);
                        int expectedCount=Expected.Length;
                        if (allParts)
                        {
                            WithChecklist(form, dialog => {
                                expectedCount=Findings<PartChoice>(Find<DataGridView>(dialog,"PartChoices")).Count(x=>x.Available);
                                Press(dialog,"SelectAllParts");
                                Press(dialog,"ConfirmParts");
                            });
                            var chosen=Find<PartPicker>(form,"Part").SelectedNames;
                            Require(chosen.Length==expectedCount && expectedCount>Expected.Length &&
                                !Expected.Except(chosen).Any(),"All-parts selection lost a circuit part or an unpainted part.");
                        }
                        var elapsed=Stopwatch.StartNew();
                        Press(form,"Check");
                        WaitForWork(form);
                        Console.WriteLine("Checked {0} selected parts in {1:0.0} s.", expectedCount,elapsed.Elapsed.TotalSeconds);
                        Require(overview.Visible && overview.RowCount>0,"Missing overview. "+Status(form));
                        Require(sets.Count == before && start.Matches(new Camera(view)), "Scan changed the current preview.");
                        int total = overview.RowCount;
                        var routes = Findings<IntegrityFinding>(overview);
                        var path = routes.Where(x => x.Check=="Trace" && x.Members.Select(m => m.Selection).Distinct().Count()>1)
                            .OrderByDescending(x => x.Members.Select(m => m.Selection).Distinct().Count())
                            .ThenBy(x => x.Members.Length).FirstOrDefault();
                        Require(path!=null, "No trace spans multiple selected parts.");
                        var parts = Find<ComboBox>(form,"PartFilter");
                        Require(parts.Enabled && parts.Items.Count==expectedCount+1,"Missing part filters.");
                        if (allParts)
                        {
                            Require(Status(form).Contains(expectedCount+" parts scanned"),"Missing all-parts coverage.");
                            parts.SelectedIndex=expectedCount;
                            Require(Status(form).Contains("No colored bores"),"An uncolored part needs a coverage explanation.");
                            parts.SelectedIndex=0;
                        }
                        Capture(form,"overview");
                        CheckHelp(form);
                        Press(form,"QuickGuide");
                        Capture(form,"guide");
                        Press(form,"QuickGuide");

                        Press(form,"IntegrityTab");
                        var grid = Find<DataGridView>(form,"IntegrityGrid");
                        var issues = Find<CheckBox>(form,"IssuesOnly");
                        var restore = Find<Button>(form,"RestoreView");
                        var circuit = Find<ComboBox>(form,"Circuit");
                        var type = Find<ComboBox>(form,"CheckType");
                        Require(grid.Visible, "Integrity tab failed to display results.");
                        issues.Checked = false;
                        var all = Findings<IntegrityFinding>(grid);
                        if (allParts) Require(all.Count(CombinedScan.Issue)==20 && !all.Any(x=>x.Status=="Error"),
                            "Unpainted occurrences created false issues or hid actual reviews.");
                        int connections = all.Count(x => x.Check=="Connection");
                        int blocks = all.Count(x => x.Check=="Block-off");
                        Require(connections == 45 && blocks == 4 && total == 11, "Unexpected 21922 paths, connections or stops.");
                        Require(routes.Count(t => t.Members.Select(m => m.Selection).Distinct().Count()==4)==3 &&
                            routes.Count(t => t.Circuit=="Green")==8, "21922 branches were merged or split.");
                        Require(all.Count(x=>x.Check=="O-ring" && x.Status=="Matched" && x.Against!=null)==49 &&
                            all.Count(x=>x.Check=="O-ring" && x.Status=="Matched")==65 &&
                            all.Count(x=>CombinedScan.IsPlug(x) && x.Status=="Matched")==94 &&
                            all.Count(x=>x.Check=="Fitting" && x.Status=="Matched")==19,
                            "Check interface rings, external seals, plugs and fittings in 21922.");
                        foreach (var g in all.GroupBy(x => x.Status+" "+x.Check))
                            Console.WriteLine("{0}  {1}",g.Key,g.Count());
                        Require(all.Count(x => x.Check=="Trace")==total, "Trace count differs from overview.");
                        Console.WriteLine("21922: {0} paths, {1} connections, {2} block-offs.", total,connections,blocks);
                        issues.Checked = true;
                        var filtered = Findings<IntegrityFinding>(grid);
                        Require(filtered.Length == all.Count(CombinedScan.Issue) && filtered.All(CombinedScan.Issue),
                            "Issues filter lost or added rows.");
                        issues.Checked = false;
                        Press(form,"OverviewTab");
                        foreach (int index in new[] {0,1,3})
                        {
                            Press(form,"Metric"+index);
                            var rows = Findings<IntegrityFinding>(grid);
                            Func<IntegrityFinding,bool> match=x => index==0 ? x.Status=="Error" : index==1 ?
                                x.Status=="Review" : x.Status=="Matched" && CombinedScan.IsPlug(x);
                            Require(rows.Length==all.Count(match) && rows.All(match),"Incorrect dashboard filter "+index);
                            type.SelectedIndex=0;
                            Press(form,"OverviewTab");
                        }
                        Press(form,"IntegrityTab");
                        type.SelectedIndex=type.FindStringExact("Color conflicts");
                        var colors=Findings<IntegrityFinding>(grid);
                        Require(colors.Length==4 && colors.All(x=>x.Check=="Color" && x.Against!=null),
                            "Expected three copied baseplate colors and a split RH manifold wall.");
                        Click(grid,grid.Rows[0]);
                        Require(sets.Count==before+2,"Color issue must highlight both sides.");
                        Press(form,"RestoreView");
                        type.SelectedIndex=type.FindStringExact("Fittings");
                        Require(grid.Rows.Count==19,"Fittings filter");
                        type.SelectedIndex=type.FindStringExact("Connections");
                        var joints = Findings<IntegrityFinding>(grid);
                        Require(type.SelectedIndex > 0 && joints.Count(x=>x.Check=="Connection")==connections &&
                            joints.Count(x=>x.Check=="Block-off")==blocks, "Connection filter dropped joints.");
                        var joint = joints.First(x => x.Check=="Connection" && x.Against!=null &&
                            x.First.Selection!=x.Against.Selection);
                        foreach (var selected in new[] { joint.First.Selection, joint.Against.Selection })
                        {
                            parts.SelectedIndex=parts.FindStringExact(selected);
                            Require(parts.SelectedIndex>0 && Findings<IntegrityFinding>(grid).Contains(joint),
                                "Part filter lost a connection on " + selected);
                        }
                        parts.SelectedIndex=0;
                        Require(sets.Count==before && start.Matches(new Camera(view)), "Filtering changed the view.");
                        Click(grid, grid.Rows.Cast<DataGridViewRow>().First(r=>r.Tag==joint));
                        Require(restore.Enabled && sets.Count==before+2 && !start.Matches(new Camera(view)),
                            "Connection preview failed. "+Status(form));
                        CheckSet(sets,before+1,1,Color.Cyan);
                        CheckSet(sets,before+2,1,Color.Magenta);
                        Capture(form,"integrity");
                        Press(form,"RestoreView");
                        Require(sets.Count==before && start.Matches(new Camera(view)), "Connection restore failed.");

                        // Select a particular trace, even if more than one
                        // disconnected group shares the same paint color.
                        type.SelectedIndex=type.FindStringExact("Trace");
                        var pathRow=grid.Rows.Cast<DataGridViewRow>().First(r=>r.Tag==path);
                        grid.CurrentCell=pathRow.Cells[0];
                        pathRow.Selected=true;
                        Press(form,"Trace");
                        Require(restore.Enabled && sets.Count==before+1,"Multi-part trace failed. "+Status(form));
                        CheckSet(sets,before+1,FaceCount(path.Members),Color.Yellow);
                        Console.WriteLine("Trace {0} spans {1} parts, {2} faces.", path.Circuit,
                            path.Members.Select(x=>x.Selection).Distinct().Count(), FaceCount(path.Members));
                        Capture(form,"trace");
                        Press(form,"RestoreView");
                        Require(sets.Count==before && start.Matches(new Camera(view)), "Trace restore failed.");

                        type.SelectedIndex=0;
                        Press(form,"ClearancesTab");
                        var gaps = Find<DataGridView>(form,"ClearancesGrid");
                        var defaultRows = Findings<Finding>(gaps);
                        Require(gaps.Visible && defaultRows.Length>0 && defaultRows.All(x => x.First.Selection==x.Second.Selection),
                            "No results or a clearance measured across different parts.");
                        Console.WriteLine("21922 default clearance pairs: " + defaultRows.Length);
                        if (allParts) Require(defaultRows.Length==147,"Extra gauge parts changed clearance results.");
                        Require(defaultRows.All(x=>x.Gap.HasValue) &&
                            !defaultRows.Any(x=>x.Gap>0 && Math.Abs(x.Gap.Value-.012)<.00001) &&
                            !ClearanceResults.Members(defaultRows).Any(f=>f.Diameter(.838) || f.Diameter(.4475)),
                            "A spotface or entrance land still participates in the 21922 clearance scan.");
                        Require(defaultRows.Count(x=>x.Status=="Contact")==5,
                            "Preserve all five pre-existing contacts on the actual drilled faces.");
                        foreach (var gap in defaultRows.Take(12))
                            Console.WriteLine("{0:0.00000} in {1} {2} / {3}",gap.Gap,gap.First.Selection,gap.First.Caption,gap.Second.Caption);
                        var review = gaps.Rows.Cast<DataGridViewRow>().First(r=>r.Visible && ((Finding)r.Tag).Gap>0);
                        var pair = (Finding)review.Tag;
                        Click(gaps, review);
                        Require(restore.Enabled && sets.Count==before+2 && !start.Matches(new Camera(view)),
                            "Clearance preview failed. "+Status(form));
                        CheckSet(sets,before+1,FaceCount(pair.FirstFaces),Color.Cyan);
                        CheckSet(sets,before+2,FaceCount(pair.SecondFaces),Color.Magenta);
                        Capture(form,"clearances");
                        Press(form,"RestoreView");
                        Require(sets.Count==before && start.Matches(new Camera(view)), "Clearance restore failed.");
                        CheckBulk(form,gaps,sets,before,start,view);
                        var limit=Find<TextBox>(form,"Passages");
                        limit.Text=".125";
                        Require(gaps.RowCount==defaultRows.Count(x=>x.Other=="Other" || (x.Gap ?? x.LowerBound)<.125),
                            "Updated circuit limit was not applied.");
                        limit.Text=".501";
                        Require(gaps.RowCount==0 && !Find<Button>(form,"HighlightAll").Enabled,
                            "Stale measurement still visible above the scan range.");
                        Press(form,"Reset");
                        Require(gaps.RowCount==defaultRows.Length && Find<TrackBar>(form,"Cutoff").Value==250,
                            "Did not recover default limits from the cached scan.");
                        foreach (var selected in defaultRows.Select(x=>x.First.Selection).Distinct())
                        {
                            parts.SelectedIndex=parts.FindStringExact(selected);
                            Require(parts.SelectedIndex>0 && gaps.RowCount==defaultRows.Count(x=>x.First.Selection==selected) &&
                                Findings<Finding>(gaps).All(x=>x.First.Selection==selected), "Wrong part filter.");
                        }
                        parts.SelectedIndex=0;
                        circuit.SelectedIndex=circuit.FindStringExact(pair.Circuit);
                        Require(circuit.SelectedIndex>0 && gaps.RowCount==defaultRows.Count(x=>x.Circuit==pair.Circuit ||
                            x.Other==pair.Circuit), "Circuit filter lost a clearance pair.");
                        circuit.SelectedIndex=0;
                        Press(form,"OverviewTab");
                        Require(overview.Visible && overview.RowCount==total,"Overview lost results after preview.");

                        // A normal close while inspecting a route must release
                        // only the checker's own sets and return to the first view.
                        Click(overview,overview.Rows.Cast<DataGridViewRow>().First(r=>r.Tag==path));
                        Require(sets.Count==before+1,"Could not reopen trace.");
                    }
                    finally { form.Close(); }
                }
                Application.DoEvents();
                Require(sets.Count==before && start.Matches(new Camera(view)), "Closing left CAD preview state behind.");
                Console.WriteLine("PASS 21922 checklist, overview, help, connections, multi-part trace, filters, clearances and view cleanup.");
            }
        }
    }
}
