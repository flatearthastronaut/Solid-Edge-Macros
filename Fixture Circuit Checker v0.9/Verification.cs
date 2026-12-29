using System;
using System.Collections.Generic;
using System.Linq;

namespace FixtureChecker
{
    internal sealed partial class TraceEngine
    {
        // Numerical allowances for comparing CAD placements, not manufacturing
        // tolerances. A file name, nearby bounding box or BOM count alone cannot
        // verify a plug, seat, or connection.
        const double Position = .002, Parallel = .99999;

        IntegrityFinding MissingAssembly(Surface f, string check)
        {
            return Add("Review", check, f, "Open the assembly to verify hardware at this opening.");
        }

        // Only downgrade a depth error when a coaxial outside wall of
        // the plug still occupies the seat. The .35 in diagnostic search
        // radius alone can also find a loose plug outside the part.
        bool PlugInBore(Hardware part,Surface bore,V axis)
        {
            V center=assembly.Plate.World(bore.Mid);
            double half=AxialLength(bore)*.5;
            foreach (var wall in part.Bores)
            {
                if (wall.Inside || !Aligned(part,wall,assembly.Plate.World(bore.Point),axis)) continue;
                // SAE shanks reach the threaded diameter. A Koenig sleeve
                // runs against the counterdrill, not the smaller feed.
                if (Hardware.IsSaePlug(part.Family) ? wall.Radius<bore.Radius-Position :
                    Math.Abs(wall.Radius-bore.Radius)>Position) continue;
                double offset=(part.Pose.World(wall.Mid)-center).Dot(axis);
                double span=AxialLength(wall)*.5;
                if (Math.Min(half,offset+span)-Math.Max(-half,offset-span)>Position) return true;
            }
            return false;
        }

        void Plug(Surface f, string family, V datum,Surface tap=null)
        {
            string check = family + " plug";
            if (assembly == null) { MissingAssembly(f, check); return; }
            V point = assembly.Plate.World(datum), axis = assembly.Plate.Rotate(f.Normal);
            // Compare each plug's physical bearing face, including when the
            // wrong size is installed. Larger plugs can have a model origin
            // farther than the diagnostic search range from the shoulder.
            var close = assembly.Parts.Where(p => p.Pose != null && Hardware.IsPlug(p.Family))
                .Select(p => new { Part=p, Gap=(PlugShoulder(p)-point).Length })
                .Where(p => p.Gap < .35).OrderBy(p => p.Gap).ToList();
            int atSeat = close.Count(p => p.Gap <= Position);
            var part = close.Count == 0 ? null : close[0].Part;
            string reason = null;
            bool depthReview=false;
            if (part == null) reason = "No matching plug at this access opening.";
            else if (atSeat > 1) reason = "Multiple plugs occupy the same seat.";
            else if (!part.Valid) reason = part.Problem + ".";
            else if (family != (part.Family == Hardware.Hp5on ? "SAE #2" : part.Family))
                reason = "Wrong plug family or size.";
            else if (atSeat == 0)
            {
                V delta=PlugShoulder(part)-point;
                double depth=delta.Dot(axis);
                if (delta.Radial(axis)>Position || Math.Abs(depth)<=Position)
                    reason="Plug is off center or at the wrong depth.";
                else if (PlugOutward(part).Dot(axis)>-Parallel)
                    reason="Plug is tilted or reversed.";
                else
                {
                    var bore=tap ?? f;
                    depthReview=!part.InvalidPlugBody && !claimed.Contains(part) && PlugInBore(part,bore,axis) &&
                        !close.Skip(1).Any(p=>p.Part.Valid && PlugInBore(p.Part,bore,axis));
                    reason=String.Format("Plug is {0:0.000} in {1} from the expected seat. {2}",
                        Math.Abs(depth),depth<0 ? "outward" : "inward",
                        depthReview ? "Correct the seating depth." : "Check plug engagement.");
                }
            }
            else if (PlugOutward(part).Dot(axis) > -Parallel)
                reason = "Plug is tilted or reversed.";
            else if (!claimed.Add(part)) reason = "Plug already belongs to a different opening.";
            if (atSeat == 1 && part.InvalidPlugBody)
            {
                var warning = Add("Review","Component",f,"Solid Edge reports an invalid plug body. Check the solid in " +
                    part.Name + ". The plug check compares model placement only.");
                warning.Focus = datum;
                warning.InvalidSolidName = part.Name;
            }
            var result = Add(reason == null ? "Matched" : depthReview ? "Review" : "Error", check, f,
                (reason ?? "Size, axis and seating datum match.") + (part == null ? "" : "  " + part.Name));
            result.PlugDepthReview=depthReview;
            result.Focus = datum;
        }

