using System;
using System.Collections.Generic;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using Hammill.Automation;

namespace FixtureChecker
{
    internal static class Tests
    {
        [STAThread]
        static int Main(string[] args)
        {
            try
            {
                RuleTests.Run();
                CheckProgress();
                CheckTopology();
                SliderTests.Run();
                PreviewTests.Geometry();
                Console.WriteLine("PASS circuit exclusions, slider range, targets, distance checks and cancellation.");
                if (args.Contains("-Live")) CheckLive();
                if (args.Contains("-Window") || args.Contains("-WindowLive") || args.Contains("-Inspect"))
                    CheckWindow(args.Contains("-WindowLive") || args.Contains("-Inspect"), args.Contains("-Inspect"));
                return 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        }

        static Surface Example(int id, string color, int kind, double x, params int[] edges)
        {
            return new Surface { Id = id, Color = color, Kind = kind, Origin = new[] { x, 0, 0 },
                Axis = new[] { 0.0, 0, 1 }, Radius = .125, Edges = edges, Feature = "Drill",
                Low = new[] { x - .125, -.125, 0 }, High = new[] { x + .125, .125, 1 } };
        }

        static void CheckProgress()
        {
            var surfaces = new List<Surface> {
                Example(1, "Blue", 10, 0, 1, 2), Example(2, "Red", 10, .35, 3, 4),
                Example(3, null, 10, .70, 5, 6)
            };
            var updates = new List<ScanProgress>();
            int calls = 0;
            Scan.Run(surfaces, new Targets(), (a, b) => {
                // No incoming measurement can be counted as complete.
                if (updates.Last().Completed != calls++) throw new Exception("Premature progress update.");
                return .1;
            }, () => false, updates.Add);
            if (calls != 2 || updates.Any(p => p.Stage != ScanStage.Passages || p.Total != 2) ||
                !updates.Select(p => p.Completed).SequenceEqual(new[] { 0, 1, 2 }))
                throw new Exception("Progress must count complete passages, excluding other holes.");
            Console.WriteLine("PASS passage progress and completion counts.");
        }

        static void CheckTopology()
        {
            // Coaxial step through an unpainted annular floor and entrance cone.
            var floor = Example(2, null, 6, 0, 2, 3);
            floor.Low[2] = floor.High[2] = 0;
            var cone = Example(3, null, 7, 0, 3, 4);
            cone.High[2] = .02;
            var faces = new List<Surface> { Example(1, "Red", 10, 0, 1, 2), floor, cone,
                Example(4, null, 10, 0, 4, 5), Example(5, null, 10, .35, 6, 7) };
            var rows = Scan.Run(faces, new Targets(), (a,b) => a == 4 ? .12 : .2, () => false, s => {});
            if (rows.Count != 1 || rows[0].Gap != .12 || rows[0].First.Id != 4)
                throw new Exception("A stepped bore must give a single closest pair.");
            // Count comparisons with a nearby uncolored hole so this test
            // still verifies fragment grouping when same-circuit pairs are skipped.
            var split = new List<Surface> { Example(1, "Red", 10, 0, 1, 2), Example(2, "Red", 10, 0, 3, 4),
                Example(3, "Red", 10, .12, 2, 3), Example(4, null, 10, -.40, 5, 6) };
            if (Scan.Run(split, new Targets(), (a,b) => .15, () => false, s => {}).Count != 1)
                throw new Exception("A split passage must produce just one result against a nearby hole.");
            split.RemoveAt(2);
            if (Scan.Run(split, new Targets(), (a,b) => .15, () => false, s => {}).Count != 2)
                throw new Exception("Opposing blind bores must each be checked against a nearby hole.");
        }

        static void WaitForIdle(Button load, Action tick = null)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (!load.Enabled)
            {
                if (clock.Elapsed.TotalSeconds > 180) throw new TimeoutException("Solid Edge did not finish the test.");
                Application.DoEvents();
                if (tick != null) tick();
                System.Threading.Thread.Sleep(50);
            }
        }

