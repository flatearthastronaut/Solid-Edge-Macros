using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace PartDisplay
{
    internal sealed class ViewPicker : Form
    {
        internal const string LeaderOnly = "Leader instance", AllInstances = "All instances";
        private readonly DataGridView grid = NewGrid("DrawingViews");
        private readonly Font bold;

        internal ViewPicker(List<Engine.ViewPlan> views, List<DisplayRule> rules, Icon icon)
        {
            Text = "Part Display – Drawing views";
            Icon = icon;
            Font = SystemFonts.MessageBoxFont;
            bold = new Font(Font, FontStyle.Bold);
            AutoScaleMode = AutoScaleMode.Font;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            var sheets = views.GroupBy(view => view.Sheet).ToList();
            int keyHeight = 30 + 24 * Math.Min(5, rules.Count);
            ClientSize = new Size(900, 205 + keyHeight + 25 * Math.Min(12, Math.Max(4, sheets.Count + views.Count)));
            MinimumSize = new Size(510, 320);

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new Padding(10) };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, keyHeight));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(layout);
            layout.Controls.Add(new Label { AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 8),
                Text = "Check a tag to copy its settings to that view. Tags on local callouts always apply." }, 0, 0);

            grid.AccessibleName = "Drawing views and tags grouped by sheet";
            grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "View", HeaderText = "Drawing view",
                ReadOnly = true, Frozen = true, Width = 228, SortMode = DataGridViewColumnSortMode.NotSortable });
            foreach (DisplayRule rule in rules)
            {
                var column = new DataGridViewCheckBoxColumn { Name = rule.Tag, HeaderText = rule.Tag,
                    Tag = rule, ToolTipText = rule.KeyText, SortMode = DataGridViewColumnSortMode.NotSortable,
                    AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
                    MinimumWidth = Math.Max(130, TextRenderer.MeasureText(rule.Tag, Font).Width + 20) };
                column.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleCenter;
                grid.Columns.Add(column);
            }
            AddPartRows(views, rules);
            int desiredWidth = grid.Columns[0].Width + grid.Columns.Cast<DataGridViewColumn>().Skip(1).Sum(c => c.MinimumWidth) + 50;
            ClientSize = new Size(Math.Min(Screen.FromControl(this).WorkingArea.Width - 40,
                Math.Max(ClientSize.Width, desiredWidth)), ClientSize.Height);
            foreach (var sheet in sheets)
            {
                var heading = grid.Rows[grid.Rows.Add()];
                heading.Cells[0].Value = sheet.Key;
                heading.DefaultCellStyle.BackColor = SystemColors.Control;
                heading.DefaultCellStyle.Font = bold;
                for (int c = 1; c < heading.Cells.Count; c++) SetText(heading, c, "", "");
                foreach (Engine.ViewPlan view in sheet) AddView(view, rules);
            }
            // Commit on the first click or Space so Apply can immediately read it.
            grid.CurrentCellDirtyStateChanged += delegate {
                if (grid.IsCurrentCellDirty) grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            var sources = Engine.Sources(views);
            grid.CellValueChanged += delegate(object sender, DataGridViewCellEventArgs e) {
                if (e.RowIndex < 0 || e.ColumnIndex < 1) return;
                var choice = grid.Rows[e.RowIndex].Cells[e.ColumnIndex] as DataGridViewComboBoxCell;
                if (choice == null) return;
                foreach (Engine.Target target in (List<Engine.Target>)choice.Tag)
                    target.AllInstances = Object.Equals(choice.Value, AllInstances);
                // Changing the scope can make a tag available even where the
                // exact leader-connected instance already has a local override.
                foreach (DataGridViewRow row in grid.Rows)
                {
                    var view = row.Tag as Engine.ViewPlan;
                    if (view == null) continue;
                    view.FindAvailable(sources[view.AssemblyKey]);
                    SetViewCell(row, e.ColumnIndex, view, rules[e.ColumnIndex - 1]);
                }
            };
            grid.CurrentCell = null;
            layout.Controls.Add(grid, 0, 1);

            var keyBox = new GroupBox { Text = "Tag key", Dock = DockStyle.Fill, Padding = new Padding(5, 2, 5, 3) };
            var key = NewGrid("TagKey");
            key.AccessibleName = "Tag descriptions";
            key.ReadOnly = true;
            key.ColumnHeadersVisible = false;
            key.BorderStyle = BorderStyle.None;
            key.CellBorderStyle = DataGridViewCellBorderStyle.None;
            key.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells;
            key.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
            key.DefaultCellStyle.SelectionBackColor = SystemColors.Window;
            key.DefaultCellStyle.SelectionForeColor = SystemColors.WindowText;
            key.Columns.Add(new DataGridViewTextBoxColumn { Name = "Tag", AutoSizeMode = DataGridViewAutoSizeColumnMode.AllCells,
                DefaultCellStyle = new DataGridViewCellStyle { Font = bold, Padding = new Padding(4, 2, 10, 2) } });
            key.Columns.Add(new DataGridViewTextBoxColumn { Name = "Description", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });
            foreach (DisplayRule rule in rules) key.Rows.Add(rule.Tag, rule.KeyText);
            key.CurrentCell = null;
            keyBox.Controls.Add(key);
            layout.Controls.Add(keyBox, 0, 2);

            var buttons = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 5, Margin = new Padding(0, 6, 0, 0) };
            for (int i = 0; i < 5; i++) buttons.ColumnStyles.Add(i == 2
                ? new ColumnStyle(SizeType.Percent, 100) : new ColumnStyle(SizeType.AutoSize));
            var all = new Button { Name = "SelectAll", Text = "Select all", AutoSize = true };
            var clear = new Button { Name = "Clear", Text = "Clear", AutoSize = true };
            var apply = new Button { Name = "Apply", Text = "Apply", AutoSize = true, DialogResult = DialogResult.OK };
            var cancel = new Button { Name = "Cancel", Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
            all.Click += delegate { CheckAll(true); };
            clear.Click += delegate { CheckAll(false); };
            buttons.Controls.Add(all, 0, 0);
            buttons.Controls.Add(clear, 1, 0);
            buttons.Controls.Add(apply, 3, 0);
            buttons.Controls.Add(cancel, 4, 0);
            layout.Controls.Add(buttons, 0, 3);
            AcceptButton = apply;
            CancelButton = cancel;
        }

        private void AddPartRows(List<Engine.ViewPlan> views, List<DisplayRule> rules)
        {
            // A tag can occur on several parts. Repeat the two rows as needed.
            // Multiple callouts on the same assembly placement share one choice.
            var targets = views.SelectMany(v => v.Targets).ToLookup(t => t.Rule);
            var groups = rules.Select(rule => targets[rule].GroupBy(t =>
                (t.Source.AssemblyKey ?? t.Source.Label) + "\n" + t.Key, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.ToList()).ToList()).ToList();
            int pairs = Math.Max(1, groups.Max(column => column.Count));
            for (int i = 0; i < pairs; i++)
            {
                var names = grid.Rows[grid.Rows.Add()];
                var choices = grid.Rows[grid.Rows.Add()];
                names.Cells[0].Value = "Referenced part";
                choices.Cells[0].Value = "Instances";
                for (int c = 0; c < groups.Count; c++)
                {
                    if (i >= groups[c].Count)
                    {
                        SetText(names, c + 1, i == 0 ? "—" : "", "No linked part for this tag.");
                        SetText(choices, c + 1, "", "");
                        continue;
                    }
                    var linked = groups[c][i];
                    Engine.Target first = linked[0];
                    string tip = String.Join("\n", linked.Select(t => t.Label)) + "\n" + first.ModelFile;
                    SetText(names, c + 1, first.PartName, tip);
                    var nameCell = names.Cells[c + 1];
                    nameCell.Style.ForeColor = SystemColors.WindowText;
                    nameCell.Style.WrapMode = DataGridViewTriState.True;
                    // WinForms wraps at spaces, but standard fastener names are
                    // often one long token. Reserve enough room for the :number.
                    var column = grid.Columns[c + 1];
                    column.MinimumWidth = Math.Max(column.MinimumWidth, TextRenderer.MeasureText(first.PartName, Font).Width + 12);
                    if (linked.All(t => t.ModelFile != null))
                    {
                        var choice = new DataGridViewComboBoxCell { Tag = linked, ToolTipText = tip };
                        choice.Items.AddRange(LeaderOnly, AllInstances);
                        choices.Cells[c + 1] = choice;
                        choice.Value = LeaderOnly;
                    }
                    else SetText(choices, c + 1, LeaderOnly, "Solid Edge could not identify the referenced model file.");
                }
                names.MinimumHeight = 38;
                names.Height = Math.Max(38, names.GetPreferredHeight(names.Index, DataGridViewAutoSizeRowMode.AllCellsExceptHeader, true));
            }
        }

        private static DataGridView NewGrid(string name)
        {
            return new DataGridView { Name = name, Dock = DockStyle.Fill, AllowUserToAddRows = false,
                AllowUserToDeleteRows = false, AllowUserToResizeRows = false, RowHeadersVisible = false,
                MultiSelect = false, SelectionMode = DataGridViewSelectionMode.CellSelect, BackgroundColor = SystemColors.Window,
                BorderStyle = BorderStyle.FixedSingle, RowTemplate = { Height = 24 } };
        }

        private static void SetText(DataGridViewRow row, int column, string text, string tip)
        {
            var cell = new DataGridViewTextBoxCell { Value = text, ToolTipText = tip };
            row.Cells[column] = cell;
            cell.ReadOnly = true;
            cell.Style.Alignment = DataGridViewContentAlignment.MiddleCenter;
            cell.Style.ForeColor = SystemColors.GrayText;
        }

        private void AddView(Engine.ViewPlan view, List<DisplayRule> rules)
        {
            var row = grid.Rows[grid.Rows.Add()];
            row.Tag = view;
            row.Cells[0].Value = view.Description;
            row.Cells[0].Style.Padding = new Padding(12, 0, 0, 0);
            row.Cells[0].ToolTipText = view.Label + "  " + view.Model;
            for (int i = 0; i < rules.Count; i++)
                SetViewCell(row, i + 1, view, rules[i]);
        }

        private static void SetViewCell(DataGridViewRow row, int column, Engine.ViewPlan view, DisplayRule rule)
        {
            bool local = view.Targets.Any(t => t.Rule == rule);
            if (view.Available.Contains(rule))
            {
                if (!(row.Cells[column] is DataGridViewCheckBoxCell))
                    row.Cells[column] = new DataGridViewCheckBoxCell();
                if (row.Cells[column].Value == null) row.Cells[column].Value = false;
                row.Cells[column].ToolTipText = local ? "Local callouts apply automatically. Check to include other matching parts." :
                    "Apply " + rule.Tag + " to matching parts in this view.";
            }
            else SetText(row, column, local ? "Local" : "—", local ? "This tag applies here through a local callout." :
                "No matching tag to copy from another view of this assembly.");
        }

        private void CheckAll(bool check)
        {
            grid.EndEdit();
            foreach (DataGridViewRow row in grid.Rows)
                foreach (DataGridViewCell cell in row.Cells)
                    if (cell is DataGridViewCheckBoxCell) cell.Value = check;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (DialogResult == DialogResult.OK)
            {
                grid.EndEdit();
                foreach (DataGridViewRow row in grid.Rows)
                {
                    var view = row.Tag as Engine.ViewPlan;
                    if (view == null) continue;
                    view.Selected.Clear();
                    foreach (DataGridViewCell cell in row.Cells)
                        if (cell is DataGridViewCheckBoxCell && Object.Equals(cell.Value, true))
                            view.Selected.Add((DisplayRule)cell.OwningColumn.Tag);
                }
            }
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing && bold != null) bold.Dispose();
        }
    }
}