        void Coupler(Surface f, string family)
        {
            string check = family + " inlet";
            if (assembly == null) { MissingAssembly(f, check); return; }
            V axis = assembly.Plate.Rotate(f.Normal), point = assembly.Plate.World(f.Point);
            // JNA010-W uses a datum just inside the inlet and local Y. The
            // CLR model's local Z points outward at the plate mounting face.
            if (family == "Air") point += axis * .0341;
            var candidates = assembly.Parts.Where(h => h.Family == family &&
                (h.Pose.Offset - point).Length <= Position).ToList();
            var part = candidates.FirstOrDefault();
            string problem = null;
            if (candidates.Count == 0) problem = "No recognized coupler at this port.";
            else if (candidates.Count != 1) problem = "Multiple couplers at this port.";
            else if (!part.Valid) problem = "Coupler has a " + part.Problem + ".";
            else if ((family == "Air" ? part.Pose.Y : part.Pose.Z).Dot(axis) > -Parallel)
                problem = "Coupler orientation does not match the opening.";
            else if (!claimed.Add(part)) problem = "Coupler already assigned to another port.";
            Add(problem == null ? "Matched" : "Error", check, f,
                (problem ?? "Coupler aligned.") + (part == null ? "" : "  " + part.Name));
        }

        static bool Gland(Surface f)
        {
            if (!f.Diameter(.375)) return false;
            V span = new V(f.High) - new V(f.Low), axis = f.Normal;
            // A face-seal recess is a complete shallow cylinder. Projecting
            // its AABB onto the dominant local axis handles either drill side.
            double a = Math.Max(Math.Abs(axis.X), Math.Max(Math.Abs(axis.Y), Math.Abs(axis.Z)));
            double width = a == Math.Abs(axis.X) ? span.X : (a == Math.Abs(axis.Y) ? span.Y : span.Z);
            double depth = (width - .375 * Math.Sqrt(Math.Max(0,1-a*a))) / a;
            return Math.Abs(depth - .052) < .0001;
        }

        static bool Aligned(Hardware h, Surface bore, V point, V axis)
        {
            return Math.Abs(h.Pose.Rotate(bore.Normal).Dot(axis)) >= Parallel &&
                (h.Pose.World(bore.Point) - point).Radial(axis) <= Position;
        }

