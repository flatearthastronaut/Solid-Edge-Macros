using System;
using System.Collections.Generic;
using System.Linq;

namespace FixtureChecker
{
    internal sealed partial class TraceEngine
    {
        static bool SaeLip(Surface f)
        {
            return f.Diameter(.838) || f.Diameter(.682);
        }

        // Both the old single entrance chamfer and the newer two-step
        // entrance occur in the same fixture. Limit the walk to the cones
        // and optional clearance land. Never borrow a tap from a branch.
        IEnumerable<Surface> SaeTaps(Surface cone)
        {
            var next = adjacent[cone];
            var tapers = next.Where(s => s.Kind == Surface.Cone)
                .Concat(next.Where(s => s.Diameter(.4475)).SelectMany(s => adjacent[s])
                    .Where(s => s != cone && s.Kind == Surface.Cone));
            return next.Concat(tapers.SelectMany(s => adjacent[s])).Where(s =>
                s.Diameter(.2674) || s.Diameter(.3834) || s.Diameter(.3906)).Distinct();
        }

        static bool SaeAligned(Surface lip, Surface floor, Surface tap)
        {
            // Two distinct ports can have the same axis on opposite sides.
            // The lip must lie outside this floor and the tap inside it.
            return lip.Coaxial(tap) && lip.Normal.Dot(tap.Normal) >= Parallel &&
                (lip.Mid - floor.Mid).Dot(lip.Normal) < 0 &&
                (tap.Mid - floor.Mid).Dot(lip.Normal) > 0;
        }

        bool SharedSaeCollar(Surface lip)
        {
            // Overlapping spotfaces leave several dry fragments of the outer
            // wall. Only the tapered entrance on the shared floor is a mouth.
            return SaeLip(lip) && adjacent[lip].Any(floor => floor.Kind == Surface.Plane &&
                Boundary(floor) && adjacent[floor].Where(c => c.Kind == Surface.Cone)
                    .SelectMany(SaeTaps).Any(tap => SaeAligned(lip, floor, tap)));
        }

        static bool SaeThreadConflict(string description, string expected)
        {
            if (String.IsNullOrWhiteSpace(description)) return false;
            string value = description.Replace(" ", "");
            return !value.StartsWith(expected, StringComparison.OrdinalIgnoreCase) ||
                (value.Length > expected.Length && Char.IsDigit(value[expected.Length]));
        }

        bool SaePort(Surface mouth)
        {
            bool shared = mouth.Kind == Surface.Cone;
            if (!shared && !SaeLip(mouth)) return false;

            // A normal opening starts at its spotface wall. A shared opening
            // starts at a cone, often with several matching wall fragments.
            // Collapse duplicate fragments, not distinct tap axes or sizes.
            var seats = (from floor in adjacent[mouth]
                         where floor.Kind == Surface.Plane && Boundary(floor) == shared
                         from cone in adjacent[floor]
                         where cone.Kind == Surface.Cone && (!shared || cone == mouth)
                         from tap in SaeTaps(cone)
                         from lip in adjacent[floor]
                         where SaeLip(lip) && (shared || lip == mouth) && SaeAligned(lip, floor, tap)
                         select new { Floor = floor, Cone = cone, Tap = tap, Small = lip.Diameter(.682) })
                         .Distinct().ToList();
            if (seats.Count == 0 && shared) return false;
            if (seats.Count != 1)
            {
                Add("Review", "Port", mouth, "Verify the SAE spotface, entrance and tapped bore before assigning hardware.");
                return true;
            }
            var seat = seats[0];
            var bore = seat.Tap;
            string family = seat.Small ? "SAE #2" : "SAE #4";
            string thread = seat.Small ? "5/16-24" : "7/16-20";
            // Project the bore axis to its local shoulder. The midpoint of a
            // common floor can be several inches from the opening being tested.
            V datum = bore.Point + bore.Normal * (seat.Floor.Mid - bore.Point).Dot(bore.Normal);
            if (seat.Small != bore.Diameter(.2674) || SaeThreadConflict(bore.Thread, thread) ||
                SaeThreadConflict(seat.Cone.Thread, thread))
            {
                Add("Review", "Port", mouth, "Conflicting " + family + " geometry or thread. Verify " + thread + ".").Focus = datum;
                return true;
            }
            bool noThread = String.IsNullOrWhiteSpace(bore.Thread) && String.IsNullOrWhiteSpace(seat.Cone.Thread);
            var plugFace = shared ? bore : mouth; // Plug needs a cylindrical axis.
            if (assembly == null)
            {
                MissingAssembly(mouth, family + " plug").Focus = datum;
                return true;
            }
            V point = assembly.Plate.World(datum);
            V inward = assembly.Plate.Rotate(bore.Normal);
            var plugs = assembly.Parts.Where(h => h.Pose != null && (h.Family == "SAE #2" || h.Family == "SAE #4" ||
                h.Family.StartsWith("Koenig ")) && (h.Pose.Offset - point).Length <= Position).ToList();
            var fittings = assembly.Parts.Where(h => h.Pose != null &&
                (h.Family == "SAE #4 elbow" || h.Family == "SAE #4 straight" || h.Family == "SAE #4 angle"))
                .Where(h => (h.Pose.Offset - FittingDatum(h, point, inward)).Length <= Position).ToList();

            if (fittings.Count > 0)
            {
                var part = fittings[0];
                string error = null;
                if (plugs.Count != 0 || fittings.Count != 1) error = "Multiple components occupy the same fitting seat.";
                else if (seat.Small) error = "A #4 fitting occupies a #2 opening.";
                else if (!part.Valid) error = "Fitting unavailable (" + part.Problem + ").";
                else if (FittingAxis(part).Dot(inward) < Parallel) error = "Fitting is tilted or reversed.";
                else if (!claimed.Add(part)) error = "Fitting already belongs to another opening.";
                var row = Add(error == null ? "Matched" : "Error", "Fitting", mouth,
                    (error ?? "SAE #4 fitting axis and seating datum match.") + "  " + part.Name);
                row.Focus = datum;
            }
            else if (noThread && plugs.Count == 0)
            {
                Add("Review", "Port", mouth, "Possible " + family + " port. Verify " + thread +
                    " and the missing closure or fitting. Native thread unavailable.").Focus = datum;
                return true;
            }
            else
            {
                Plug(plugFace, family, datum);
                if (shared)
                {
                    var row = results.Last();
                    row.First = mouth;
                    row.Members = new[] { mouth, bore };
                }
            }
            // A mirrored entry can retain all the physical steps and a valid
            // hardware occurrence but no native thread. Never certify a pitch.
            if (noThread && results.Last().Status == "Matched")
                results.Last().Detail += "  Geometry and placement only. Native thread unavailable.";
            return true;
        }

        // Library fittings have different local origins and mounting axes.
        // Compare the installed reference point independently of orientation
        // so an inverted occurrence cannot move its own expected datum.
        static V FittingDatum(Hardware part, V shoulder, V inward)
        {
            double length = part.Family == "SAE #4 straight" ? .255 : part.Family == "SAE #4 angle" ? .640 : 0;
            return shoulder - inward * length;
        }

        static V FittingAxis(Hardware part)
        {
            if (part.Family == "SAE #4 elbow") return part.Pose.Y * -1;
            if (part.Family == "SAE #4 straight") return part.Pose.X * -1;
            return part.Pose.Z;
        }
    }
}
