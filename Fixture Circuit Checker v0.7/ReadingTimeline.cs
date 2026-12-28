using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace FixtureChecker
{
    internal enum ScanStage { Components, Features, Faces, Hardware, Circuits, Passages }

    // An immutable snapshot is the only progress data exchanged across STAs.
    // Counts are relative to the current collection. A percentage for the
    // whole job would obscure how much time individual CAD calls can take.
    internal sealed class ScanProgress
    {
        public readonly ScanStage Stage;
        public string Part;
        public readonly int Completed, Total;

        public ScanProgress(ScanStage stage, int completed, int total)
        {
            Stage = stage;
            Completed = completed;
            Total = total;
        }
    }

    internal sealed class ReadingTimeline : Control
    {
        private static readonly string[] Stages = { "Components", "Features", "Faces", "Hardware", "Circuits", "Clearances" };
        private static readonly Color Teal = Color.FromArgb(0, 100, 104);
        private static readonly Color Muted = Color.FromArgb(80, 102, 114);
        private readonly Stopwatch clock = new Stopwatch();
        private readonly Timer refresh = new Timer { Interval = 100 };
        private volatile ScanProgress current;
        private string file;
        private bool stopping;
        public bool IncludeHardware { get; set; }

        public ReadingTimeline()
        {
            Name = "ReadingTimeline";
            AccessibleRole = AccessibleRole.ProgressBar;
            DoubleBuffered = ResizeRedraw = true;
            Dock = DockStyle.Fill;
            Visible = false;
            refresh.Tick += delegate { Invalidate(); };
        }

        public void Start(string selection)
        {
            current = null;
            file = selection;
            stopping = false;
            clock.Restart();
            Visible = true;
            refresh.Start();
        }

        // The worker only replaces this reference. The UI samples the latest
        // counts ten times per second, even on files with thousands of faces.
        public void Report(ScanProgress progress) { current = progress; }

        public void Cancelling()
        {
            stopping = true;
            Invalidate();
        }

        public void Finish()
        {
            refresh.Stop();
            clock.Stop();
            Visible = false;
            current = null;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) refresh.Dispose();
            base.Dispose(disposing);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var update = current;
            int active = update == null ? (file == null ? 0 : 1) : (int)update.Stage;
            string heading = stopping ? "Cancelling" :
                active == (int)ScanStage.Circuits ? "Tracing circuits" : active == (int)ScanStage.Passages ? "Checking clearances" : "Reading file";
            string count = update == null ? "Connecting..." : update.Completed + " of " + update.Total;
            AccessibleName = heading + ", " + Stages[active] + ", " + count;
            var elapsed = clock.Elapsed;
            var g = e.Graphics;
            int unit = Font.Height;
            int width = Math.Min(Width - 8, 36 * unit);
            int height = Math.Min(Height - 4, 9 * unit);
            if (width < 1 || height < 1) return;
            bool compact = height < 8 * unit;
            var card = new Rectangle((Width - width) / 2, (Height - height) / 2, width, height);
            using (var background = new SolidBrush(Color.FromArgb(244, 249, 250)))
                g.FillRectangle(background, card);
            using (var outline = new Pen(Color.FromArgb(205, 222, 226)))
                g.DrawRectangle(outline, card);
            int x = card.Left + unit, y = card.Top + (compact ? 0 : unit * 3 / 4);
            int inner = width - 2 * unit;
            var align = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;
            using (var title = new Font(Font.FontFamily, Font.SizeInPoints * 1.45f, FontStyle.Bold))
            using (var bold = new Font(Font, FontStyle.Bold))
            using (var track = new SolidBrush(Color.FromArgb(211, 225, 228)))
            using (var fill = new SolidBrush(Teal))
            {
                var line = new Rectangle(x, y, inner, unit * 2);
                TextRenderer.DrawText(g, heading, title, line, Teal, align);
                string time = string.Format("{0:00}:{1:00} elapsed", (int)elapsed.TotalMinutes, elapsed.Seconds);
                TextRenderer.DrawText(g, time, Font, line, Muted, align | TextFormatFlags.Right);
                if (!compact)
                    TextRenderer.DrawText(g, (update == null ? null : update.Part) ?? file ?? "Active Solid Edge document", Font,
                        new Rectangle(x, line.Bottom, inner, unit + 2), Muted, align);

                // Loading lists components. Inspection uses the remaining stages
                // in sequence, with progress tied to each collection's size.
                int columns = file == null || active==0 ? 1 : Stages.Length - 1, gap = unit / 2;
                if (!IncludeHardware && columns>1) --columns;
                int step = (inner + gap) / columns;
                int top = card.Top + (compact ? 2 * unit : 9 * unit / 2);
                for (int i = 0; i < columns; ++i)
                {
                    int stage = columns==1 ? 0 : i + 1;
                    if (!IncludeHardware && stage>=(int)ScanStage.Hardware) ++stage;
                    int left = x + i * step, length = step - gap;
                    int bar = Math.Max(5, unit / 2);
                    g.FillRectangle(track, left, top, length, bar);
                    if (stage < active) g.FillRectangle(fill, left, top, length, bar);
                    else if (stage == active && update != null && update.Total > 0)
                        g.FillRectangle(fill, left, top, (int)(length * (double)update.Completed / update.Total), bar);
                    else if (stage == active && update == null && !stopping)
                    {
                        // No collection size is available during the first COM call.
                        int offset = (int)((length * .4) * (1 - Math.Cos(elapsed.TotalSeconds * 4)));
                        g.FillRectangle(fill, left + offset, top, length / 5, bar);
                    }
                    int baseline = top + bar + (compact ? 1 : unit / 2);
                    var label = new Rectangle(left, baseline, length, unit + 2);
                    TextRenderer.DrawText(g, Stages[stage], bold, label, stage == active ? Teal : ForeColor, align);
                    label.Y += unit + 1;
                    TextRenderer.DrawText(g, stage < active ? "Complete" : stage == active ? count : "Waiting",
                        Font, label, stage == active ? Teal : Muted, align);
                }
            }
        }
    }
}