        void Transfer(Surface f)
        {
            if (assembly == null) { MissingAssembly(f, "Transfer"); return; }
            V axis = assembly.Plate.Rotate(f.Normal) * -1, point = assembly.Plate.World(f.Point);
            var pockets = (from h in assembly.Parts
                           where h.Family == "Transfer" && h.Valid
                           from b in h.Bores
                           where Gland(b) && Aligned(h,b,point,axis) &&
                               Math.Abs((h.Pose.World(b.Mid)-point).Dot(axis)-.026) <= Position
                           select Tuple.Create(h,b)).ToList();
            if (pockets.Count != 1)
            {
                Add(pockets.Count == 0 ? "Review" : "Error", "Transfer", f, pockets.Count == 0 ?
                    "No aligned .375 x .052 recess found. Verify mating hardware or close the open end." :
                    "Multiple components occupy this seal seat.");
                return;
            }
            var part = pockets[0].Item1;
            var gland = pockets[0].Item2;
            inspectedGlands.Add(pockets[0]);
            var ring = Seal(f, point, axis, "P4300", part.Name);
            ring.Mate = part;
            ring.MateFace = gland.Id;

            // Confirm a smaller through feed starts at this pocket floor and
            // terminates at the opposite clamp interface. The center of a
            // partial cylinder's box need not coincide with its axis.
            var feeds = part.Bores.Where(b => (b.Diameter(.094) || b.Diameter(.188)) &&
                Aligned(part,b,point,axis) && Touches(part,b,point+axis*.052,axis)).ToList();
            if (feeds.Count != 1)
            {
                Add("Error","Transfer",f,part.Name + " has no unique feed bore from the O-ring pocket.");
                return;
            }
            var feed = feeds[0];
            double height = 2 * (part.Pose.World(feed.Mid)-point).Dot(axis) - .052;
            var end = point + axis * height;
            var clamps = assembly.Parts.Where(h => h.Family == "Clamp" && h.Valid &&
                h.Bores.Any(b => b.Diameter(.438) && Aligned(h,b,end,axis) && Touches(h,b,end,axis)) &&
                ClampFeed(h,end,axis)!=null).ToList();
            var line = Add(clamps.Count == 1 ? "Matched" : "Review", "Transfer", f,
                part.Name + (clamps.Count == 1 ? " to " + clamps[0].Name + ". Feed aligned. Internal clamp seals unchecked." :
                " has no unique aligned clamp port. Verify the upper joint."));
            line.Mate = part;
            line.MateFace = feed.Id;
        }

        // The library clamp has a .438 opening with its .125 feed starting
        // .005 behind the mating face. The supplier solid models these as
        // separate shells. Require one coaxial feed at the correct station.
        static Surface ClampFeed(Hardware h, V point, V axis)
        {
            var feeds = h.Bores.Where(b => b.Diameter(.125) && Aligned(h,b,point,axis) &&
                Touches(h,b,point+axis*.005,axis)).Take(2).ToList();
            return feeds.Count==1 ? feeds[0] : null;
        }

        static bool Touches(Hardware h, Surface b, V plane, V axis)
        {
            // Use both end planes of the straight feed. Solid Edge can choose
            // a cylinder origin far beyond the actual limits of the drilled face.
            V span = new V(b.High)-new V(b.Low), a = b.Normal;
            double len = Math.Max(Math.Abs(a.X), Math.Max(Math.Abs(a.Y), Math.Abs(a.Z)));
            double width = len == Math.Abs(a.X) ? span.X : (len == Math.Abs(a.Y) ? span.Y : span.Z);
            double half = (.5*width-b.Radius*Math.Sqrt(Math.Max(0,1-len*len))) / len;
            return Math.Abs((h.Pose.World(b.Mid)-plane).Dot(axis) - half) <= Position;
        }

        // The ring is modeled around local Z. Rotation in the assembly can
        // inflate an occurrence's range even when the seal axis stays fixed.
        // Only use exact dimensions measured in the ring's own part here.
        static bool LegacyFaceRing(Hardware ring, string family)
        {
            if (!ring.LocalRingSpan.HasValue || ring.LegacyFaceFamily != family) return false;
            double od;
            switch (family)
            {
                case "P4300 250": od=.250; break;
                case "P4300 438": od=.4375; break;
                case "P4300 500": od=.500; break;
                default: return false;
            }
            V span = ring.LocalRingSpan.Value;
            return Math.Abs(span.X-od) <= Position && Math.Abs(span.Y-od) <= Position &&
                Math.Abs(span.Z-.052) <= Position;
        }

