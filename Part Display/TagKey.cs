using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace PartDisplay
{
    // Lay out complete entries in workbook order. Measuring the wrapped labels
    // before reserving space keeps the last entry visible as pictures are added.
    internal sealed class TagKey : Panel
    {
        private readonly Font descriptionFont, tagFont;

        private sealed class Entry : Panel
        {
            private readonly Label title, description;
            private readonly PictureBox picture;

            internal Entry(DisplayRule rule, Image image, Font bold, Action<string, Image> preview)
            {
                Name = rule.Tag;
                title = new Label { Name = "Tag", Text = rule.Tag, Font = bold, UseMnemonic = false };
                description = new Label { Name = "Description", Text = rule.KeyText, UseMnemonic = false };
                Controls.AddRange(new Control[] { title, description });
                if (image == null) return;
                picture = new PictureBox { Name = "Example", AccessibleName = rule.Tag + " example",
                    Image = image, SizeMode = PictureBoxSizeMode.Zoom, Cursor = Cursors.Hand };
                picture.Click += delegate { preview(rule.Tag, image); };
                Controls.Add(picture);
            }

            internal int Measure(int width, int thumbnail, bool arrange)
            {
                // Keep the wider picture area of the approved grid. Narrow cells
                // give priority to wrapped text while preserving the image ratio.
                int inset = Math.Max(4, thumbnail / 8);
                int pictureWidth = Math.Min(thumbnail * 27 / 20, width * 2 / 5);
                int textWidth = Math.Max(1, width - 2 * inset - (picture == null ? 0 : pictureWidth + inset));
                int titleHeight = title.GetPreferredSize(new Size(textWidth, 0)).Height;
                // For dense workbooks a small example can share the title line,
                // leaving the whole cell width for the description underneath.
                bool besideTitle = thumbnail <= titleHeight;
                int descriptionWidth = besideTitle ? Math.Max(1, width - 2 * inset) : textWidth;
                int descriptionHeight = description.GetPreferredSize(new Size(descriptionWidth, 0)).Height;
                int gap = Math.Max(2, inset / 2);
                int textHeight = titleHeight + gap + descriptionHeight;
                int contentHeight = Math.Max(textHeight, picture == null ? 0 : thumbnail);
                if (arrange)
                {
                    int top = Math.Min(inset * 3 / 2, (Height - textHeight) / 2);
                    title.SetBounds(inset, top, textWidth, titleHeight);
                    description.SetBounds(inset, top + titleHeight + gap, descriptionWidth, descriptionHeight);
                    if (picture != null)
                        picture.SetBounds(width - inset - pictureWidth, besideTitle ? top : (Height - thumbnail) / 2, pictureWidth, thumbnail);
                }
                return contentHeight + 2 * inset;
            }
        }

        private sealed class Arrangement
        {
            internal int Columns, Thumbnail, Height;
            internal int[] Rows;
        }

        internal TagKey(IEnumerable<DisplayRule> rules, Func<DisplayRule, Image> example, Font menuFont, Action<string, Image> preview)
        {
            Name = "TagKey";
            AccessibleName = "Tag descriptions";
            BackColor = SystemColors.Window;
            Dock = DockStyle.Fill;
            DoubleBuffered = true;
            descriptionFont = new Font(menuFont.FontFamily, Math.Max(menuFont.SizeInPoints, 11.25f));
            tagFont = new Font(menuFont.FontFamily, descriptionFont.SizeInPoints * 1.2f, FontStyle.Bold);
            Font = descriptionFont;
            SuspendLayout();
            foreach (var rule in rules) Controls.Add(new Entry(rule, example(rule), tagFont, preview));
            ResumeLayout(false);
        }

        private Arrangement Fit(int width, int budget)
        {
            // Four workbook entries always form two rows of two, even on a wide
            // monitor. Larger workbooks can use extra columns to keep the full key visible.
            int preferred = Math.Min(2, Controls.Count);
            if (preferred == 0) return null;
            int columns = Controls.Count <= 4 ? preferred :
                Math.Min(Controls.Count, Math.Max(preferred, width / (Font.Height * 8)));
            Arrangement best = null;
            for (int scale = 6; scale >= 1; scale--)
            {
                for (int count = preferred; count <= columns; count++)
                {
                    int thumbnail = scale * Font.Height;
                    int[] rows = new int[(Controls.Count + count - 1) / count];
                    for (int i = 0; i < Controls.Count; i++)
                    {
                        int required = ((Entry)Controls[i]).Measure((width - count - 1) / count, thumbnail, false);
                        rows[i / count] = Math.Max(rows[i / count], required);
                    }
                    // One pixel around the outside and one shared pixel between cells.
                    int height = rows.Sum() + rows.Length + 1;
                    if (best == null || height < best.Height)
                        best = new Arrangement { Columns = count, Rows = rows, Thumbnail = thumbnail, Height = height };
                    if (best.Height <= budget) return best;
                }
            }
            return best;
        }

        internal int RequiredHeight(int width, int budget)
        {
            var arrangement = Fit(width, budget);
            return arrangement == null ? 0 : arrangement.Height;
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (ClientSize.Width <= 0) return;
            var plan = Fit(ClientSize.Width, ClientSize.Height);
            if (plan == null) return;
            int top = 1;
            int usableWidth = Math.Max(0, ClientSize.Width - plan.Columns - 1);
            for (int i = 0; i < Controls.Count; i++)
            {
                int col = i % plan.Columns, row = i / plan.Columns;
                if (i > 0 && col == 0) top += plan.Rows[row - 1] + 1;
                int left = col * usableWidth / plan.Columns;
                int width = (col + 1) * usableWidth / plan.Columns - left;
                var entry = (Entry)Controls[i];
                entry.SetBounds(1 + col + left, top, width, plan.Rows[row]);
                entry.Measure(width, plan.Thumbnail, true);
            }
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            foreach (Control entry in Controls)
                e.Graphics.DrawRectangle(SystemPens.ControlDark, entry.Left - 1, entry.Top - 1, entry.Width + 1, entry.Height + 1);
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing)
            {
                descriptionFont.Dispose();
                tagFont.Dispose();
            }
        }
    }
}
