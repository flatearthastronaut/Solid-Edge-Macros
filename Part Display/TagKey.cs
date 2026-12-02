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
                int inset = Math.Max(4, Font.Height / 2);
                int textWidth = Math.Max(1, width - 2 * inset - (picture == null ? 0 : thumbnail + inset));
                int titleHeight = title.GetPreferredSize(new Size(textWidth, 0)).Height;
                int descriptionHeight = description.GetPreferredSize(new Size(textWidth, 0)).Height;
                int textHeight = titleHeight + 2 + descriptionHeight;
                int contentHeight = Math.Max(textHeight, picture == null ? 0 : thumbnail);
                if (arrange)
                {
                    int top = (Height - textHeight) / 2;
                    title.SetBounds(inset, top, textWidth, titleHeight);
                    description.SetBounds(inset, top + titleHeight + 2, textWidth, descriptionHeight);
                    if (picture != null) picture.SetBounds(width - inset - thumbnail, (Height - thumbnail) / 2, thumbnail, thumbnail);
                }
                return contentHeight + 2 * inset;
            }
        }

        private sealed class Arrangement
        {
            internal int Columns, Thumbnail, Height;
            internal int[] Rows;
        }

        internal TagKey(IEnumerable<DisplayRule> rules, Func<DisplayRule, Image> example, Font bold, Action<string, Image> preview)
        {
            Name = "TagKey";
            AccessibleName = "Tag descriptions";
            BackColor = SystemColors.Window;
            Dock = DockStyle.Fill;
            SuspendLayout();
            foreach (var rule in rules) Controls.Add(new Entry(rule, example(rule), bold, preview));
            ResumeLayout(false);
        }

        private Arrangement Fit(int width, int budget)
        {
            // First try full-size thumbnails. On smaller screens, reflow the
            // entries and reduce only the thumbnails, leaving the font intact.
            int columns = Math.Min(Controls.Count, Math.Max(1, width / (Font.Height * 14)));
            Arrangement best = null;
            for (int scale = 6; scale >= 2; scale--)
            {
                for (int count = 1; count <= columns; count++)
                {
                    int thumbnail = scale * Font.Height;
                    int[] rows = new int[(Controls.Count + count - 1) / count];
                    for (int i = 0; i < Controls.Count; i++)
                    {
                        int required = ((Entry)Controls[i]).Measure(width / count, thumbnail, false);
                        rows[i / count] = Math.Max(rows[i / count], required);
                    }
                    int height = rows.Sum();
                    if (best == null || height < best.Height)
                        best = new Arrangement { Columns = count, Rows = rows, Thumbnail = thumbnail, Height = height };
                }
                if (best == null || best.Height <= budget) break;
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
            int top = 0;
            for (int i = 0; i < Controls.Count; i++)
            {
                int col = i % plan.Columns, row = i / plan.Columns;
                if (i > 0 && col == 0) top += plan.Rows[row - 1];
                int left = col * ClientSize.Width / plan.Columns;
                int width = (col + 1) * ClientSize.Width / plan.Columns - left;
                var entry = (Entry)Controls[i];
                entry.SetBounds(left, top, width, plan.Rows[row]);
                entry.Measure(width, plan.Thumbnail, true);
            }
        }
    }
}
