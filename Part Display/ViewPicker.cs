using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace PartDisplay
{
    internal sealed class ViewPicker : Form
    {
        internal const string LeaderOnly = "Leader instance", AllInstances = "All instances";
        private readonly DataGridView grid = NewGrid("DrawingViews");
        private readonly Font bold;
        private readonly List<Image> pictures = new List<Image>();
        private bool refreshing;

        internal ViewPicker(List<Engine.ViewPlan> views, List<Engine.Target> tags, WorkbookRules workbook, Icon icon)
        {
            Text = "Part Display – Drawing views";
            Icon = icon;
            Font = SystemFonts.MessageBoxFont;
            bold = new Font(Font, FontStyle.Bold);
            AutoScaleMode = AutoScaleMode.Font;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            var sheets = views.GroupBy(view => view.Sheet).ToList();
            // Use the same workbook snapshot for scanning and for the full reference key.
            var rules = workbook.InColumnOrder.ToList();
            string folder = Path.GetDirectoryName(workbook.PathName);
            var examples = rules.ToDictionary(r => r, r => ReadExample(folder, r.Tag));
            int keyHeight = rules.Count == 0 ? 0 : Math.Min(246, 40 + rules.Sum(r => examples[r] == null ? 24 : 118));
            ClientSize = new Size(900, Math.Min(Screen.FromControl(this).WorkingArea.Height - 64,
                225 + keyHeight + 25 * Math.Min(12, Math.Max(4, sheets.Count + views.Count))));
            MinimumSize = new Size(510, 320);

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new Padding(10) };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, keyHeight));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(layout);
            layout.Controls.Add(new Label { AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 8),
                Text = tags.Count == 0 ? "No configured callout tags were found on the working sheets." :
                "Check a callout to copy its settings to that view. Local callouts always apply." }, 0, 0);

            grid.AccessibleName = "Drawing views and tags grouped by sheet";
            grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "View", HeaderText = "Drawing view",
                ReadOnly = true, Frozen = true, Width = 228, SortMode = DataGridViewColumnSortMode.NotSortable });
            var counts = tags.ToLookup(t => t.Rule);
            var numbers = new Dictionary<DisplayRule,int>();
            foreach (Engine.Target target in tags)
            {
                DisplayRule rule = target.Rule;
                int number;
                numbers.TryGetValue(rule, out number);
                numbers[rule] = ++number;
                string heading = counts[rule].Count() == 1 ? rule.Tag : rule.Tag + " (" + number + ")";
                var column = new DataGridViewCheckBoxColumn { Name = heading, HeaderText = heading,
                    Tag = target, ToolTipText = target.Label, SortMode = DataGridViewColumnSortMode.NotSortable,
                    AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
                    MinimumWidth = Math.Max(130, TextRenderer.MeasureText(rule.Tag, Font).Width + 20) };
                column.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleCenter;
                grid.Columns.Add(column);
            }
            if (tags.Count > 0) AddPartRows(tags);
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
                foreach (Engine.ViewPlan view in sheet) AddView(view, tags);
            }
            // Commit on the first click or Space so Apply can immediately read it.
            grid.CurrentCellDirtyStateChanged += delegate {
                if (grid.IsCurrentCellDirty) grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            var sources = Engine.Sources(views);
            grid.CellValueChanged += delegate(object sender, DataGridViewCellEventArgs e) {
                if (refreshing || e.RowIndex < 0 || e.ColumnIndex < 1) return;
                var choice = grid.Rows[e.RowIndex].Cells[e.ColumnIndex] as DataGridViewComboBoxCell;
                if (choice == null) return;
                var target = tags[e.ColumnIndex - 1];
                refreshing = true;
                try
                {
                    if (e.RowIndex == 1)
                    {
                        target.UseAssembly = !Object.Equals(choice.Value, "Part");
                        SetInstanceChoice(grid.Rows[2], e.ColumnIndex, target);
                    }
                    else target.Effective.AllInstances = Object.Equals(choice.Value, AllInstances);
                    foreach (DataGridViewRow row in grid.Rows)
                    {
                        var view = row.Tag as Engine.ViewPlan;
                        if (view == null) continue;
                        view.FindAvailable(sources[view.AssemblyKey]);
                        for (int i = 0; i < tags.Count; i++) SetViewCell(row, i + 1, view, tags[i]);
                    }
                }
                finally { refreshing = false; }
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
            key.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
            key.DefaultCellStyle.SelectionBackColor = SystemColors.Window;
            key.DefaultCellStyle.SelectionForeColor = SystemColors.WindowText;
            key.Columns.Add(new DataGridViewTextBoxColumn { Name = "Tag", AutoSizeMode = DataGridViewAutoSizeColumnMode.AllCells,
                DefaultCellStyle = new DataGridViewCellStyle { Font = bold, Padding = new Padding(4, 2, 10, 2) } });
            key.Columns.Add(new DataGridViewTextBoxColumn { Name = "Description", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });
            if (pictures.Count > 0)
            {
                key.Columns.Add(new DataGridViewImageColumn { Name = "Example", Width = 146, ImageLayout = DataGridViewImageCellLayout.Zoom,
                    DefaultCellStyle = new DataGridViewCellStyle { NullValue = null, Padding = new Padding(3) } });
                key.Columns["Example"].DisplayIndex = 1;
            }
            foreach (DisplayRule rule in rules)
            {
                var row = key.Rows[key.Rows.Add(rule.Tag, rule.KeyText)];
                row.Cells["Description"].ToolTipText = rule.KeyText;
                if (examples[rule] != null)
                {
                    row.Cells["Example"].Value = examples[rule];
                    row.Cells["Example"].ToolTipText = "Click to enlarge the " + rule.Tag + " example.";
                    row.Height = 118;
                }
            }
            key.CellClick += delegate(object sender, DataGridViewCellEventArgs e) {
                if (e.RowIndex < 0 || e.ColumnIndex < 0 || key.Columns[e.ColumnIndex].Name != "Example") return;
                var image = key.Rows[e.RowIndex].Cells[e.ColumnIndex].Value as Image;
                if (image == null) return;
                using (var preview = new Form { Text = key.Rows[e.RowIndex].Cells["Tag"].Value + " example",
                    StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, Icon = Icon,
                    ClientSize = new Size(Math.Min(Math.Max(260, image.Width), Screen.FromControl(this).WorkingArea.Width - 80),
                        Math.Min(Math.Max(240, image.Height), Screen.FromControl(this).WorkingArea.Height - 80)) })
                {
                    preview.Controls.Add(new PictureBox { Image = image, SizeMode = PictureBoxSizeMode.Zoom, Dock = DockStyle.Fill });
                    preview.ShowDialog(this);
                }
            };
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

        private Image ReadExample(string folder, string tag)
        {
            string name = tag.Substring(1) + " example.png";
            if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return null;
            string path = Path.Combine(folder, name);
            if (!File.Exists(path)) return null;
            try
            {
                using (var source = Image.FromFile(path))
                {
                    var image = new Bitmap(source);
                    pictures.Add(image);
                    return image;
                }
            }
            catch (ArgumentException) { return null; }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            catch (OutOfMemoryException) { return null; } // GDI+ also uses this for invalid PNGs.
        }

        private void AddPartRows(List<Engine.Target> tags)
        {
            var names = grid.Rows[grid.Rows.Add()];
            var levels = grid.Rows[grid.Rows.Add()];
            var choices = grid.Rows[grid.Rows.Add()];
            names.Cells[0].Value = "Referenced part";
            levels.Cells[0].Value = "Apply to";
            choices.Cells[0].Value = "Instances";
            names.MinimumHeight = 38;
            for (int i = 0; i < tags.Count; i++)
            {
                var target = tags[i];
                int c = i + 1;
                if (target.Source == null)
                {
                    SetText(names, c, "Unresolved leader", target.Label);
                    SetText(levels, c, "—", target.Label);
                    SetText(choices, c, "—", target.Label);
                    continue;
                }
                SetText(names, c, target.PartName, target.Label + "\n" + target.ModelFile);
                names.Cells[c].Style.ForeColor = SystemColors.WindowText;
                string parent = target.ParentAssembly == null ? "" : "Subassembly – " + target.ParentAssembly.PartName;
                if (target.ParentAssembly == null) SetText(levels, c, "Part", "This part is directly in the top-level assembly.");
                else SetChoice(levels, c, "Part", parent, "Part", target.ParentAssembly.Label);
                SetInstanceChoice(choices, c, target);
                var column = grid.Columns[c];
                column.MinimumWidth = Math.Max(column.MinimumWidth, Math.Max(TextRenderer.MeasureText(target.PartName, Font).Width + 12,
                    TextRenderer.MeasureText(parent, Font).Width + 30));
            }
        }

        private static void SetChoice(DataGridViewRow row, int column, string first, string second, string selected, string tip)
        {
            var cell = new DataGridViewComboBoxCell { ToolTipText = tip };
            cell.Items.AddRange(first, second);
            row.Cells[column] = cell;
            cell.Value = selected;
        }

        private static void SetInstanceChoice(DataGridViewRow row, int column, Engine.Target target)
        {
            var effective = target.Effective;
            if (effective.ModelFile == null) SetText(row, column, LeaderOnly, "Solid Edge could not identify this model file.");
            else SetChoice(row, column, LeaderOnly, AllInstances, effective.AllInstances ? AllInstances : LeaderOnly, effective.ModelFile);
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

        private void AddView(Engine.ViewPlan view, List<Engine.Target> tags)
        {
            var row = grid.Rows[grid.Rows.Add()];
            row.Tag = view;
            row.Cells[0].Value = view.Description;
            row.Cells[0].Style.Padding = new Padding(12, 0, 0, 0);
            row.Cells[0].ToolTipText = view.Label + "  " + view.Model;
            for (int i = 0; i < tags.Count; i++)
                SetViewCell(row, i + 1, view, tags[i]);
        }

        private static void SetViewCell(DataGridViewRow row, int column, Engine.ViewPlan view, Engine.Target tag)
        {
            bool local = tag.Source == view;
            if (view.Available.Contains(tag))
            {
                if (!(row.Cells[column] is DataGridViewCheckBoxCell))
                    row.Cells[column] = new DataGridViewCheckBoxCell();
                if (row.Cells[column].Value == null) row.Cells[column].Value = false;
                row.Cells[column].ToolTipText = "Apply " + tag.Rule.Tag + " from " + tag.Label + " in this view.";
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
                            view.Selected.Add((Engine.Target)cell.OwningColumn.Tag);
                }
            }
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing && bold != null) bold.Dispose();
            if (disposing) foreach (Image picture in pictures) picture.Dispose();
        }
    }
}
