using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Hammill.Automation;

[assembly: System.Reflection.AssemblyFileVersion("0.4.0.0")]

namespace FixtureChecker
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            SingleInstanceWindow.Run(@"Local\Hammill.FixtureCircuitChecker", CheckerWindow.Title, delegate {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                using (var window = new CheckerWindow()) Application.Run(window);
            });
        }
    }

    internal sealed partial class CheckerWindow : Form
    {
        internal const string Title = "Fixture Circuit Checker";
        private readonly ComboBox parts = new ComboBox { Name = "Part", DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
        private readonly Button load = MakeButton("Load active file");
        private readonly Button defaults = MakeButton("Restore defaults");
        private readonly Button scan = MakeButton("Check clearances");
        private readonly Button stop = MakeButton("Cancel");
        private readonly Button restore = MakeButton("Restore view");
        private ScanLocation location;
        private SolidEdgeSource.Preview preview;
        private string summary;
        private readonly TextBox passages = new TextBox { Name = "Passages", Width = 88 };
        private readonly TextBox holes = new TextBox { Name = "Holes", Width = 88 };
        private readonly Label status = MakeLabel("Open a part or assembly in Solid Edge, then load the active file.");
        private readonly DataGridView grid = new DataGridView();
        private readonly ReadingTimeline timeline = new ReadingTimeline();
        private static readonly Color Ink = Color.FromArgb(28, 53, 66);
        private static readonly Color Teal = Color.FromArgb(0, 100, 104);
        private bool busy, closing;
        private volatile bool cancelled;

        internal CheckerWindow()
        {
            Text = Title;
            using (var icon = typeof(CheckerWindow).Assembly.GetManifestResourceStream("FixtureChecker.Icon"))
                Icon = new Icon(icon);
            defaults.Name = "Reset";
            load.Name = "LoadParts";
            scan.Name = "Check";
            stop.Name = "Cancel";
            status.Name = "Status";
            restore.Name = "RestoreView";
            restore.Enabled = false;
            Font = new Font("Segoe UI", 10);
            ForeColor = Ink;
            BackColor = Color.White;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.Font;
            MinimumSize = new Size(830, 490);
            ClientSize = new Size(1020, 655);
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 8, Padding = new Padding(18, 14, 18, 12) };
            Controls.Add(layout);
            for (int i = 0; i < layout.RowCount; ++i)
                layout.RowStyles.Add(i == 6 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.AutoSize));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            var header = MakeLabel("Passage clearances");
            header.Font = new Font(Font.FontFamily, 15, FontStyle.Bold);
            header.ForeColor = Teal;
            layout.Controls.Add(header, 0, 0);

            var source = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Top, ColumnCount = 2, RowCount = 1 };
            source.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            source.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            parts.Margin = new Padding(8, 7, 0, 0);
            source.Controls.Add(load, 0, 0);
            source.Controls.Add(parts, 1, 0);
            layout.Controls.Add(source, 0, 1);

            var limits = Row();
            limits.Controls.Add(MakeLabel("Between circuits (in)"));
            limits.Controls.Add(passages);
            limits.Controls.Add(MakeLabel("Passage to other hole (in)"));
            limits.Controls.Add(holes);
            limits.Controls.Add(defaults);
            foreach (TextBox box in new[] { passages, holes })
                box.Margin = new Padding(4, 7, 18, 7);
            layout.Controls.Add(limits, 0, 2);

            var actions = Row();
            scan.ForeColor = Color.White;
            scan.FlatStyle = FlatStyle.Flat;
            scan.FlatAppearance.BorderSize = 0;
            actions.Controls.Add(scan);
            actions.Controls.Add(stop);
            actions.Controls.Add(restore);
            actions.Controls.Add(MakeLabel("Click a result to zoom in. Cyan marks the passage, magenta the other feature."));
            layout.Controls.Add(actions, 0, 3);
            layout.Controls.Add(SliderRow(), 0, 4);
            status.ForeColor = Teal;
            status.Margin = new Padding(3, 6, 3, 12);
            layout.Controls.Add(status, 0, 5);
            SetupGrid();
            // Progress occupies the empty results area while the worker runs.
            // Keep the existing cancel button and all settings in place.
            var results = new Panel { Dock = DockStyle.Fill };
            results.Controls.Add(grid);
            results.Controls.Add(timeline);
            layout.Controls.Add(results, 0, 6);
            layout.Controls.Add(MakeLabel("Read-only  /  Same circuit color skipped  /  Green, red, blue and violet bores  /  Face IDs in brackets"), 0, 7);
            ResetLimits();
            SetBusy(false);
            load.Click += delegate { LoadParts(); };
            parts.SelectedIndexChanged += delegate { InvalidateResults(); };
            defaults.Click += delegate { ResetLimits(); };
            passages.TextChanged += delegate { InvalidateResults(); };
            holes.TextChanged += delegate { InvalidateResults(); };
            scan.Click += delegate { Check(); };
            stop.Click += delegate { CancelScan(); };
            restore.Click += delegate { RestoreResults(); };
            // Use the clicked row's object, never an index into the original
            // unsorted list. Loading or sorting the grid must not move the view.
            grid.CellMouseClick += delegate(object sender, DataGridViewCellMouseEventArgs e) {
                if (e.Button == MouseButtons.Left && e.RowIndex >= 0 &&
                    (ModifierKeys & (Keys.Control | Keys.Shift)) == Keys.None)
                    Inspect(grid.Rows[e.RowIndex].Tag as Finding);
            };
            grid.KeyUp += delegate(object sender, KeyEventArgs e) {
                if (!e.Control && !e.Shift && (e.KeyCode == Keys.Up || e.KeyCode == Keys.Down) &&
                    grid.CurrentRow != null) Inspect(grid.CurrentRow.Tag as Finding);
            };
            FormClosing += delegate(object sender, FormClosingEventArgs e) {
                if (!busy) return;
                e.Cancel = true;
                closing = true;
                CancelScan();
            };
            FormClosed += delegate {
                ClearPreview(false);
                sliderTimer.Dispose();
                Icon.Dispose();
            };
        }

        private void Inspect(Finding hit)
        {
            if (hit == null || location == null || busy || closing) return;
            sliderTimer.Stop();
            using (new OleMessageFilter())
            {
                try
                {
                    ReleaseHighlights();
                    var previous = preview;
                    preview = new SolidEdgeSource.Preview(location, hit, previous == null ? null : previous.StartingView);
                    if (previous != null) previous.Close(false);
                    restore.Enabled = true;
                    status.Text = "Cyan   " + hit.First.Caption + "      /      Magenta   " + hit.Second.Caption +
                        (hit.Gap.HasValue ? "      /      Gap   " + hit.Gap.Value.ToString("0.0000") + " in" :
                         "      /      Face extents only, gap unmeasured");
                }
                catch (Exception ex)
                {
                    RestoreResults();
                    status.Text = "Could not show this result. " + ex.Message;
                }
            }
        }

        private void ClearPreview(bool restoreCamera)
        {
            sliderTimer.Stop();
            if (preview != null || highlights != null)
            using (new OleMessageFilter())
            {
                ReleaseHighlights();
                if (preview != null)
                {
                    if (restoreCamera) preview.Close(true);
                    else preview.Dispose();
                }
            }
            preview = null;
            restore.Enabled = false;
        }

        private static Label MakeLabel(string caption)
        {
            return new Label { AutoSize = true, Text = caption, Margin = new Padding(3, 10, 5, 5), UseMnemonic = false };
        }

        private static Button MakeButton(string caption)
        {
            return new Button { Text = caption, AutoSize = true, Padding = new Padding(9, 3, 9, 3) };
        }

        private static FlowLayoutPanel Row()
        {
            return new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top, Margin = Padding.Empty };
        }

        private void SetupGrid()
        {
            grid.Name = "Results";
            grid.Dock = DockStyle.Fill;
            grid.ReadOnly = true;
            grid.AllowUserToAddRows = grid.AllowUserToDeleteRows = grid.AllowUserToResizeRows = false;
            grid.RowHeadersVisible = false;
            grid.BackgroundColor = Color.White;
            grid.BorderStyle = BorderStyle.FixedSingle;
            grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            grid.GridColor = Color.FromArgb(218, 226, 230);
            grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            grid.ColumnHeadersHeight = 36;
            grid.RowTemplate.Height = 30;
            grid.EnableHeadersVisualStyles = false;
            grid.ColumnHeadersDefaultCellStyle.BackColor = Ink;
            grid.ColumnHeadersDefaultCellStyle.ForeColor = Color.White;
            grid.DefaultCellStyle.SelectionBackColor = Color.FromArgb(209, 234, 237);
            grid.DefaultCellStyle.SelectionForeColor = Ink;
            grid.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(247, 250, 251);
            grid.ClipboardCopyMode = DataGridViewClipboardCopyMode.EnableAlwaysIncludeHeaderText;
            foreach (string title in new[] { "Status", "Gap (in)", "Target (in)", "Circuit", "Passage face", "Against", "Other face" })
            {
                var column = new DataGridViewTextBoxColumn { HeaderText = title, Name = title,
                    AutoSizeMode = title.EndsWith("face") ? DataGridViewAutoSizeColumnMode.Fill : DataGridViewAutoSizeColumnMode.AllCells,
                    MinimumWidth = 85, SortMode = DataGridViewColumnSortMode.Automatic };
                if (title.EndsWith("(in)"))
                {
                    column.ValueType = typeof(double);
                    column.DefaultCellStyle.Format = title == "Gap (in)" ? "0.0000####" : "0.000#####";
                    column.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
                }
                grid.Columns.Add(column);
            }
        }

        private void ResetLimits()
        {
            if (usingSlider) RestoreResults();
            ResetSlider();
            passages.Text = holes.Text = Targets.DefaultInches.ToString("0.000", CultureInfo.CurrentCulture);
        }

        private void InvalidateResults()
        {
            // Manual targets may exceed the range captured for the slider.
            ClearResults();
            scan.Enabled = !busy && parts.SelectedIndex >= 0;
            if (!busy && scan.Enabled) status.Text = "Ready to check the selected part.";
        }

        private void ClearResults()
        {
            ClearPreview(false);
            slider.Enabled = highlight.Enabled = false;
            usingSlider = false;
            cached = null;
            location = null;
            ResetSlider();
            grid.Rows.Clear();
        }

        private void SetBusy(bool working)
        {
            busy = working;
            parts.Enabled = load.Enabled = passages.Enabled = holes.Enabled = defaults.Enabled = !working;
            stop.Enabled = working;
            scan.Enabled = !working && parts.SelectedIndex >= 0;
            scan.BackColor = scan.Enabled ? Teal : SystemColors.Control;
        }

        private void CancelScan()
        {
            cancelled = true;
            stop.Enabled = false;
            timeline.Cancelling();
            status.Text = "Cancelling after the current Solid Edge call...";
        }

        // One dedicated STA per operation keeps the form usable while Solid
        // Edge measures distances. No COM references cross the thread boundary.
        private void Run<T>(string selection, Func<T> work, Action<T> complete)
        {
            if (busy) return;
            ClearResults();
            cancelled = false;
            SetBusy(true);
            status.Visible = grid.Visible = false;
            timeline.Start(selection);
            var worker = new Thread(new ThreadStart(delegate {
                T result = default(T);
                string failure = null;
                try { using (new OleMessageFilter()) result = work(); }
                catch (OperationCanceledException) { failure = "Cancelled."; }
                catch (Exception ex) { failure = "Could not complete the check. " + ex.Message; }
                BeginInvoke((Action)delegate {
                    timeline.Finish();
                    status.Visible = grid.Visible = true;
                    SetBusy(false);
                    if (closing) { Close(); return; }
                    if (cancelled) status.Text = "Cancelled. No partial results displayed.";
                    else if (failure != null) status.Text = failure;
                    else complete(result);
                });
            }));
            worker.SetApartmentState(ApartmentState.STA);
            worker.IsBackground = true;
            worker.Start();
        }

        private void LoadParts()
        {
            parts.Items.Clear();
            Run(null, () => SolidEdgeSource.ListParts(() => cancelled, timeline.Report), names => {
                parts.Items.AddRange(names.ToArray());
                if (names.Count > 0) { parts.SelectedIndex = 0; SetBusy(false); }
                else status.Text = "No accessible top-level parts. Open the plate directly and reload.";
            });
        }

        private void Check()
        {
            Targets targets;
            try { targets = Targets.Parse(passages.Text, holes.Text); }
            catch (ArgumentException ex) { status.Text = ex.Message; return; }
            string selection = (string)parts.SelectedItem;
            Run(selection, delegate {
                using (var source = new SolidEdgeSource(selection))
                {
                    var faces = source.Read(() => cancelled, timeline.Report);
                    var rows = Scan.Run(faces, ClearanceResults.Envelope(targets), source.Distance, () => cancelled, timeline.Report);
                    source.VerifyCurrent();
                    return Tuple.Create(source.Location(selection), new ClearanceResults(targets, rows));
                }
            }, result => {
                location = result.Item1;
                cached = result.Item2;
                ShowRows(cached.Configured());
                slider.Enabled = highlight.Enabled = true;
            });
        }

        private void ShowRows(List<Finding> rows)
        {
            // Keep the operator's sort while moving the slider. Populate in
            // one batch to avoid resizing every column once per pair.
            var sortBy = grid.SortedColumn;
            var direction = grid.SortOrder == SortOrder.Descending ?
                System.ComponentModel.ListSortDirection.Descending : System.ComponentModel.ListSortDirection.Ascending;
            grid.Rows.Clear();
            var display = new List<DataGridViewRow>(rows.Count);
            foreach (var hit in rows)
            {
                var row = (DataGridViewRow)grid.RowTemplate.Clone();
                row.CreateCells(grid, hit.Status, hit.Gap, hit.Target, hit.Circuit, hit.First.Caption, hit.Other, hit.Second.Caption);
                row.Tag = hit;
                var cell = row.Cells[0];
                cell.Style.ForeColor = hit.Status == "Review" ? Color.FromArgb(135, 81, 0) : Color.FromArgb(168, 36, 32);
                if (hit.Reason != null) cell.ToolTipText = hit.Reason;
                display.Add(row);
            }
            if (display.Count != 0) grid.Rows.AddRange(display.ToArray());
            if (sortBy != null) grid.Sort(sortBy, direction);
            grid.ClearSelection();
            summary = status.Text = rows.Count == 0 ? "No contacts or below-target gaps found among the checked bores." :
                string.Format("{0} below target   /   {1} contacts   /   {2} unmeasured",
                    rows.Count(r => r.Status == "Review"), rows.Count(r => r.Status == "Contact"), rows.Count(r => !r.Gap.HasValue));
        }
    }
}
