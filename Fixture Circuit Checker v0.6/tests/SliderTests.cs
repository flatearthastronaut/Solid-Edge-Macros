using System;
using System.Collections.Generic;
using System.Linq;

namespace FixtureChecker
{
    internal static class SliderTests
    {
        private static Surface Bore(int id, double x, string color = null)
        {
            return new Surface {
                Id = id, Kind = 10, Color = color, Feature = "Hole_" + id, Radius = .125,
                Origin = new[] { x, 0, 0 }, Axis = new[] { 0.0, 0, 1 }, Edges = new[] { id * 2, id * 2 + 1 },
                Low = new[] { x - .125, -.125, 0 }, High = new[] { x + .125, .125, 1 }
            };
        }

        private static void CheckSlider(ClearanceResults results, int value, params int[] expected)
        {
            var rows = results.Below(value);
            var ids = ClearanceResults.Members(rows).Select(f => f.Id).OrderBy(id => id);
            if (!ids.SequenceEqual(expected) || rows.Any(r => r.Gap.HasValue &&
                (r.Target != value / 1000.0 || r.Gap.Value >= r.Target)))
                throw new Exception("Incorrect slider cutoff or highlighted faces at " + value + " thousandths.");
        }

        internal static void Run()
        {
            // Consecutive .250-inch bores have gaps of 0, .250, .375 and .5625.
            // Split the first two walls to check all faces on both sides of a pair.
            var faces = new List<Surface> {
                Bore(1, 0, "Red"), Bore(2, .25), Bore(3, .75, "Blue"), Bore(4, 1.375, "Red"),
                Bore(5, 2.1875), Bore(6, -.375), Bore(7, 0, "Red"), Bore(8, .25)
            };
            for (int i = 0; i < 2; ++i)
            {
                var lower = faces[i];
                var upper = faces[i + 6];
                lower.High[2] = upper.Low[2] = .5;
                upper.Edges[0] = lower.Edges[1];
                upper.Feature = lower.Feature;
            }
            var limits = new Targets(.300, .625);
            var scanned = Scan.Run(faces, ClearanceResults.Envelope(limits), (a, b) =>
                b == 6 ? double.NaN : Math.Abs(faces[a - 1].Origin[0] - faces[b - 1].Origin[0]) - .25,
                () => false, s => { });
            var results = new ClearanceResults(limits, scanned);
            if (!scanned.Any(r => !r.Gap.HasValue) || ClearanceResults.Members(scanned).Any(f => f.Id == 6))
                throw new Exception("Unmeasured neighbor must be reported but excluded from highlights.");

            CheckSlider(results, 250, 1, 2, 7, 8);
            CheckSlider(results, 251, 1, 2, 3, 7, 8);
            CheckSlider(results, 500, 1, 2, 3, 4, 7, 8);
            CheckSlider(results, 375, 1, 2, 3, 7, 8);
            CheckSlider(results, 1, 1, 2, 7, 8);
            CheckSlider(results, 0);

            var restored = results.Configured().Where(r => r.Gap.HasValue).ToList();
            if (!restored.Select(r => r.Gap.Value).OrderBy(g => g).SequenceEqual(new[] { 0.0, .25, .5625 }) ||
                restored.Any(r => r.Target != .625))
                throw new Exception("Slider lost independent limits or clipped a configured target above .500.");
        }
    }
}