        IntegrityFinding Seal(Surface f, V point, V axis, string family, string location)
        {
            // The assembly model places the datum at the floor and the ring
            // center halfway through the gland. A missing part can retain the
            // datum, so also require its link, bounds, axis and actual center.
            var floor = point + axis*.052;
            var target = point + axis*.026;
            var candidates = assembly.Parts.Where(h => (h.Family.StartsWith("P4300") || h.Family == "AS seal" ||
                h.Family == "Other ring") && ((h.Pose.Offset-floor).Length <= Position ||
                (h.Center.HasValue && (h.Center.Value-target).Length <= Position))).ToList();
            var ring = candidates.FirstOrDefault();
            string problem = null;
            if (ring == null) problem = "Missing O-ring.";
            else if (candidates.Count != 1) problem = "Multiple rings at this pocket.";
            else if (!ring.Valid) problem = ring.Problem == "missing file link" ?
                "Missing O-ring file." : "O-ring unavailable (" + ring.Problem + ").";
            else if (ring.Family != family && !LegacyFaceRing(ring,family)) problem = "Incorrect or unrecognized O-ring.";
            else if (!ring.Center.HasValue || (ring.Center.Value-target).Length > Position ||
                Math.Abs(ring.Pose.Z.Dot(axis)) < Parallel) problem = "Ring is off center, tilted or at the wrong depth.";
            else if (!claimed.Add(ring)) problem = "Ring already used at another opening.";
            return Add(problem == null ? "Matched" : "Error", "O-ring", f,
                (problem ?? "Ring aligned.") + "  " + location + (ring == null ? "" : "  /  " + ring.Name));
        }

        void AirOutlet(Surface f)
        {
            if (assembly == null) { MissingAssembly(f,"Air outlet"); return; }
            Seal(f, assembly.Plate.World(f.Point), assembly.Plate.Rotate(f.Normal)*-1, "AS seal", "Air plunger");
        }

        void Banjo(Surface f, Surface tube)
        {
            if (assembly == null) { MissingAssembly(f,"Banjo feed"); return; }
            var axis = assembly.Plate.Rotate(tube.Normal);
            var point = assembly.Plate.World(f.Mid);
            var parts = assembly.Parts.Where(p => p.Family == "Banjo" &&
                (p.Pose.Offset-point).Radial(axis) <= Position && Math.Abs(p.Pose.Y.Dot(axis)) >= Parallel &&
                Math.Abs((p.Pose.Offset-point).Dot(axis)) < 2).ToList();
            var seals = assembly.Parts.Where(p => p.Family == "Tube seal" && p.Center.HasValue &&
                (p.Center.Value-point).Radial(axis) <= Position &&
                (p.Center.Value-point).Dot(axis) > 0 && (p.Center.Value-point).Dot(axis) < .47).ToList();
            bool present = parts.Count == 1 && parts[0].Valid && seals.Count == 1 && seals[0].Valid;
            Add("Review", "Banjo feed", f, present ?
                "Tube and seal on the feed axis. Verify the banjo screw and downstream seals separately." :
                "Could not verify a tube and seal on this axis. Inspect the banjo connection.");
        }

        void UnfedGlands()
        {
            // Look in both directions. A misplaced drilling or absent feed
            // cannot hide a recognized gland by removing the plate-side seed.
            foreach (var h in assembly.Parts.Where(x => x.Family == "Transfer" || x.Family == "Clamp"))
            {
                if (!h.Valid || h.Bores.Count == 0)
                {
                    Add("Review", "Component", null, h.Name + "  /  " + (h.Problem ?? "No readable bores."));
                    continue;
                }
                if (h.Family != "Transfer") continue;
                foreach (var g in h.Bores.Where(Gland))
                {
                    if (inspectedGlands.Contains(Tuple.Create(h,g))) continue;
                    var near = adjacent.Keys.Where(x => x.Kind == Surface.Cylinder && x.Circuit != "" &&
                        (assembly.Plate.World(x.Point)-h.Pose.World(g.Mid)).Length < .5)
                        .OrderBy(x => (assembly.Plate.World(x.Point)-h.Pose.World(g.Mid)).Length).FirstOrDefault();
                    var row = Add("Review", "Unfed recess", near, h.Name + "  [" + g.Id +
                        "] has no traced plate opening. Check feed alignment and seal.");
                    row.Mate = h;
                    row.MateFace = g.Id;
                }
            }
        }
    }
}
