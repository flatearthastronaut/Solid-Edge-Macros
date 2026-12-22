using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;

namespace FixtureChecker
{
    internal static class RuleTests
    {
        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private static void Expect<T>(Action action, string message) where T : Exception
        {
            try { action(); }
            catch (T) { return; }
            throw new InvalidOperationException(message);
        }

        private static void CheckInputs()
        {
            var defaults = new Targets();
            Check(defaults.Passages == .25 && defaults.Holes == .25, "Both defaults must be .250 inch.");
            foreach (double value in new[] { 0, -.001, double.NaN, double.PositiveInfinity, double.NegativeInfinity })
            {
                Expect<ArgumentOutOfRangeException>(() => new Targets(value, .25), "Invalid passage target accepted.");
                Expect<ArgumentOutOfRangeException>(() => new Targets(.25, value), "Invalid hole target accepted.");
            }

            var before = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
                var inch = Targets.Parse(".25", "0.125");
                Check(inch.Passages == .25 && inch.Holes == .125, "Inch target parsing changed the values.");
                foreach (string value in new[] { "", " ", "junk", "0.1.2", "0", "-1", "NaN", "Infinity" })
                {
                    Expect<ArgumentException>(() => Targets.Parse(value, ".25"), "Invalid passage input accepted: " + value);
                    Expect<ArgumentException>(() => Targets.Parse(".25", value), "Invalid hole input accepted: " + value);
                }
                Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
                var local = Targets.Parse("0,125", "0,25");
                Check(local.Passages == .125 && local.Holes == .25, "Local decimal separator was misread.");
            }
            finally { Thread.CurrentThread.CurrentCulture = before; }
        }

        // Diagonally offset cylindrical walls give overlapping bounding boxes even
        // at a .250 inch web. Only the precise face measurement can classify it.
        private static Surface Wall(int id, string color, double offset)
        {
            const double radius = .375;
            return new Surface {
                Id = id, Kind = 10, Feature = "Hole_" + id, Color = color,
                Origin = new[] { offset, offset, 0.0 }, Axis = new[] { 0.0, 0.0, 1.0 },
                Radius = radius, Edges = new[] { 10 * id, 10 * id + 1 },
                Low = new[] { offset - radius, offset - radius, 0.0 },
                High = new[] { offset + radius, offset + radius, 1.0 }
            };
        }

        private static List<Surface> Pair(string secondColor, double gap)
        {
            return new List<Surface> {
                Wall(1, "Green", 0), Wall(2, secondColor, (.750 + gap) / Math.Sqrt(2))
            };
        }

        private static List<Finding> Measure(List<Surface> faces, Targets targets, double gap)
        {
            return Scan.Run(faces, targets, (a, b) => gap, () => false, message => { });
        }

        private static void CheckThresholds(string color, Targets lower, Targets higher)
        {
            const double gap = .1875;
            var faces = Pair(color, gap);
            Check(Measure(faces, lower, gap).Count == 0, "The other target affected an adequate gap.");
            var rows = Measure(faces, higher, gap);
            Check(rows.Count == 1 && rows[0].Status == "Review", "A short positive gap needs one review.");
            Check(rows[0].Target == .25 && rows[0].Gap == gap, "The row lost its applicable target or measured gap.");
            rows = Measure(Pair(color, .116599), lower, .116599);
            Check(rows.Count == 1 && rows[0].Target == .125 && rows[0].Status == "Review",
                "The chosen target must be shown alongside smaller positive gaps.");
            Check(Measure(Pair(color, .25), higher, .25).Count == 0, "A gap equal to its target must be accepted.");
            Check(Measure(Pair(color, .24999), higher, .24999).Count == 1, "Compare the unrounded measurement.");
            var contact = Measure(Pair(color, 0), lower, 0);
            Check(contact.Count == 1 && contact[0].Status == "Contact", "Zero clearance must remain a contact.");
        }

        private static void CheckCircuitExclusions()
        {
            foreach (string color in new[] { "Green", "Red", "Blue", "Violet", "Cyan" })
            {
                // Separate drillings, like the .1056-inch violet pair on 17729.
                var same = Pair(color, .1056);
                same[0].Color = color.ToLowerInvariant();
                int calls = 0;
                var rows = Scan.Run(same, new Targets(), (a, b) => { calls++; return .1056; }, () => false, s => { });
                Check(calls == 0 && rows.Count == 0, "Measured two holes on the same " + color + " circuit.");
            }

            // Both violet bores must still be checked against each separate neighbor.
            var scene = new List<Surface> {
                Wall(1, "Violet", 0), Wall(2, "Violet", .605), Wall(3, "Blue", .1),
                Wall(4, "Unrecognized", .2), Wall(5, null, .3)
            };
            var results = Measure(scene, new Targets(), .1);
            foreach (int id in new[] { 3, 4, 5 })
                Check(results.FindAll(r => r.Circuit == "Violet" && r.Second.Id == id).Count == 2,
                    "Same-circuit filtering hid a nearby hole " + id + ".");
        }

        public static void Run()
        {
            CheckInputs();
            CheckCircuitExclusions();
            var smallPassage = new Targets(.125, .25);
            var smallHole = new Targets(.25, .125);
            CheckThresholds("Red", smallPassage, smallHole);
            CheckThresholds(null, smallHole, smallPassage);

            var defaults = new Targets();
            var touching = Pair("Green", 0);
            touching[1].Edges[0] = touching[0].Edges[0];
            Check(Measure(touching, defaults, 0).Count == 0, "The same circuit's shared edge is an intended junction.");
            touching[1].Color = "Blue";
            var cross = Measure(touching, defaults, 0);
            Check(cross.Count == 1 && cross[0].Status == "Contact", "Different circuits share an edge.");

            var near = Pair("Violet", .1);
            foreach (double invalid in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
            {
                var rows = Measure(near, defaults, invalid);
                Check(rows.Count == 1 && rows[0].Status == "Unmeasured" && !rows[0].Gap.HasValue,
                    "A failed measurement must stay visible without a numeric gap.");
            }

            int calls = 0;
            var far = Scan.Run(Pair("Red", 5), defaults, (a, b) => { calls++; return 5; }, () => false, message => { });
            Check(calls == 0 && far.Count == 0, "A distant pair triggered a precise CAD measurement.");
            Expect<OperationCanceledException>(() => Scan.Run(near, defaults, (a, b) => .1, () => true, message => { }),
                "The interrupted scan returned as complete.");
        }
    }
}
