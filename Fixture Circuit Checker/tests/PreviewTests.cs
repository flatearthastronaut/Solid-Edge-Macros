using System;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Hammill.Automation;
using F = SolidEdge.Framework.Interop;
using A = SolidEdge.Assembly.Interop;
using P = SolidEdge.Part.Interop;

namespace FixtureChecker
{
    internal static class PreviewTests
    {
        static void Require(bool passed, string error)
        {
            if (!passed) throw new Exception(error);
        }

        public static void Geometry()
        {
            var a = new[] {.01, .02, .03};
            var b = new[] {.03, .02, .03};
            var part = new ZoomBox(a, b, null, .1);
            Require(Math.Abs(part.Center[0] - .02) < 1e-10, "Part midpoint changed.");
            var assembly = new ZoomBox(a, b, new double[] {
                 0,1,0,0, -1,0,0,0, 0,0,1,0, .04,.12,.2,1 }, .1);
            Require(Math.Abs(assembly.Center[0] - .02) < 1e-10 &&
                    Math.Abs(assembly.Center[1] - .14) < 1e-10 &&
                    Math.Abs(assembly.Center[2] - .23) < 1e-10, "Occurrence rotation or translation failed.");
            Require(new ZoomBox(a, a, null, 0).HalfSize > 0 && part.HalfSize > .01, "Inspection range is too small.");
            var scan = new ScanLocation { Window = 17, Generation = 1, Occurrence = 42 };
            foreach (var changed in new[] {
                new ScanLocation { Window = 18, Generation = 1, Occurrence = 42 },
                new ScanLocation { Window = 17, Generation = 2, Occurrence = 42 },
                new ScanLocation { Window = 17, Generation = 1, Occurrence = 43 } })
            {
                try { scan.Verify(changed); }
                catch (InvalidOperationException) { continue; }
                throw new Exception("Stale result accepted.");
            }
            Console.WriteLine("PASS part and assembly zoom bounds, contact size and stale results.");
        }

        // Exercise the same mouse event as an operator, including the WinForms
        // sort. No selection or view change is made by the normal test suite.
        static void Click(DataGridView grid, DataGridViewRow row)
        {
            grid.CurrentCell = row.Cells[0];
            var args = new DataGridViewCellMouseEventArgs(0, row.Index, 4, 4,
                new MouseEventArgs(MouseButtons.Left, 1, 4, 4, 0));
            typeof(DataGridView).GetMethod("OnCellMouseClick", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(grid, new object[] { args });
            Application.DoEvents();
        }

        public static void Inspect(CheckerWindow form, DataGridView grid, Label status)
        {
            var restore = (Button)form.Controls.Find("RestoreView", true).Single();
            using (var filter = new OleMessageFilter())
            using (var scope = new ComScope())
            {
                var app = (F.Application)scope.Own(Marshal.GetActiveObject("SolidEdge.Application"));
                var window = (F.Window)scope.Own((object)app.ActiveWindow);
                var view = (F.View)scope.Own(window.View);
                object doc = scope.Own((object)app.ActiveDocument);
                var sets = (F.HighlightSets)scope.Own(doc is A.AssemblyDocument ?
                    ((A.AssemblyDocument)doc).HighlightSets : ((P.PartDocument)doc).HighlightSets);
                var start = new Camera(view);
                int before = sets.Count;
                Require(grid.Rows.Count >= 2, "Use a test plate with at least two clearance results.");
                try
                {
                    grid.Sort(grid.Columns["Gap (in)"], ListSortDirection.Descending);
                    Require(!restore.Enabled && start.Matches(new Camera(view)), "Sorting moved the camera.");
                    var rows = grid.Rows.Cast<DataGridViewRow>().ToArray();
                    var review = rows.Last(r => ((Finding)r.Tag).Gap > 0);
                    foreach (var row in new[] { review, rows.Last(), rows.First() })
                    {
                        Click(grid, row);
                        var hit = (Finding)row.Tag;
                        Console.WriteLine(status.Text);
                        Require(restore.Enabled && sets.Count == before + 2, "Missing or accumulated sets. " + status.Text);
                        Require(status.Text.Contains(hit.First.Caption) && status.Text.Contains(hit.Second.Caption), "Wrong row.");
                        Require(!start.Matches(new Camera(view)), "The camera never zoomed.");
                        if (row == review)
                        {
                            using (var image = new Bitmap(form.Width, form.Height))
                            {
                                form.DrawToBitmap(image, new Rectangle(Point.Empty, form.Size));
                                image.Save(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "inspect-window.png"));
                            }
                        }
                        using (var pair = new ComScope())
                        {
                            var one = (F.HighlightSet)pair.Own(sets.Item(before + 1));
                            var two = (F.HighlightSet)pair.Own(sets.Item(before + 2));
                            Require(one.Count == hit.FirstFaces.Length && two.Count == hit.SecondFaces.Length,
                                "Unexpected feature group sizes.");
                            Require(one.Color == ColorTranslator.ToWin32(Color.Cyan) &&
                                    two.Color == ColorTranslator.ToWin32(Color.Magenta), "Highlight colors changed.");
                        }
                    }
                    restore.PerformClick();
                    Require(sets.Count == before && start.Matches(new Camera(view)), "Restore view failed.");
                    Click(grid, review);
                    ((TextBox)form.Controls.Find("Holes", true).Single()).Text = ".123";
                    Require(sets.Count == before && !restore.Enabled && start.Matches(new Camera(view)),
                        "A target edit left the preview active.");
                    Console.WriteLine("PASS sorted-row zoom, feature colors, replacement, restore and invalidation.");
                }
                finally
                {
                    if (restore.Enabled) restore.PerformClick();
                }
            }
        }
    }
}
