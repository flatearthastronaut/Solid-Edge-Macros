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

        // Saved SAE port families in Turbo Hole Table Callouts/Custom.xml.
        // Clearance can recognize these shapes independently of the narrower
        // library of plug and fitting models supported by hardware inspection.
        sealed class PortSize
        {
            public double Spot, Land, Minor, Drill;
            public string Thread;
        }

        static readonly PortSize[] Sizes = {
            new PortSize { Spot=.682, Land=.327,  Minor=.2674, Drill=.272,  Thread="5/16-24" },
            new PortSize { Spot=.838, Land=.4475, Minor=.3834, Drill=.3906, Thread="7/16-20" },
            new PortSize { Spot=.979, Land=.5748, Minor=.5024, Drill=.5156, Thread="9/16-18" },
            new PortSize { Spot=1.181,Land=.7616, Minor=.6823, Drill=.6875, Thread="3/4-16" }
        };

        // Walk only the entrance, stopping at the first threaded cylinder.
        // Keep every deeper taper, drill tip, cross-drill and feed wall.
        IEnumerable<Surface[]> EntryChains(Surface cone, PortSize size)
        {
            foreach (var f in adjacent[cone])
            {
                if (f.Diameter(size.Minor) || f.Diameter(size.Drill))
                    yield return new[] {cone,f};
                if (f.Kind != Surface.Cone && !f.Diameter(size.Land)) continue;
                var tapers = f.Kind==Surface.Cone ? new[] {f} :
                    adjacent[f].Where(c => c != cone && c.Kind == Surface.Cone);
                foreach (var taper in tapers)
                    foreach (var tap in adjacent[taper].Where(b => b.Diameter(size.Minor) || b.Diameter(size.Drill)))
                        if (f == taper || f.Coaxial(tap))
                            yield return f == taper ? new[] {cone,taper,tap} : new[] {cone,f,taper,tap};
            }
        }

        HashSet<Surface> SaeEntrances(Func<bool> cancel)
        {
            var skip = new HashSet<Surface>();
            var owner = new Dictionary<Surface,Path>();
            foreach (var path in Paths(cancel))
                foreach (var face in path.Faces) owner[face] = path;
            foreach (var lip in adjacent.Keys.Where(s => s.Kind == Surface.Cylinder))
            {
                if (cancel != null && cancel()) throw new OperationCanceledException();
                var size = Sizes.FirstOrDefault(x => lip.Diameter(x.Spot));
                if (size == null) continue;
                // Interrupted floors can touch many cones. Only the entrance
                // on this axis can identify the spotface. A mirrored copy can
                // lose its thread metadata. Conflicting evidence stays visible.
                var entries = (from floor in adjacent[lip] where floor.Kind == Surface.Plane
                    from cone in adjacent[floor] where cone.Kind == Surface.Cone
                    from chain in EntryChains(cone,size)
                    let tap = chain.Last()
                    where SaeAligned(lip,floor,tap)
                    select new { Floor=floor, Chain=chain, Tap=tap }).Take(2).ToArray();
                if (entries.Length != 1) continue;
                var entry = entries[0];
                if (entry.Chain.Any(f => SaeThreadConflict(f.Thread,size.Thread))) continue;
                skip.Add(lip);
                skip.Add(entry.Floor);
                skip.UnionWith(entry.Chain.Take(entry.Chain.Length-1));

                // A spotface may carry the only paint. Preserve its circuit
                // on the underlying bore for clearance, never borrowing paint
                // from another port on a shared floor or editing trace colors.
                Path path;
                if (!owner.TryGetValue(entry.Tap,out path)) continue;
                var coaxial = path.Faces.Where(s => s.Coaxial(lip)).ToArray();
                var evidence = coaxial.Concat(entry.Chain).Concat(new[] {lip});
                if (!Boundary(entry.Floor)) evidence = evidence.Concat(new[] {entry.Floor});
                string color = ColorLabel(evidence);
                // A remote intersecting drill can have a conflicting style.
                // Prefer this axis and its own floor. Consult the whole path
                // only for a completely unpainted port.
                if (color == "") color = ColorLabel(path.Faces.Where(f => f.Kind == Surface.Cylinder));
                if (color == "" || color.Contains(" + ")) continue;
                foreach (var bore in coaxial.Where(s => s.Circuit == ""))
                    bore.InferredCircuit = color;
            }
            return skip;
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
