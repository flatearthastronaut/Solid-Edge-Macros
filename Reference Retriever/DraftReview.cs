using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Hammill.ReferenceRetriever
{
    // Keep the same checkbox state as the user inspects drawings and pages
    // through a large batch. Only one page of full-resolution bitmaps is held.
    internal sealed class DraftReview : Form
    {
        const int PageSize = 3;
        static readonly Color Ink = Color.FromArgb(29, 49, 71), Accent = Color.FromArgb(0, 98, 137),
                              Paper = Color.FromArgb(241, 245, 249), Muted = Color.FromArgb(73, 93, 113);
        readonly DraftBatch batch;
        readonly bool[] checks;
        readonly CancellationTokenSource stop = new CancellationTokenSource();
        readonly TableLayoutPanel cards = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 1 };
        readonly Button all = ButtonFor("Select all"), clear = ButtonFor("Clear"),
                        previous = ButtonFor("Previous"), next = ButtonFor("Next"),
                        copy = ButtonFor("Copy"), back = ButtonFor("Back");
        readonly Label count = LabelFor(""), position = LabelFor("");
        readonly ToolTip tips = new ToolTip { AutoPopDelay = 15000 };
        int first;
        internal string Destination { get; private set; }

        static Button ButtonFor(string text)
        {
            return new Button { Text = text, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(10, 4, 10, 4), FlatStyle = FlatStyle.Flat,
                ForeColor = Ink, BackColor = Color.White, FlatAppearance = { BorderSize = 1,
                    BorderColor = Color.FromArgb(198, 209, 221) } };
        }

        static Label LabelFor(string text)
        {
            return new Label { Text = text, UseMnemonic = false, AutoEllipsis = true,
                ForeColor = Muted, TextAlign = ContentAlignment.MiddleLeft, Dock = DockStyle.Fill };
        }

        static FlowLayoutPanel Actions(params Control[] buttons)
        {
            var bar = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, WrapContents = false };
            bar.Controls.AddRange(buttons);
            return bar;
        }

        internal DraftReview(DraftBatch batch)
        {
            this.batch = batch;
            checks = Enumerable.Repeat(true, batch.Sources.Count).ToArray();
            Text = "Reference Retriever · Preview drafts";
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;
            Font = new Font("Segoe UI", 10);
            ForeColor = Ink;
            BackColor = Paper;
            AutoScaleMode = AutoScaleMode.Dpi;
            MinimumSize = new Size(820, 470);
            ClientSize = new Size(checks.Length == 1 ? 940 : checks.Length == 2 ? 1100 : 1280, 620);
            Padding = new Padding(14, 12, 14, 10);

            var heading = LabelFor("Choose drafts to copy");
            heading.Font = new Font(Font.FontFamily, 16, FontStyle.Bold);
            heading.ForeColor = Ink;
            var top = new Panel { Dock = DockStyle.Top, Height = 48, Padding = new Padding(5, 0, 3, 0) };
            top.Controls.Add(heading);
            top.Controls.Add(Actions(all, clear));
            var hint = LabelFor("Click a drawing to enlarge the saved first sheet. Check the files you want to copy.");
            hint.Dock = DockStyle.Top;
            hint.Height = 34;
            hint.Padding = new Padding(7, 0, 0, 5);

            var bottom = new Panel { Dock = DockStyle.Bottom, Height = 54, Padding = new Padding(6, 8, 3, 0) };
            copy.BackColor = copy.FlatAppearance.BorderColor = Accent;
            copy.ForeColor = Color.White;
            copy.FlatAppearance.MouseOverBackColor = Color.FromArgb(0, 77, 111);
            count.ForeColor = Ink;
            count.Font = new Font(Font, FontStyle.Bold);
            position.AutoSize = true;
            position.Dock = DockStyle.None;
            position.Margin = new Padding(7, 11, 7, 0);
            previous.Visible = next.Visible = position.Visible = checks.Length > PageSize;
            bottom.Controls.Add(count);
            bottom.Controls.Add(Actions(previous, position, next, back, copy));
            cards.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            Controls.Add(cards);
            Controls.Add(bottom);
            if (batch.Notes.Count != 0)
            {
                var notes = new TextBox { ReadOnly = true, Multiline = true, ScrollBars = ScrollBars.Vertical,
                    Lines = batch.Notes.ToArray(), Dock = DockStyle.Bottom, Height = 54,
                    BackColor = Color.FromArgb(255, 250, 227), ForeColor = Ink };
                Controls.Add(notes);
            }
            Controls.Add(hint);
            Controls.Add(top);

            all.Click += (s,e) => SetAll(true);
            clear.Click += (s,e) => SetAll(false);
            previous.Click += (s,e) => LoadPage(first - PageSize);
            next.Click += (s,e) => LoadPage(first + PageSize);
            back.DialogResult = DialogResult.Cancel;
            CancelButton = back;
            copy.Click += (s,e) => ChooseFolder();
            Shown += (s,e) =>
            {
                Rectangle area = Screen.FromControl(this).WorkingArea;
                Size = new Size(Math.Min(Width, area.Width), Math.Min(Height, area.Height));
                CenterToParent();
                LoadPage(0);
            };
            FormClosing += (s,e) => stop.Cancel();
        }

        void SetAll(bool value)
        {
            for (int i = 0; i < checks.Length; i++) checks[i] = value;
            foreach (Control card in cards.Controls) ((CheckBox)card.Tag).Checked = value;
            UpdateCount();
        }

        void UpdateCount()
        {
            int n = checks.Count(x => x);
            count.Text = n + " of " + checks.Length + " selected" + (checks.Length > PageSize ? " across all pages" : "");
            copy.Text = n == 1 ? "Copy 1 draft to…" : "Copy " + n + " drafts to…";
            copy.Enabled = clear.Enabled = n > 0;
            all.Enabled = n < checks.Length;
        }

        void ChooseFolder()
        {
            int n = checks.Count(x => x);
            using (var picker = new FolderBrowserDialog { ShowNewFolderButton = true,
                Description = n == 1 ? "Select the destination for " + Path.GetFileName(batch.Sources[Array.IndexOf(checks, true)])
                    : "Select one destination for " + n + " selected drafts." })
            {
                // Cancelling the folder picker leaves the gallery exactly as it
                // was. No copying happens until both selections are confirmed.
                if (picker.ShowDialog(this) != DialogResult.OK) return;
                Destination = picker.SelectedPath;
                batch.KeepChecked(checks);
                DialogResult = DialogResult.OK;
            }
        }

        Sheet AddCard(int index)
        {
            string path = batch.Sources[index], name = Path.GetFileName(path), caption;
            if (!batch.Captions.TryGetValue(path, out caption)) caption = Path.GetDirectoryName(path);
            var check = new CheckBox { Text = name, UseMnemonic = false, AutoEllipsis = true,
                Dock = DockStyle.Top, Height = 46, Padding = new Padding(10, 0, 6, 0),
                Font = new Font(Font, FontStyle.Bold), Checked = checks[index], AccessibleName = name };
            var card = new Panel { Dock = DockStyle.Fill, Padding = new Padding(2), Margin = new Padding(6), Tag = check };
            var sheet = new Sheet { Dock = DockStyle.Fill, AccessibleName = "Enlarge " + name };
            var info = LabelFor(caption);
            info.Dock = DockStyle.Bottom;
            info.BackColor = Color.White;
            info.Height = 78;
            info.Padding = new Padding(10, 6, 10, 6);
            info.TextAlign = ContentAlignment.TopLeft;
            tips.SetToolTip(check, path);
            tips.SetToolTip(info, caption + Environment.NewLine + path);
            card.Controls.Add(sheet);
            card.Controls.Add(info);
            card.Controls.Add(check);
            EventHandler toggle = delegate
            {
                checks[index] = check.Checked;
                card.BackColor = check.Checked ? Accent : Color.FromArgb(210, 219, 228);
                check.ForeColor = check.Checked ? Accent : Muted;
                check.BackColor = check.Checked ? Color.FromArgb(225, 244, 252) : Color.White;
                UpdateCount();
            };
            check.CheckedChanged += toggle;
            toggle(null, EventArgs.Empty);
            sheet.Click += (s,e) => { if (sheet.Picture != null) Enlarge(sheet.Picture, check); };
            cards.Controls.Add(card, index - first, 0);
            return sheet;
        }

        async void LoadPage(int offset)
        {
            // Serialize reads so a large request cannot flood the file server.
            // Paging is enabled once the current page finishes. Closing the
            // dialog cancels subsequent reads and discards late completions.
            first = offset;
            int length = Math.Min(PageSize, checks.Length - first);
            previous.Enabled = next.Enabled = false;
            position.Text = (first + 1) + "–" + (first + length) + " of " + checks.Length;
            var token = stop.Token;
            var views = new Sheet[length];
            cards.SuspendLayout();
            tips.RemoveAll();
            while (cards.Controls.Count != 0) cards.Controls[0].Dispose();
            cards.ColumnStyles.Clear();
            cards.ColumnCount = length;
            for (int i = 0; i < length; i++)
            {
                cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / length));
                views[i] = AddCard(first + i);
            }
            cards.ResumeLayout();
            for (int i = 0; i < length; i++)
            {
                string path = batch.Sources[first + i];
                Bitmap image;
                try { image = await Task.Run(() => DraftPreview.Render(path, token), token); }
                catch (OperationCanceledException) { return; }
                catch (Exception ex)
                {
                    if (token.IsCancellationRequested) return;
                    views[i].Text = "Preview unavailable\r\nThe draft can still be selected.";
                    views[i].AccessibleName = "Preview unavailable for " + Path.GetFileName(path);
                    views[i].AccessibleRole = AccessibleRole.StaticText;
                    tips.SetToolTip(views[i], ex.Message);
                    views[i].Invalidate();
                    continue;
                }
                if (token.IsCancellationRequested) { image.Dispose(); return; }
                views[i].Picture = image;
                views[i].Text = "";
                views[i].Cursor = Cursors.Hand;
                views[i].Invalidate();
            }
            previous.Enabled = first > 0;
            next.Enabled = first + length < checks.Length;
        }

        // The card owns the full resolution bitmap. Preserve thin dimension
        // lines when reducing a complete sheet to a small comparison view.
        sealed class Sheet : Control
        {
            internal Bitmap Picture;
            internal Sheet()
            {
                DoubleBuffered = true;
                ResizeRedraw = true;
                BackColor = Color.White;
                ForeColor = Muted;
                Text = "Loading drawing…";
                AccessibleRole = AccessibleRole.PushButton;
            }
            protected override void OnKeyDown(KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) { e.Handled = true; OnClick(EventArgs.Empty); }
                else base.OnKeyDown(e);
            }
            protected override void OnPaint(PaintEventArgs e)
            {
                if (Picture == null)
                    TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, ForeColor,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
                else
                {
                    double s = Math.Min((Width - 16.0) / Picture.Width, (Height - 16.0) / Picture.Height);
                    if (s <= 0) return;
                    int w = (int)(Picture.Width * s), h = (int)(Picture.Height * s);
                    e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    e.Graphics.DrawImage(Picture, (Width - w) / 2, (Height - h) / 2, w, h);
                }
                if (Focused) ControlPaint.DrawFocusRectangle(e.Graphics, ClientRectangle);
            }
            protected override void Dispose(bool disposing)
            {
                if (disposing && Picture != null) { Picture.Dispose(); Picture = null; }
                base.Dispose(disposing);
            }
        }

        void Enlarge(Bitmap image, CheckBox original)
        {
            using (var large = new Form { Text = "Reference Retriever · " + original.Text, Font = Font,
                Icon = Icon, WindowState = FormWindowState.Maximized, MinimumSize = new Size(720, 420),
                StartPosition = FormStartPosition.CenterParent, BackColor = Paper, Padding = new Padding(8) })
            {
                var close = ButtonFor("Done");
                close.DialogResult = DialogResult.OK;
                large.CancelButton = close;
                var zoom = ButtonFor("Full size");
                var include = new CheckBox { Text = original.Text, UseMnemonic = false, Checked = original.Checked,
                    AutoEllipsis = true, Dock = DockStyle.Fill, ForeColor = Ink, Font = original.Font };
                include.CheckedChanged += (s,e) => original.Checked = include.Checked;
                var bar = new Panel { Dock = DockStyle.Top, Height = 50 };
                bar.Controls.Add(include);
                bar.Controls.Add(Actions(zoom, close));
                var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
                var picture = new PictureBox { Image = image, Dock = DockStyle.Fill, BackColor = Color.White,
                    Cursor = Cursors.Hand, SizeMode = PictureBoxSizeMode.Zoom };
                scroll.Controls.Add(picture);
                large.Controls.Add(scroll);
                large.Controls.Add(bar);
                // Center the full-resolution view near the dimension clicked.
                // Fit mode keeps the original aspect ratio after scrolling.
                Action<double,double> toggle = (x,y) =>
                {
                    bool expand = picture.Dock == DockStyle.Fill;
                    scroll.AutoScrollPosition = Point.Empty;
                    picture.Dock = expand ? DockStyle.None : DockStyle.Fill;
                    if (expand)
                    {
                        picture.Size = image.Size;
                        scroll.AutoScrollPosition = new Point(Math.Max(0,(int)(image.Width*x) - scroll.ClientSize.Width/2),
                            Math.Max(0,(int)(image.Height*y) - scroll.ClientSize.Height/2));
                    }
                    zoom.Text = expand ? "Fit sheet" : "Full size";
                };
                zoom.Click += (s,e) => toggle(0.5, 0.5);
                picture.MouseClick += (s,e) =>
                {
                    double scale = Math.Min((double)picture.Width / image.Width, (double)picture.Height / image.Height);
                    toggle(.5 + (e.X - picture.Width / 2.0)/(image.Width * scale),
                           .5 + (e.Y - picture.Height / 2.0)/(image.Height * scale));
                };
                large.ShowDialog(this);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                stop.Dispose();
                tips.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
