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
    // Opt-in test against the original 17729 example with six unresolved face seals.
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

        static bool Has(string value, string text)
        {
            return (value ?? "").IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0;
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

        static void WaitForScan(Form form, DataGridView overview, Label status)
        {
            var reading = Find<ReadingTimeline>(form, "ReadingTimeline");
            var load = Find<Button>(form, "LoadParts");
            var clock = Stopwatch.StartNew();
            bool sawProgress = false;
            do
            {
                Application.DoEvents();
                sawProgress |= reading.Visible;
                if (load.Enabled && !reading.Visible && (sawProgress || overview.RowCount > 0))
                    break;
                if (clock.Elapsed.TotalSeconds > 240)
                    throw new TimeoutException("Timed out reading 17729. " + status.Text);
                System.Threading.Thread.Sleep(25);
            } while (true);
            Require(sawProgress && overview.Visible && overview.RowCount > 0, "No completed overview. " + status.Text);
            Require(Has(Find<ComboBox>(form, "Part").Text, "mounting plate 17729"), "Unexpected part selection.");
            Console.WriteLine(status.Text);
        }

        static void Click(DataGridView grid, DataGridViewRow row)
        {
            grid.CurrentCell = row.Cells[0];
            row.Selected = true;
            var args = new DataGridViewCellMouseEventArgs(0, row.Index, 4, 4,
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
            for(int i=0;i<5;i++)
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
            // Do not show the window. Shown would start the Solid Edge worker.
            using (var form = new CheckerWindow(false))
            {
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
                var expected = original.Where(x => x.Gap.HasValue && x.Gap.Value < cutoff / 1000.0).ToArray();
                slider.Value = cutoff;
                var clock = Stopwatch.StartNew();
                while (true)
                {
                    Application.DoEvents();
                    var rows = Findings<Finding>(grid);
                    if (restore.Enabled && rows.Length == expected.Length &&
                        rows.All(r => r.Gap < cutoff / 1000.0 && r.Target == cutoff / 1000.0)) break;
                    if (clock.Elapsed.TotalSeconds > 30)
                        throw new TimeoutException("Bulk preview stalled. " + Find<Label>(form,"Status").Text);
                    System.Threading.Thread.Sleep(20);
                }
                Require(sets.Count == before + 1 && start.Matches(new Camera(view)), "Bulk preview moved camera or leaked sets.");
                CheckSet(sets, before + 1, ClearanceResults.Members(expected).Length, Color.Magenta);
            }
            Press(form, "RestoreView");
            Require(sets.Count == before && grid.RowCount == original.Length && start.Matches(new Camera(view)),
                "Slider did not restore the configured limits or camera.");
        }

        public static void Run(bool live)
        {
            if (!live) { Offline(); return; }
            using (new OleMessageFilter())
            using (var scope = new ComScope())
            {
                var app = (F.Application)scope.Own(Marshal.GetActiveObject("SolidEdge.Application"));
                var doc = (object)scope.Own((object)app.ActiveDocument) as A.AssemblyDocument;
                Require(doc != null && doc.Name == "Assembly 17729.asm", "Activate Assembly 17729.asm first.");
                var sets = (F.HighlightSets)scope.Own(doc.HighlightSets);
                var window = (F.Window)scope.Own((object)app.ActiveWindow);
                var view = (F.View)scope.Own(window.View);
                int before = sets.Count;
                var start = new Camera(view);
                using (var form = new CheckerWindow(true))
                {
                    form.Show();
                    try
                    {
                        var overview = Find<DataGridView>(form, "OverviewGrid");
                        var status = Find<Label>(form, "Status");
                        WaitForScan(form, overview, status);
                        Require(sets.Count == before, "Scan changed highlight count from " + before + " to " + sets.Count);
                        Require(start.Matches(new Camera(view)), "View changed while scan was running.");
                        int total = overview.RowCount;
                        Require(total==4,"Unexpected number of traced paths.");
                        Capture(form, "overview");
                        CheckHelp(form);
                        Press(form, "QuickGuide");
                        Capture(form, "guide");
                        Press(form, "QuickGuide");
                        foreach (int index in new[] {0,1,3})
                        {
                            Press(form,"Metric"+index);
                            var rows=Findings<IntegrityFinding>(Find<DataGridView>(form,"IntegrityGrid"));
                            Require(rows.Length==(index==0?7:index==1?2:13) && rows.All(x=>
                                index==0?x.Status=="Error":index==1?x.Status=="Review":
                                x.Status=="Matched" && CombinedScan.IsPlug(x)), "Incorrect dashboard filter "+index);
                            Find<ComboBox>(form,"CheckType").SelectedIndex=0;
                            Press(form,"OverviewTab");
                        }
                        Press(form, "IntegrityTab");
                        var grid = Find<DataGridView>(form, "IntegrityGrid");
                        var issues = Find<CheckBox>(form, "IssuesOnly");
                        var restore = Find<Button>(form, "RestoreView");
                        var circuit = Find<ComboBox>(form, "Circuit");
                        Require(grid.Visible, "Integrity tab failed to display results.");
                        issues.Checked = false;
                        var all = Findings<IntegrityFinding>(grid);
                        var seals = all.Where(f => f.Status == "Error" && Has(f.Check, "O-ring")).ToArray();
                        Require(seals.Length == 6 && seals.Count(f => Has(f.Detail, "spacer")) == 4 &&
                            seals.Count(f => Has(f.Detail, "locator")) == 2, "Expected four spacer and two locator seal errors.");
                        Require(all.Count(f => f.Status == "Matched" && Has(f.Check, "plug")) == 13,
                            "Expected thirteen matched plugs.");
                        Require(all.Count(f => f.Check == "Trace") == 4, "Expected four traced circuits.");
                        issues.Checked = true;
                        var filtered = Findings<IntegrityFinding>(grid);
                        Require(filtered.Length == all.Count(f => f.Status == "Error" || f.Status == "Review") &&
                            filtered.All(f => f.Status == "Error" || f.Status == "Review"), "Issues filter lost or added rows.");
                        Require(sets.Count == before, "Filtering changed highlight count from " + before + " to " + sets.Count);
                        Require(start.Matches(new Camera(view)), "Filtering changed the view.");

                        var row = grid.Rows.Cast<DataGridViewRow>().First(r => r.Visible &&
                            seals.Contains((IntegrityFinding)r.Tag) && Has(((IntegrityFinding)r.Tag).Detail, "spacer"));
                        Click(grid, row);
                        Require(restore.Enabled && sets.Count == before + 2 && !start.Matches(new Camera(view)),
                            "Spacer error did not zoom and highlight. " + status.Text);
                        CheckSet(sets, before + 1, ((IntegrityFinding)row.Tag).Members.Length, Color.Cyan);
                        CheckSet(sets, before + 2, 1, Color.Magenta);
                        Capture(form, "integrity");
                        Press(form, "RestoreView");
                        Require(sets.Count == before && start.Matches(new Camera(view)), "Error preview was not restored.");

                        issues.Checked = false;
                        int greenIndex = circuit.FindStringExact("Green");
                        Require(greenIndex > 0, "Missing green circuit.");
                        circuit.SelectedIndex = greenIndex;
                        var greenRows = Findings<IntegrityFinding>(grid);
                        Require(greenRows.Length == all.Count(f => f.Circuit == "Green") &&
                            greenRows.All(f => f.Circuit == "Green"), "Green circuit filter failed.");
                        Press(form, "Trace");
                        var green = all.Single(f => f.Circuit == "Green" && f.Check == "Trace");
                        Require(restore.Enabled && sets.Count == before + 1, "Circuit trace failed. " + status.Text);
                        CheckSet(sets, before + 1, green.Members.Length, Color.Yellow);
                        Press(form, "RestoreView");
                        Require(sets.Count == before && start.Matches(new Camera(view)), "Trace restore failed.");

                        circuit.SelectedIndex = 0;
                        Press(form, "ClearancesTab");
                        var gaps = Find<DataGridView>(form, "ClearancesGrid");
                        Require(gaps.Visible && gaps.RowCount > 0, "Missing clearance results.");
                        var review = gaps.Rows.Cast<DataGridViewRow>().First(r => r.Visible && ((Finding)r.Tag).Gap > 0);
                        var pair = (Finding)review.Tag;
                        Click(gaps, review);
                        Require(restore.Enabled && sets.Count == before + 2 && !start.Matches(new Camera(view)),
                            "Clearance preview failed. " + status.Text);
                        CheckSet(sets, before + 1, pair.FirstFaces.Length, Color.Cyan);
                        CheckSet(sets, before + 2, pair.SecondFaces.Length, Color.Magenta);
                        Capture(form, "clearances");
                        Press(form, "RestoreView");
                        Require(sets.Count == before && start.Matches(new Camera(view)), "Clearance restore failed.");
                        CheckBulk(form, gaps, sets, before, start, view);
                        var limit=Find<TextBox>(form,"Passages");
                        limit.Text=".125";
                        Require(gaps.RowCount==27, "Updated circuit limit was not applied.");
                        limit.Text=".501";
                        Require(gaps.RowCount==0 && !Find<Button>(form,"HighlightAll").Enabled,
                            "Stale measurement still visible above the scan range.");
                        Press(form,"Reset");
                        Require(gaps.RowCount==29 && Find<TrackBar>(form,"Cutoff").Value==250,
                            "Did not recover default limits from the cached scan.");
                        circuit.SelectedIndex=greenIndex;
                        Require(gaps.RowCount==12 && Findings<Finding>(gaps).All(x => x.Circuit=="Green" || x.Other=="Green"),
                            "Filter did not include both sides of mixed pairs.");
                        circuit.SelectedIndex=0;
                        Press(form, "OverviewTab");
                        Require(overview.Visible && overview.RowCount == total, "Overview lost results after preview.");

                        // Closing with a preview active should release only the
                        // checker's own highlights and restore the first camera.
                        Press(form, "IntegrityTab");
                        circuit.SelectedIndex = greenIndex;
                        Press(form, "Trace");
                        Require(sets.Count == before + 1, "Could not reopen trace.");
                    }
                    finally { form.Close(); }
                }
                Application.DoEvents();
                Require(sets.Count == before && start.Matches(new Camera(view)), "Closing left CAD preview state behind.");
                Console.WriteLine("PASS 17729 overview, guide, seals, plugs, circuit filters, zoom, slider and cleanup.");
            }
        }
    }
}
