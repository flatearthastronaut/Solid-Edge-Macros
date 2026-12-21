using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Hammill.Automation;

[assembly: System.Reflection.AssemblyFileVersion("0.1.0.0")]

namespace FixtureInspector
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            SingleInstanceWindow.Run(@"Local\Hammill.FixtureCircuitInspector", InspectorWindow.Title, delegate {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                bool autoScan = args.Contains("-inspect", StringComparer.OrdinalIgnoreCase);
                using (var window = new InspectorWindow(autoScan)) Application.Run(window);
            });
        }
    }

    internal sealed class InspectorWindow : Form
    {
        internal const string Title = "Fixture Circuit Inspector";
        private static readonly Color Ink = Color.FromArgb(28, 53, 66);
        private static readonly Color Teal = Color.FromArgb(0, 100, 104);
        private static readonly Color Red = Color.FromArgb(168, 36, 32);
        private static readonly Color Amber = Color.FromArgb(135, 81, 0);

        private readonly ComboBox parts = Choice("Part");
        private readonly ComboBox circuits = Choice("Circuit");
        private readonly CheckBox issues = new CheckBox { Name = "IssuesOnly", Text = "Issues only", AutoSize = true };
        private readonly Button load = MakeButton("LoadParts", "Load active file");
        private readonly Button inspect = MakeButton("Inspect", "Inspect");
        private readonly Button stop = MakeButton("Cancel", "Cancel");
        private readonly Button trace = MakeButton("Trace", "Trace circuit");
        private readonly Button restore = MakeButton("RestoreView", "Restore view");
        private readonly Label status = MakeLabel("Open the fixture assembly in Solid Edge.");
        private readonly DataGridView grid = new DataGridView();
        private readonly ReadingTimeline timeline = new ReadingTimeline();
        private readonly TextBox detail = new TextBox {
            Name = "Detail", Dock = DockStyle.Fill, ReadOnly = true, Multiline = true,
            ScrollBars = ScrollBars.Vertical, BackColor = Color.FromArgb(244, 249, 250),
            ForeColor = Ink, BorderStyle = BorderStyle.FixedSingle, TabStop = false
        };
        private ScanLocation location;
        private SolidEdgeSource.Preview preview;
        private List<Finding> rows;
        private bool busy, closing, updating;
        private volatile bool cancelled;

        internal InspectorWindow(bool inspectOnLoad = false)
        {
            Text = Title;
            using (var icon = typeof(InspectorWindow).Assembly.GetManifestResourceStream("FixtureInspector.Icon"))
                Icon = new Icon(icon);
            Font = new Font("Segoe UI", 10);
            ForeColor = Ink;
            BackColor = Color.White;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.Font;
            MinimumSize = new Size(820, 500);
            ClientSize = new Size(1040, 665);

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 7, Padding = new Padding(15, 9, 15, 12) };
            Controls.Add(layout);
            for (int i = 0; i < layout.RowCount; ++i)
                layout.RowStyles.Add(i == 4 ? new RowStyle(SizeType.Percent, 100) :
                    i == 5 ? new RowStyle(SizeType.Absolute, 3 * Font.Height + 14) : new RowStyle(SizeType.AutoSize));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            var header = MakeLabel("Circuit tracing and seal checks");
            header.Font = new Font(Font.FontFamily, 15, FontStyle.Bold);
            header.ForeColor = Teal;
            layout.Controls.Add(header, 0, 0);

            var source = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Top, ColumnCount = 4, RowCount = 1, Margin = Padding.Empty };
            source.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            source.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            source.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            source.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            parts.Dock = DockStyle.Fill;
            inspect.ForeColor = Color.White;
            inspect.FlatStyle = FlatStyle.Flat;
            inspect.FlatAppearance.BorderSize = 0;
            source.Controls.Add(load, 0, 0);
            source.Controls.Add(parts, 1, 0);
            source.Controls.Add(inspect, 2, 0);
            source.Controls.Add(stop, 3, 0);
            layout.Controls.Add(source, 0, 1);

            var actions = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top, Margin = Padding.Empty };
            circuits.Width = 170;
            issues.Margin = new Padding(8, 10, 20, 3);
            actions.Controls.Add(MakeLabel("Circuit"));
            actions.Controls.Add(circuits);
            actions.Controls.Add(issues);
            actions.Controls.Add(trace);
            actions.Controls.Add(restore);
            layout.Controls.Add(actions, 0, 2);
            status.Name = "Status";
            status.ForeColor = Teal;
            status.Margin = new Padding(3, 7, 3, 10);
            layout.Controls.Add(status, 0, 3);

            SetupGrid();
            var results = new Panel { Dock = DockStyle.Fill };
            results.Controls.Add(grid);
            results.Controls.Add(timeline);
            layout.Controls.Add(results, 0, 4);
            layout.Controls.Add(detail, 0, 5);
            layout.Controls.Add(MakeLabel("Read-only   /   Click a row to inspect it in Solid Edge.   /   Face IDs in brackets   /   Rescan after assembly changes."), 0, 6);

            ClearResults();
            UpdateControls();
            Shown += delegate { LoadParts(inspectOnLoad); };
            load.Click += delegate { LoadParts(false); };
            parts.SelectedIndexChanged += delegate {
                ClearResults();
                UpdateControls();
                if (inspect.Enabled) status.Text = "Ready to inspect the selected part.";
            };
            inspect.Click += delegate { Inspect(); };
            stop.Click += delegate { CancelScan(); };
            circuits.SelectedIndexChanged += delegate { ShowRows(); };
            issues.CheckedChanged += delegate { ShowRows(); };
            trace.Click += delegate { ShowFinding(SelectedTrace()); };
            restore.Click += delegate { ClearPreview(true); };

            // Sorting and filtering never move the camera. A deliberate click
            // or keyboard action resolves the object on the displayed row.
            grid.CellMouseClick += delegate(object sender, DataGridViewCellMouseEventArgs e) {
                if (e.Button == MouseButtons.Left && e.RowIndex >= 0)
                    ShowFinding(grid.Rows[e.RowIndex].Tag as Finding);
            };
            grid.KeyUp += delegate(object sender, KeyEventArgs e) {
                if ((e.KeyCode == Keys.Up || e.KeyCode == Keys.Down || e.KeyCode == Keys.Space) &&
                    grid.CurrentRow != null) ShowFinding(grid.CurrentRow.Tag as Finding);
            };
            grid.SelectionChanged += delegate {
                if (!updating) trace.Enabled = SelectedTrace() != null;
            };
            FormClosing += delegate(object sender, FormClosingEventArgs e) {
                if (!busy) return;
                e.Cancel = true;
                closing = true;
                CancelScan();
            };
            FormClosed += delegate {
                ClearPreview(false);
                Icon.Dispose();
            };
        }

        private static ComboBox Choice(string name)
        {
            return new ComboBox { Name = name, DropDownStyle = ComboBoxStyle.DropDownList, Margin = new Padding(6, 7, 6, 0) };
        }

        private static Label MakeLabel(string text)
        {
            return new Label { AutoSize = true, Text = text, Margin = new Padding(3, 10, 5, 5), UseMnemonic = false };
        }

        private static Button MakeButton(string name, string text)
        {
            return new Button { Name = name, Text = text, AutoSize = true, Padding = new Padding(9, 3, 9, 3) };
        }

        private void SetupGrid()
        {
            grid.Name = "Results";
            grid.Dock = DockStyle.Fill;
            grid.ReadOnly = true;
            grid.MultiSelect = false;
            grid.AllowUserToAddRows = grid.AllowUserToDeleteRows = grid.AllowUserToResizeRows = false;
            grid.RowHeadersVisible = false;
            grid.BackgroundColor = Color.White;
            grid.BorderStyle = BorderStyle.FixedSingle;
            grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            grid.GridColor = Color.FromArgb(218, 226, 230);
            grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            grid.ColumnHeadersHeight = Math.Max(36, 2 * Font.Height);
            grid.RowTemplate.MinimumHeight = Math.Max(30, Font.Height + 10);
            grid.EnableHeadersVisualStyles = false;
            grid.ColumnHeadersDefaultCellStyle.BackColor = Ink;
            grid.ColumnHeadersDefaultCellStyle.ForeColor = Color.White;
            grid.DefaultCellStyle.SelectionBackColor = Color.FromArgb(209, 234, 237);
            grid.DefaultCellStyle.SelectionForeColor = Ink;
            grid.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(247, 250, 251);
            grid.ClipboardCopyMode = DataGridViewClipboardCopyMode.EnableAlwaysIncludeHeaderText;
            foreach (string title in new[] { "Status", "Circuit", "Check", "Plate face", "Detail" })
            {
                grid.Columns.Add(new DataGridViewTextBoxColumn {
                    HeaderText = title, Name = title, MinimumWidth = title == "Detail" ? 240 : 85,
                    AutoSizeMode = title == "Detail" ? DataGridViewAutoSizeColumnMode.Fill : DataGridViewAutoSizeColumnMode.AllCells,
                    SortMode = DataGridViewColumnSortMode.Automatic
                });
            }
            // Show each visible explanation without truncating the reason for
            // an error. Only measure rows within the current viewport.
            grid.Columns["Detail"].DefaultCellStyle.WrapMode = DataGridViewTriState.True;
            grid.Columns["Detail"].DefaultCellStyle.Padding = new Padding(2, 4, 2, 4);
            grid.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.DisplayedCellsExceptHeaders;
        }

        // Keep all CAD references on the STA that acquired them. The UI receives
        // a detached list of findings and creates a fresh preview on demand.
        private void Run<T>(string selection, Func<T> work, Action<T> complete)
        {
            if (busy || closing) return;
            ClearResults();
            cancelled = false;
            busy = true;
            UpdateControls();
            status.Text = selection == null ? "Loading active file..." : "Inspecting passages and hardware...";
            grid.Visible = false;
            timeline.Start(selection);
            var worker = new Thread(new ThreadStart(delegate {
                T result = default(T);
                string failure = null;
                try { using (new OleMessageFilter()) result = work(); }
                catch (OperationCanceledException) { failure = "Cancelled."; }
                catch (Exception ex) { failure = ex.Message; }
                BeginInvoke((Action)delegate {
                    timeline.Finish();
                    grid.Visible = true;
                    busy = false;
                    UpdateControls();
                    if (closing) { Close(); return; }
                    if (cancelled) status.Text = "Cancelled. No partial results displayed.";
                    else if (failure != null)
                    {
                        status.Text = "Could not complete the check.";
                        detail.Text = failure;
                    }
                    else complete(result);
                });
            }));
            worker.SetApartmentState(ApartmentState.STA);
            worker.IsBackground = true;
            worker.Start();
        }

        private void CancelScan()
        {
            cancelled = true;
            stop.Enabled = false;
            timeline.Cancelling();
            status.Text = "Cancelling after the current Solid Edge call...";
        }

        private void LoadParts(bool autoScan)
        {
            parts.Items.Clear();
            Run(null, () => SolidEdgeSource.ListParts(() => cancelled, timeline.Report), names => {
                parts.Items.AddRange(names.ToArray());
                if (names.Count == 0)
                {
                    status.Text = "No accessible top-level parts. Open the fixture assembly and reload.";
                    return;
                }
                parts.SelectedIndex = 0;
                if (autoScan) Inspect();
            });
        }

        private void Inspect()
        {
            string selection = parts.SelectedItem as string;
            if (selection == null) return;
            Run(selection, delegate {
                using (var source = new SolidEdgeSource(selection))
                {
                    var findings = source.Inspect(() => cancelled, timeline.Report);
                    source.VerifyCurrent();
                    return Tuple.Create(source.Location(selection), findings);
                }
            }, result => {
                location = result.Item1;
                rows = result.Item2.OrderBy(hit => hit.Status == "Error" ? 0 : hit.Status == "Review" ? 1 : 2)
                    .ThenBy(hit => hit.Circuit).ThenBy(hit => hit.Check).ToList();
                foreach (string name in rows.Select(hit => hit.Circuit).Where(s => !String.IsNullOrEmpty(s)).Distinct().OrderBy(s => s))
                    circuits.Items.Add(name);
                ShowRows();
            });
        }

        private void UpdateControls()
        {
            parts.Enabled = load.Enabled = !busy;
            stop.Enabled = busy && !cancelled;
            inspect.Enabled = !busy && parts.SelectedIndex >= 0;
            inspect.BackColor = inspect.Enabled ? Teal : SystemColors.Control;
            circuits.Enabled = issues.Enabled = !busy && rows != null && rows.Count > 0;
            trace.Enabled = SelectedTrace() != null;
        }

        private void ClearResults()
        {
            ClearPreview(false);
            rows = null;
            location = null;
            circuits.Items.Clear();
            circuits.Items.Add("All circuits");
            circuits.SelectedIndex = 0;
            issues.Checked = false;
            grid.Rows.Clear();
            detail.Clear();
            status.ForeColor = Teal;
        }

        private void ShowRows()
        {
            if (rows == null || busy || updating) return;
            ClearPreview(false);
            updating = true;
            grid.SuspendLayout();
            try
            {
                grid.Rows.Clear();
                var display = new List<DataGridViewRow>(rows.Count);
                foreach (var hit in rows)
                {
                    if (circuits.SelectedIndex > 0 && hit.Circuit != (string)circuits.SelectedItem) continue;
                    if (issues.Checked && hit.Status != "Error" && hit.Status != "Review") continue;
                    var row = (DataGridViewRow)grid.RowTemplate.Clone();
                    row.CreateCells(grid, hit.Status, hit.Circuit, hit.Check, hit.First == null ? "" : hit.First.Caption, hit.Detail);
                    row.Tag = hit;
                    var cell = row.Cells[0];
                    cell.Style.ForeColor = cell.Style.SelectionForeColor =
                        hit.Status == "Error" ? Red : hit.Status == "Review" ? Amber : Teal;
                    if (hit.Status == "Error") row.DefaultCellStyle.BackColor = Color.FromArgb(255, 240, 238);
                    row.Cells[4].ToolTipText = hit.Detail;
                    display.Add(row);
                }
                if (display.Count > 0) grid.Rows.AddRange(display.ToArray());
                grid.ClearSelection();
                // Totals always describe the inspection, including any errors
                // hidden by a circuit selection or the issues-only filter.
                int errors = rows.Count(r => r.Status == "Error");
                int reviews = rows.Count(r => r.Status == "Review");
                int plugs = rows.Count(r => r.Status == "Matched" && r.Check != null &&
                    r.Check.IndexOf("plug", StringComparison.OrdinalIgnoreCase) >= 0);
                status.ForeColor = errors > 0 ? Red : reviews > 0 ? Amber : Teal;
                status.Text = rows.Count == 0 ? "No inspection results. Check the selected plate and circuit colors." :
                    String.Format("All circuits     Errors  {0}      /      Review  {1}      /      Plugs matched  {2}      /      Showing {3} of {4} results",
                        errors, reviews, plugs, display.Count, rows.Count);
                detail.Text = display.Count == 0 ? "No results to display with these settings." :
                    "Select a circuit or a row, then use Trace circuit to see the connected passages.";
            }
            finally
            {
                grid.ResumeLayout();
                updating = false;
                UpdateControls();
            }
        }

        private Finding SelectedTrace()
        {
            // Search the entire scan so the user can follow the circuit for a
            // missing seal even while successful trace rows are filtered out.
            if (busy || rows == null) return null;
            var selected = grid.SelectedRows.Count == 0 ? null : grid.SelectedRows[0].Tag as Finding;
            if (selected != null && selected.Check == "Trace") return selected;
            string name = selected != null ? selected.Circuit :
                circuits.SelectedIndex > 0 ? circuits.SelectedItem as string : null;
            if (String.IsNullOrEmpty(name)) return null;
            // An interrupted circuit can have two groups of the same color.
            // Follow the selected face instead of picking an unrelated branch.
            var matches = rows.Where(r => r.Check == "Trace" && r.Circuit == name).ToList();
            if (selected != null) return matches.FirstOrDefault(r => r.Members.Contains(selected.First));
            return matches.Count == 1 ? matches[0] : null;
        }

        private void ShowFinding(Finding hit)
        {
            if (hit == null || location == null || busy || closing) return;
            detail.Text = hit.Circuit + "   /   " + hit.Check + "   /   " + hit.Detail;
            if (hit.First == null)
            {
                ClearPreview(false);
                return;
            }
            using (new OleMessageFilter())
            {
                try
                {
                    var previous = preview;
                    preview = new SolidEdgeSource.Preview(location, hit, previous == null ? null : previous.StartingView);
                    if (previous != null) previous.Close(false);
                    restore.Enabled = true;
                }
                catch (Exception ex)
                {
                    ClearPreview(true);
                    detail.Text = "Could not show this result. " + ex.Message + Environment.NewLine + detail.Text;
                }
            }
        }

        private void ClearPreview(bool restoreCamera)
        {
            if (preview != null)
            using (new OleMessageFilter())
            {
                if (restoreCamera) preview.Close(true);
                else preview.Dispose();
            }
            preview = null;
            restore.Enabled = false;
        }
    }
}