        static void CheckWindow(bool live, bool inspect)
        {
            Application.EnableVisualStyles();
            using (var window = new CheckerWindow())
            {
                window.Show();
                var passages = (TextBox)window.Controls.Find("Passages", true).Single();
                var holes = (TextBox)window.Controls.Find("Holes", true).Single();
                var grid = (DataGridView)window.Controls.Find("Results", true).Single();
                var reset = (Button)window.Controls.Find("Reset", true).Single();
                var slider = (TrackBar)window.Controls.Find("Cutoff", true).Single();
                if (slider.Enabled || slider.Value != 250 || slider.Minimum != 0 || slider.Maximum != 500)
                    throw new Exception("Unexpected slider defaults.");
                slider.Value = 320;
                string initial = Targets.DefaultInches.ToString("0.000");
                if (passages.Text != initial || holes.Text != initial) throw new Exception("Incorrect initial controls.");
                grid.Rows.Add("Review", .12, .25, "Red", "Drill", "Blue", "Other");
                passages.Text = ".1";
                if (grid.Rows.Count != 0 || holes.Text != initial) throw new Exception("Stale or coupled clearance fields.");
                holes.Text = ".1875";
                reset.PerformClick();
                if (passages.Text != initial || holes.Text != initial || slider.Value != 250) throw new Exception("Reset failed.");
                if (live)
                {
                    var load = (Button)window.Controls.Find("LoadParts", true).Single();
                    var check = (Button)window.Controls.Find("Check", true).Single();
                    var status = (Label)window.Controls.Find("Status", true).Single();
                    var timeline = (ReadingTimeline)window.Controls.Find("ReadingTimeline", true).Single();
                    var cancel = (Button)window.Controls.Find("Cancel", true).Single();
                    load.PerformClick();
                    if (!timeline.Visible || grid.Visible) throw new Exception("Missing file progress.");
                    WaitForIdle(load);
                    if (!check.Enabled || timeline.Visible || !grid.Visible) throw new Exception(status.Text);
                    check.PerformClick();
                    if (!timeline.Visible || !cancel.Enabled) throw new Exception("Missing scan progress or cancel.");
                    cancel.PerformClick();
                    WaitForIdle(load);
                    if (timeline.Visible || !grid.Visible || grid.Rows.Count != 0 || !status.Text.StartsWith("Cancelled"))
                        throw new Exception("Cancellation did not restore an empty results area.");
                    check.PerformClick();
                    bool captured = false;
                    WaitForIdle(load, delegate {
                        if (captured || !timeline.Visible || !(timeline.AccessibleName ?? "").Contains("Faces,")) return;
                        using (var bmp = new Bitmap(window.Width, window.Height))
                        {
                            window.DrawToBitmap(bmp, new Rectangle(Point.Empty, window.Size));
                            bmp.Save(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "reading.png"));
                        }
                        captured = true;
                    });
                    if (timeline.Visible || !grid.Visible) throw new Exception("Progress left open on completion.");
                    Console.WriteLine(status.Text);
                    if (grid.Rows.Count == 0 && !status.Text.StartsWith("No contacts")) throw new Exception(status.Text);
                    if (inspect) PreviewTests.Inspect(window, grid, status);
                }
                Application.DoEvents();
                using (var bmp = new Bitmap(window.Width, window.Height))
                {
                    window.DrawToBitmap(bmp, new Rectangle(Point.Empty, window.Size));
                    bmp.Save(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "window.png"));
                }
                window.Close();
            }
            Console.WriteLine("PASS window defaults, edits, invalidation and reset.");
        }

        // This test only reads the current selection from an open Solid Edge
        // document. It never opens or activates a file to satisfy a test.
        static void CheckLive()
        {
            using (new OleMessageFilter())
            {
                string name = SolidEdgeSource.ListParts().First();
                Console.WriteLine("Testing " + name);
                using (var source = new SolidEdgeSource(name))
                {
                    var faces = source.Read(() => false, s => { });
                    Console.WriteLine("{0} faces, {1} cylinders", faces.Count, faces.Count(f => f.Kind == 10));
                    var distances = new Dictionary<Tuple<int,int>,double>();
                    var rows = Scan.Run(faces, new Targets(), (a,b) => distances[Tuple.Create(a,b)] = source.Distance(a,b),
                        () => false, s => { });
                    source.VerifyCurrent();
                    foreach (var r in rows)
                        Console.WriteLine("{0} {1:F6}  {2} {3} / {4} {5} {6}", r.Status, r.Gap, r.Circuit, r.First.Caption, r.Other, r.Second.Caption, r.Reason);
                    if (rows.Any(r => !r.Gap.HasValue)) throw new Exception("An exact measurement failed.");
                    if (rows.Any(r => r.Circuit == r.Other)) throw new Exception("A same-circuit pair was reported.");
                    foreach (var setting in new[] {new Targets(.125, .25), new Targets(.25, .125)})
                    {
                        var adjusted = Scan.Run(faces, setting, (a,b) => distances[Tuple.Create(a,b)], () => false, s => {});
                        int expected = rows.Count(r => r.Gap < (r.Other == "Other" ? setting.Holes : setting.Passages));
                        if (adjusted.Count != expected || adjusted.Any(r => !r.Gap.HasValue))
                            throw new Exception("Adjusted target mismatch.");
                        Console.WriteLine("Targets {0} / {1}: {2} rows", setting.Passages, setting.Holes, adjusted.Count);
                    }
                    Console.WriteLine("PASS live scan.");
                }
            }
        }
    }
}
