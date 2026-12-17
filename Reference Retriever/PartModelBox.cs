using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

namespace Hammill.ReferenceRetriever
{
    // A single Explorer file reference. Dragging and browsing only select a
    // path. Leave the saved model in its job folder and never ask for a move.
    internal sealed class PartModelBox : TableLayoutPanel
    {
        static readonly Color Accent = Color.FromArgb(0, 98, 137);
        readonly Label title = Line(Accent), location = Line(Color.FromArgb(73, 93, 113));
        readonly Button choose = ActionButton("Browse…"), remove = ActionButton("Remove");
        bool dragging;
        internal string FilePath { get; private set; }
        internal event EventHandler ModelChanged;

        static Label Line(Color color)
        {
            return new Label { Dock = DockStyle.Fill, AutoEllipsis = true, UseMnemonic = false,
                TextAlign = ContentAlignment.MiddleLeft, ForeColor = color, Margin = Padding.Empty };
        }

        static Button ActionButton(string text)
        {
            return new Button { Text = text, AutoSize = true, Anchor = AnchorStyles.None,
                BackColor = Color.White, ForeColor = Accent, Padding = new Padding(7, 2, 7, 2),
                FlatStyle = FlatStyle.Flat, FlatAppearance = { BorderColor = Color.FromArgb(180, 201, 216) } };
        }

        internal PartModelBox()
        {
            Dock = DockStyle.Fill;
            DoubleBuffered = true;
            AllowDrop = true;
            AccessibleName = "Optional Solid Edge part model";
            Padding = new Padding(13, 7, 9, 7);
            ColumnCount = 3;
            RowCount = 2;
            ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            RowStyles.Add(new RowStyle(SizeType.Percent, 50));
            RowStyles.Add(new RowStyle(SizeType.Percent, 50));
            Controls.Add(title, 0, 0);
            Controls.Add(location, 0, 1);
            Controls.Add(choose, 1, 0);
            Controls.Add(remove, 2, 0);
            SetRowSpan(choose, 2);
            SetRowSpan(remove, 2);
            choose.AccessibleName = "Browse for a part model";
            choose.Click += (s,e) =>
            {
                using (var dialog = new OpenFileDialog { Title = "Choose a Solid Edge part to compare",
                    Filter = "Solid Edge part (*.par)|*.par", RestoreDirectory = true })
                {
                    if (dialog.ShowDialog(FindForm()) == DialogResult.OK) SelectModel(dialog.FileName);
                }
            };
            remove.Click += (s,e) => SelectModel(null);
            DragEnter += (s,e) =>
            {
                e.Effect = DropEffect(e);
                dragging = e.Effect != DragDropEffects.None;
                Display();
                if (!dragging) title.Text = "Drop one Solid Edge part (.par) at a time";
            };
            DragLeave += (s,e) => { dragging = false; Display(); };
            DragDrop += (s,e) =>
            {
                dragging = false;
                e.Effect = DropEffect(e);
                if (e.Effect == DragDropEffects.None) Display();
                else SelectModel(((string[])e.Data.GetData(DataFormats.FileDrop))[0]);
            };
            Display();
        }

        // Check only the shell's file list during drag. A network access check
        // here could freeze Explorer while the pointer crosses the window.
        DragDropEffects DropEffect(DragEventArgs e)
        {
            if (!Enabled || !e.Data.GetDataPresent(DataFormats.FileDrop)) return DragDropEffects.None;
            var paths = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (paths == null || paths.Length != 1 ||
                !String.Equals(Path.GetExtension(paths[0]), ".par", StringComparison.OrdinalIgnoreCase))
                return DragDropEffects.None;
            return e.AllowedEffect & DragDropEffects.Copy;
        }

        void SelectModel(string path)
        {
            FilePath = path;
            Display();
            if (ModelChanged != null) ModelChanged(this, EventArgs.Empty);
        }

        void Display()
        {
            BackColor = dragging ? Color.FromArgb(216, 241, 249) : Color.FromArgb(241, 248, 252);
            title.Text = dragging ? "Release to use this part" :
                FilePath == null ? "Drop a Solid Edge part (.par) here   ·   Optional" : Path.GetFileName(FilePath);
            location.Text = FilePath ?? "Describe the part below. Codex will compare its features with existing drawings.";
            remove.Visible = FilePath != null;
            choose.Text = FilePath == null ? "Browse…" : "Replace…";
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var border = new Pen(dragging ? Accent : Color.FromArgb(117, 163, 184)))
            {
                if (!dragging && FilePath == null) border.DashStyle = DashStyle.Dash;
                e.Graphics.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
            }
        }
    }
}
