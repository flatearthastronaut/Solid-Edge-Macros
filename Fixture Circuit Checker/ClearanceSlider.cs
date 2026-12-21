using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Hammill.Automation;

namespace FixtureChecker
{
    internal sealed partial class CheckerWindow
    {
        private readonly TrackBar slider = new TrackBar {
            Name = "Cutoff", AccessibleName = "Highlight clearance below, in thousandths of an inch",
            Minimum = 0, Maximum = ClearanceResults.Maximum, TickFrequency = 25,
            SmallChange = 1, LargeChange = 25, Dock = DockStyle.Fill,
            BackColor = Color.White, Enabled = false
        };
        private readonly Button highlight = MakeButton("Highlight all");
        private readonly Label cutoff = MakeLabel("");
        private readonly Timer sliderTimer = new Timer { Interval = 75 };
        private SolidEdgeSource.AllHighlights highlights;
        private ClearanceResults cached;
        private bool usingSlider, resetting;

        private Control SliderRow()
        {
            var bar = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Top, ColumnCount = 5,
                RowCount = 1, Margin = new Padding(0, 6, 0, 0) };
            for (int i = 0; i < 5; ++i)
                bar.ColumnStyles.Add(i == 3 ? new ColumnStyle(SizeType.Percent, 100) : new ColumnStyle(SizeType.AutoSize));
            highlight.Name = "HighlightAll";
            highlight.Enabled = false;
            cutoff.Name = "CutoffLabel";
            cutoff.Font = new Font(Font, FontStyle.Bold);
            cutoff.ForeColor = Color.FromArgb(153, 23, 109);
            cutoff.Margin = new Padding(9, 10, 20, 0);
            bar.Controls.Add(highlight, 0, 0);
            bar.Controls.Add(cutoff, 1, 0);
            bar.Controls.Add(MakeLabel("0.000"), 2, 0);
            bar.Controls.Add(slider, 3, 0);
            bar.Controls.Add(MakeLabel((slider.Maximum / 1000.0).ToString("0.000")), 4, 0);

            // Update the numeric label immediately. Coalesce native trackbar
            // events so only the newest position is sent to Solid Edge at each
            // tick, even when dragging continuously across many increments.
            slider.ValueChanged += delegate {
                cutoff.Text = "Below " + (slider.Value / 1000.0).ToString("0.000") + " in";
                if (!resetting && cached != null) sliderTimer.Start();
            };
            sliderTimer.Tick += delegate { HighlightBelow(); };
            highlight.Click += delegate { HighlightBelow(); };
            return bar;
        }

        private void ResetSlider()
        {
            resetting = true;
            sliderTimer.Stop();
            slider.Value = ClearanceResults.Initial;
            resetting = false;
        }

        private void RestoreResults()
        {
            ClearPreview(true);
            if (usingSlider && cached != null) ShowRows(cached.Configured());
            usingSlider = false;
            grid.ClearSelection();
            status.Text = summary;
        }

        private void ReleaseHighlights()
        {
            if (highlights != null) highlights.Dispose();
            highlights = null;
        }

        private void HighlightBelow()
        {
            sliderTimer.Stop();
            if (cached == null || location == null || busy || closing) return;
            var rows = cached.Below(slider.Value);
            try
            {
                // A row inspection zooms locally. Return from it before showing
                // all bores, preserving any manual camera adjustment.
                if (preview != null) ClearPreview(false);
                using (new OleMessageFilter())
                {
                    if (highlights == null) highlights = new SolidEdgeSource.AllHighlights(location);
                    highlights.Show(ClearanceResults.Members(rows));
                }
                usingSlider = true;
                restore.Enabled = true;
                ShowRows(rows);
                int count = rows.Count(r => r.Gap.HasValue);
                status.Text = string.Format("{0} measured {1} highlighted in magenta   /   {2} contacts included   /   {3} unmeasured",
                    count, count == 1 ? "pair" : "pairs", rows.Count(r => r.Gap == 0), rows.Count - count);
            }
            catch (Exception ex)
            {
                RestoreResults();
                status.Text = "Could not highlight these holes. " + ex.Message;
            }
        }
    }
}
