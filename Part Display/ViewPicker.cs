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
            var key = new TagKey(rules, r => ReadExample(folder, r.Tag), bold, ShowExample);
            var screen = Screen.FromControl(this).WorkingArea;

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new Padding(10) };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 0)); // column buttons
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 0)); // full tag key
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
            var actions = AddColumnButtons(layout);
            Action updateActions = delegate {
                for (int i = 0; i < tags.Count; i++)
                    actions.Controls[i].Enabled = views.Any(v => v.Available.Contains(tags[i]));
            };
            grid.CellValueChanged += delegate(object sender, DataGridViewCellEventArgs e) {
                if (!refreshing && e.ColumnIndex > 0 && (e.RowIndex == 1 || e.RowIndex == 2)) updateActions();
            };
            updateActions();

            var keyBox = new GroupBox { Text = "Tag key", Dock = DockStyle.Fill, Padding = new Padding(5, 2, 5, 3) };
            keyBox.Controls.Add(key);
            layout.Controls.Add(keyBox, 0, 3);

            var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = false,
                FlowDirection = FlowDirection.RightToLeft, Margin = new Padding(0, 4, 0, 0) };
            var apply = new Button { Name = "Apply", Text = "Apply", AutoSize = true, DialogResult = DialogResult.OK };
            var cancel = new Button { Name = "Cancel", Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
            buttons.Controls.AddRange(new Control[] { cancel, apply });
            layout.Controls.Add(buttons, 0, 4);
            AcceptButton = apply;
            CancelButton = cancel;

            int maxWidth = screen.Width - (Width - ClientSize.Width);
            int maxHeight = screen.Height - (Height - ClientSize.Height);
            int initialWidth = Math.Min(maxWidth, Math.Max(900, desiredWidth));
            int viewHeight = 170 + 25 * Math.Min(12, Math.Max(3, sheets.Count + views.Count));
            int keyFrame = keyBox.Font.Height + keyBox.Padding.Vertical + keyBox.Margin.Vertical;
            int nonKey = layout.Padding.Vertical + layout.GetControlFromPosition(0, 0).PreferredSize.Height + 12 +
                buttons.PreferredSize.Height + buttons.Margin.Vertical + (int)layout.RowStyles[2].Height;
            // Measure the key against the same width its docked panel receives.
            Func<int, int> keyWidth = w => Math.Max(1, w - layout.Padding.Horizontal - keyBox.Margin.Horizontal - keyBox.Padding.Horizontal);
            int budget = maxHeight - nonKey - viewHeight - keyFrame;
            int keyHeight = key.RequiredHeight(keyWidth(initialWidth), budget);
            if (keyHeight > budget && initialWidth < maxWidth)
            {
                initialWidth = maxWidth;
                keyHeight = key.RequiredHeight(keyWidth(initialWidth), budget);
            }
            Action fitKey = delegate {
                int width = keyWidth(ClientSize.Width);
                int height = key.RequiredHeight(width, Math.Max(1, ClientSize.Height - nonKey - 130 - keyFrame));
                layout.RowStyles[3].Height = height + keyFrame;
                // Keep enough space to read all descriptions when the window is resized.
                int minimum = nonKey + 110 + keyFrame + key.RequiredHeight(width, 1);
                var size = SizeFromClientSize(new Size(Math.Min(510, maxWidth), Math.Min(maxHeight, Math.Max(320, minimum))));
                if (MinimumSize != size) MinimumSize = size;
            };
            ClientSize = new Size(initialWidth, Math.Min(maxHeight, nonKey + viewHeight + keyHeight + keyFrame));
            ClientSizeChanged += delegate { fitKey(); };
            fitKey();
        }

        private Panel AddColumnButtons(TableLayoutPanel layout)
        {
            var strip = new Panel { Dock = DockStyle.Fill, Margin = new Padding(grid.Margin.Left, 0, grid.Margin.Right, 0) };
            var clip = new Panel();
            strip.Controls.Add(clip);
            layout.Controls.Add(strip, 0, 2);
            int height = 0;
            foreach (DataGridViewColumn column in grid.Columns.Cast<DataGridViewColumn>().Skip(1))
            {
                var pair = new FlowLayoutPanel { WrapContents = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
                foreach (bool select in new[] { true, false })
                {
                    string caption = select ? "Select all" : "Clear";
                    var button = new Button { Name = (select ? "SelectAll" : "Clear") + column.Index,
                        Text = caption, AccessibleName = caption + " " + column.HeaderText, AutoSize = true,
                        AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = new Padding(2, 1, 2, 1) };
                    button.Click += delegate { CheckColumn(column.Index, select); };
                    pair.Controls.Add(button);
                }
                clip.Controls.Add(pair);
                height = Math.Max(height, pair.PreferredSize.Height + 2);
                column.MinimumWidth = Math.Max(column.MinimumWidth, pair.PreferredSize.Width + 4);
            }
            layout.RowStyles[2].Height = height;
            // Mirror the grid's horizontal scroll while clipping controls beneath
            // the frozen view-name column. Vertical scrolling leaves the buttons in place.
            Action align = delegate {
                int left = grid.Columns[0].Width + 1;
                clip.SetBounds(left, 0, Math.Max(0, strip.ClientSize.Width - left - 1), strip.ClientSize.Height);
                int x = -grid.HorizontalScrollingOffset;
                for (int c = 1; c < grid.Columns.Count; c++)
                {
                    var pair = clip.Controls[c - 1];
                    int width = grid.Columns[c].Width;
                    pair.Location = new Point(x + (width - pair.Width) / 2, 0);
                    x += width;
                }
            };
            strip.Resize += delegate { align(); };
            grid.ColumnWidthChanged += delegate { align(); };
            grid.Scroll += delegate { align(); };
            align();
            return clip;
        }

        private void ShowExample(string tag, Image image)
        {
            var screen = Screen.FromControl(this).WorkingArea;
            using (var preview = new Form { Text = tag + " example", Icon = Icon,
                StartPosition = FormStartPosition.CenterParent, MinimizeBox = false,
                ClientSize = new Size(Math.Min(Math.Max(260, image.Width), screen.Width - 80),
                    Math.Min(Math.Max(240, image.Height), screen.Height - 80)) })
            {
                preview.Controls.Add(new PictureBox { Image = image, SizeMode = PictureBoxSizeMode.Zoom, Dock = DockStyle.Fill });
                preview.ShowDialog(this);
            }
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

        private void CheckColumn(int column, bool check)
        {
            grid.EndEdit();
            foreach (DataGridViewRow row in grid.Rows)
                if (row.Tag is Engine.ViewPlan && row.Cells[column] is DataGridViewCheckBoxCell)
                    row.Cells[column].Value = check;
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
