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

namespace FixtureInspector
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

        static Finding[] Findings(DataGridView grid)
        {
            return grid.Rows.Cast<DataGridViewRow>().Where(r => r.Visible && !r.IsNewRow)
                .Select(r => (Finding)r.Tag).ToArray();
        }

        static void WaitForScan(Form form, DataGridView grid, Label status)
        {
            var reading = Find<ReadingTimeline>(form, "ReadingTimeline");
            var load = Find<Button>(form, "LoadParts");
            var clock = Stopwatch.StartNew();
            bool sawProgress = false;
            do
            {
                Application.DoEvents();
                sawProgress |= reading.Visible;
                if (load.Enabled && !reading.Visible && (sawProgress || grid.RowCount > 0))
                    break;
                if (clock.Elapsed.TotalSeconds > 180)
                    throw new TimeoutException("Timed out reading 17729. " + status.Text);
                System.Threading.Thread.Sleep(25);
            } while (true);
            Require(sawProgress && grid.Visible && grid.RowCount > 0,
                "No completed scan. " + status.Text + " " + Find<TextBox>(form, "Detail").Text);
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

        public static void Run()
        {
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
                using (var form = new InspectorWindow(true))
                {
                    form.Show();
                    var grid = Find<DataGridView>(form, "Results");
                    var status = Find<Label>(form, "Status");
                    var detail = Find<TextBox>(form, "Detail");
                    var issues = Find<CheckBox>(form, "IssuesOnly");
                    var restore = Find<Button>(form, "RestoreView");
                    var circuit = Find<ComboBox>(form, "Circuit");
                    var trace = Find<Button>(form, "Trace");
                    try
                    {
                        WaitForScan(form, grid, status);
                        issues.Checked = false;
                        var all = Findings(grid);
                        var seals = all.Where(f => f.Status == "Error" && Has(f.Check, "O-ring")).ToArray();
                        Require(seals.Length == 6 && seals.Count(f => Has(f.Detail, "spacer")) == 4 &&
                            seals.Count(f => Has(f.Detail, "locator")) == 2, "Expected four spacer and two locator seal errors.");
                        Require(all.Count(f => f.Status == "Matched" && Has(f.Check, "plug")) == 13,
                            "Expected thirteen matched plugs.");
                        Require(all.Count(f => f.Check == "Trace") == 4, "Expected four traced circuits.");
                        issues.Checked = true;
                        var filtered = Findings(grid);
                        Require(filtered.Length == all.Count(f => f.Status == "Error" || f.Status == "Review") &&
                            filtered.All(f => f.Status == "Error" || f.Status == "Review"), "Issues filter lost or added rows.");
                        Require(sets.Count == before && start.Matches(new Camera(view)), "Loading or filtering moved the model.");

                        var row = grid.Rows.Cast<DataGridViewRow>().First(r => r.Visible &&
                            seals.Contains((Finding)r.Tag) && Has(((Finding)r.Tag).Detail, "spacer"));
                        Click(grid, row);
                        Require(restore.Enabled && sets.Count > before && !start.Matches(new Camera(view)) &&
                            Has(detail.Text, ((Finding)row.Tag).Detail), "Spacer error did not zoom and highlight. " + detail.Text);
                        Require(trace.Enabled, "A filtered-out trace must remain accessible from a seal error.");
                        using (var image = new Bitmap(form.Width, form.Height))
                        {
                            form.DrawToBitmap(image, new Rectangle(Point.Empty, form.Size));
                            image.Save(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "window.png"));
                        }
                        restore.PerformClick();
                        Require(!restore.Enabled && sets.Count == before && start.Matches(new Camera(view)),
                            "Error preview was not fully restored.");

                        issues.Checked = false;
                        circuit.SelectedIndex = circuit.FindStringExact("Green");
                        Require(circuit.SelectedIndex >= 0 && Findings(grid).Length == all.Count(f => f.Circuit == "Green") &&
                            Findings(grid).All(f => f.Circuit == "Green"), "Green circuit filter failed.");
                        trace.PerformClick();
                        Require(restore.Enabled && sets.Count > before, "Circuit trace was not displayed. " + detail.Text);
                        int highlighted = 0;
                        using (var preview = new ComScope())
                            for (int i = before + 1; i <= sets.Count; ++i)
                                highlighted += ((F.HighlightSet)preview.Own(sets.Item(i))).Count;
                        var green = all.Single(f => f.Circuit == "Green" && f.Check == "Trace");
                        Require(highlighted > 1 && highlighted >= green.Members.Length, "Trace did not include connected faces.");
                        restore.PerformClick();
                        Require(sets.Count == before && start.Matches(new Camera(view)), "Trace restore failed.");
                        // Leave a fresh preview active to verify the ordinary close path as well.
                        trace.PerformClick();
                        Require(sets.Count > before, "Could not reopen trace.");
                    }
                    finally { form.Close(); }
                }
                Application.DoEvents();
                Require(sets.Count == before && start.Matches(new Camera(view)), "Closing left CAD preview state behind.");
                Console.WriteLine("PASS 17729 auto-inspection, seals, plugs, filters, error zoom, trace and view cleanup.");
            }
        }
    }
}
