using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace FixtureChecker
{
    // The UI and the scan both work in inches. Only the CAD adapter converts
    // to/from Solid Edge's native meters. Never round to the display precision
    // before testing a measured gap against the user's target.
    internal sealed class Targets
    {
        public const double DefaultInches = 0.25;
        public readonly double Passages, Holes;

        public Targets() : this(DefaultInches, DefaultInches) { }
        public Targets(double passages, double holes)
        {
            if (!Valid(passages)) throw new ArgumentOutOfRangeException("passages");
            if (!Valid(holes)) throw new ArgumentOutOfRangeException("holes");
            Passages = passages;
            Holes = holes;
        }

        private static bool Valid(double value)
        {
            return value > 0 && !double.IsInfinity(value);
        }

        internal static double Inches(string text, string label, string example=".250")
        {
            double value;
            const NumberStyles styles = NumberStyles.AllowDecimalPoint |
                NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite;
            // Do not treat a local decimal separator as a thousands separator.
            if ((!double.TryParse(text, styles, CultureInfo.CurrentCulture, out value) &&
                 !double.TryParse(text, styles, CultureInfo.InvariantCulture, out value)) || !Valid(value))
                throw new ArgumentException("Enter a positive inch value for " + label + ", such as " + example + ".");
            return value;
        }

        public static Targets Parse(string passages, string holes)
        {
            return new Targets(Inches(passages, "between circuits"), Inches(holes, "passage to other hole"));
        }
    }

    internal sealed class Finding
    {
        public string Status, Circuit, Other;
        public Surface First, Second;
        // The same hole feature may have multiple pattern members. Retain
        // only surfaces from the two local bores that produced this result.
        public Surface[] FirstFaces, SecondFaces;
        public double? Gap;
        public double Target;
        public string Reason;
        public double LowerBound;

        public Finding AtTarget(double limit)
        {
            // Share the immutable face lists with the scan. The displayed
            // threshold must not overwrite the settings or cached measurement.
            var item = (Finding)MemberwiseClone();
            item.Target = limit;
            return item;
        }
    }

    // The slider is a temporary common limit. Measure the whole travel once,
    // even if both configured targets are currently below the midpoint.
    internal sealed class ClearanceResults
    {
        public const int Maximum = 500;
        public const int Initial = (int)(Targets.DefaultInches * 1000);
        private readonly Targets configured;
        private readonly List<Finding> scanned;

        public ClearanceResults(Targets configured, List<Finding> scanned)
        {
            this.configured = configured;
            this.scanned = scanned;
        }

        public static Targets Envelope(Targets limits)
        {
            return new Targets(Math.Max(limits.Passages, Maximum / 1000.0),
                               Math.Max(limits.Holes, Maximum / 1000.0));
        }

        public List<Finding> Configured()
        {
            return Filter(configured.Passages, configured.Holes);
        }

        public List<Finding> Below(int thousandths)
        {
            if (thousandths < 0 || thousandths > Maximum) throw new ArgumentOutOfRangeException("thousandths");
            return Filter(thousandths / 1000.0, thousandths / 1000.0);
        }

        private List<Finding> Filter(double passages, double holes)
        {
            var rows = new List<Finding>();
            foreach (var hit in scanned)
            {
                double limit = hit.Other == "Other" ? holes : passages;
                // A failed measurement is a review item only if its bounds
                // still permit a gap below the current threshold.
                if ((hit.Gap ?? hit.LowerBound) < limit) rows.Add(hit.AtTarget(limit));
            }
            return rows;
        }

        public static Surface[] Members(IEnumerable<Finding> rows)
        {
            // Several pairs may involve the same bore. A Solid Edge highlight
            // set must contain each physical face once, regardless of side.
            var ids = new HashSet<Tuple<string,int>>();
            return rows.Where(hit => hit.Gap.HasValue)
                .SelectMany(hit => hit.FirstFaces.Concat(hit.SecondFaces))
                .Where(face => ids.Add(Tuple.Create(face.Selection,face.Id))).ToArray();
        }
    }

    internal static class Scan
    {
        // A modeled bore may be split into many faces by cross-drilling, thread
        // extents and spotfaces. Use connected coaxial steps, not feature names:
        // a single pattern feature may own ports on opposite sides of a plate.
        private sealed class Bore
        {
            public Bore PlungerFeed;
            public readonly List<Surface> Faces = new List<Surface>();
            public string Circuit = "";
            public readonly HashSet<int> Edges = new HashSet<int>();
            public void Add(Surface f)
            {
                Faces.Add(f);
                Edges.UnionWith(f.Edges);
                string color = f.ClearanceCircuit;
                if (color.Length != 0) Circuit = color;
            }
        }

        private static bool Coaxial(Surface a, Surface b)
        {
            double dot = 0, along = 0;
            for (int i = 0; i < 3; ++i)
            {
                dot += a.Axis[i] * b.Axis[i];
                along += (b.Origin[i] - a.Origin[i]) * a.Axis[i];
            }
            if (Math.Abs(dot) < 0.99999999) return false;
            for (int i = 0; i < 3; ++i)
                if (Math.Abs(b.Origin[i] - a.Origin[i] - along * a.Axis[i]) > 1e-6) return false;
            return true;
        }

        private static double BoxDistance(Surface a, Surface b)
        {
            // Lower bound only. A diagonal drill can have a large bounding box
            // crossing many holes without coming close to any of them.
            double sum = 0;
            for (int i = 0; i < 3; ++i)
            {
                double delta = Math.Max(0, Math.Max(a.Low[i] - b.High[i], b.Low[i] - a.High[i]));
                sum += delta * delta;
            }
            return Math.Sqrt(sum);
        }

        private static bool Compatible(string a, string b)
        {
            return a == "" || b == "" || a == b;
        }

        private static List<Bore> BuildBores(List<Surface> faces,HashSet<int> plungerProfile)
        {
            var adjacent = new Dictionary<int, List<Surface>>();
            foreach (var f in faces)
                foreach (int edge in f.Edges)
                {
                    List<Surface> list;
                    if (!adjacent.TryGetValue(edge, out list)) adjacent[edge] = list = new List<Surface>();
                    list.Add(f);
                }

            // Restrict shoulders and tips to local faces. A common mounting
            // plane must never turn every opening on a plate into a single bore.
            var neighbors = faces.ToDictionary(f => f,
                f => f.Edges.SelectMany(e => adjacent[e]).Where(g => g != f).Distinct().ToList());
            var cylinders = faces.Where(f => f.Kind == 10).ToList();
            var joins = cylinders.ToDictionary(f => f, f => new List<Surface>());
            var ends = cylinders.ToDictionary(f => f, f => new List<Surface>());
            // Never cross a common floor to find port ownership. A verified
            // SAE collar belongs to its own tap, even if it is unpainted or
            // split by adjacent ports. Do not compare it with its own drill.
            var collars=cylinders.Where(f=>f.ClearanceTapId.HasValue).ToLookup(f=>f.ClearanceTapId.Value);
            foreach (var c in cylinders)
            {
                foreach (var lip in collars[c.Id])
                {
                    joins[c].Add(lip);
                    joins[lip].Add(c);
                }
                joins[c].AddRange(neighbors[c].Where(n => n.Kind == 10 && Coaxial(c, n)));
                // A larger cross-drill can remove a complete band of wall.
                // Rejoin only fragments of the same generating bore on the
                // same axis that border that cut. Parallel pattern members
                // and separate coaxial blind holes remain independent.
                foreach (var cut in neighbors[c].Where(n => n.Kind == 10))
                    joins[c].AddRange(neighbors[cut].Where(n => n != c && n.Kind == 10 &&
                        c.Feature == n.Feature && Coaxial(c, n)));
            }

            // Spotface floor -> chamfer -> thread can be several faces deep.
            // Traverse only local transitions, stopping at every cylinder.
            // A mounting face or pocket with many openings is not a shoulder.
            var transitions = new HashSet<Surface>(faces.Where(f =>
                f.Kind == 7 || ((f.Kind == 6 || f.Kind == 8) && f.Edges.Length <= 2)));
            foreach (var seed in faces)
            {
                if (!transitions.Remove(seed)) continue;
                var chain = new List<Surface> { seed };
                for (int i = 0; i < chain.Count; ++i)
                    foreach (var next in neighbors[chain[i]])
                        if (transitions.Remove(next)) chain.Add(next);
                var walls = chain.SelectMany(f => neighbors[f]).Where(n => n.Kind == 10).Distinct().ToList();
                if (walls.Count == 0) continue;
                // Prefer the creating cylinder at an interrupted drill tip.
                // At an annular step, both bore walls can have different owners.
                var owner = walls.FirstOrDefault(n => chain.Any(e => e.Feature == n.Feature)) ?? walls[0];
                var same = walls.Where(n => Coaxial(owner, n)).ToList();
                if (chain.Any(e => e.Kind == 6 || e.Kind == 8))
                {
                    if (same.Count != walls.Count) continue;
                    if (same.Count == 1 && !chain.Any(e => e.Feature == owner.Feature)) continue;
                    double diameter = 2 * same.Max(n => n.Radius);
                    if (chain.Any(e => Enumerable.Range(0, 3).Any(i => e.High[i] - e.Low[i] > diameter + 1e-6))) continue;
                }
                else if (same.Count != walls.Count && !chain.Any(e => e.Feature == owner.Feature)) continue;
                ends[owner].AddRange(chain);
                foreach (var c in same.Where(n => n != owner))
                {
                    joins[c].Add(owner);
                    joins[owner].Add(c);
                }
            }

            var seen = new HashSet<Surface>();
            var bores = new List<Bore>();
            foreach (var seed in cylinders.OrderByDescending(c => c.ClearanceCircuit.Length > 0))
            {
                if (seen.Contains(seed)) continue;
                var bore = new Bore();
                var queue = new Queue<Surface>();
                queue.Enqueue(seed);
                while (queue.Count != 0)
                {
                    var c = queue.Dequeue();
                    if (!Compatible(bore.Circuit, c.ClearanceCircuit) || !seen.Add(c)) continue;
                    bore.Add(c);
                    foreach (var end in ends[c])
                        if (Compatible(bore.Circuit, end.ClearanceCircuit)) bore.Add(end);
                    foreach (var neighbor in joins[c]) if (!seen.Contains(neighbor)) queue.Enqueue(neighbor);
                }
                // Preserve the mechanical bore as a clearance target for
                // unrelated passages. Only its own feed opens into it.
                if (plungerProfile!=null && bore.Circuit!="" && bore.Faces.Any(f=>plungerProfile.Contains(f.Id)))
                {
                    var feed=new Bore();
                    var mechanical=new Bore { PlungerFeed=feed };
                    foreach (var f in bore.Faces)
                        (plungerProfile.Contains(f.Id) ? mechanical : feed).Add(f);
                    bores.Add(feed);
                    bores.Add(mechanical);
                }
                else bores.Add(bore);
            }
            return bores;
        }

        public static List<Finding> Run(List<Surface> faces, Targets targets,
            Func<int, int, double> distanceInches, Func<bool> cancelled, Action<ScanProgress> progress)
        {
            List<Finding> unused;
            return Run(faces,faces,targets,distanceInches,cancelled,progress,out unused);
        }

        // Removing a recess may expose another gap on the very same pair
        // of holes. Rebuild both sets of bores before comparing their faces,
        // even when the recessed walls touch. A post-scan filter would lose
        // the undercut drill in that case, and could still highlight the lip.
        public static List<Finding> Run(List<Surface> drilled, List<Surface> complete, Targets targets,
            Func<int,int,double> distanceInches, Func<bool> cancelled, Action<ScanProgress> progress,
            out List<Finding> withCounterbores, HashSet<long> chamberOpenings=null,HashSet<int> plungerProfile=null)
        {
            if (cancelled()) throw new OperationCanceledException();
            bool distinct=drilled.Count!=complete.Count;
            var bores=BuildBores(drilled,plungerProfile);
            var full=distinct ? BuildBores(complete,plungerProfile) : bores;
            int total=bores.Count(b=>b.Circuit!="")+(distinct ? full.Count(b=>b.Circuit!="") : 0);
            // An isolated painted block-off can legitimately leave zero
            // eligible drilled bores when counterbores are excluded.
            if (total==0)
                throw new CircuitColorException("No color-coded passage bores were found.");
            int done=0;
            progress(new ScanProgress(ScanStage.Passages,0,total));
            Action advance=()=>progress(new ScanProgress(ScanStage.Passages,++done,total));
            var measure=distinct ? SharedDistances(distanceInches) : distanceInches;
            var pairs=Minima(bores,targets,measure,cancelled,advance,chamberOpenings);
            withCounterbores=distinct ? Minima(full,targets,measure,cancelled,advance,chamberOpenings) : pairs;
            return pairs;
        }

        internal static long FacePair(int a,int b)
        {
            return ((long)Math.Min(a,b)<<32) | (uint)Math.Max(a,b);
        }

        // Cache one local solid only. Face IDs are local, and Solid Edge's
        // minimum distance is symmetric. Lazy also retains a failed call for
        // the alternate set, without retaining the COM reader in the snapshot.
        static Func<int,int,double> SharedDistances(Func<int,int,double> measure)
        {
            var cache=new Dictionary<long,Lazy<double>>();
            return (a,b)=>{
                long key=FacePair(a,b);
                Lazy<double> value;
                if (!cache.TryGetValue(key,out value))
                    cache.Add(key,value=new Lazy<double>(()=>measure(a,b),false));
                return value.Value;
            };
        }

        static List<Finding> Minima(List<Bore> bores, Targets targets,
            Func<int,int,double> distanceInches, Func<bool> cancelled, Action advance, HashSet<long> chamberOpenings)
        {
            var rows = new List<Finding>();
            var visited = new HashSet<Bore>();
            foreach (var first in bores.Where(b=>b.Circuit!=""))
            {
                visited.Add(first);
                foreach (var other in bores)
                {
                    if (cancelled()) throw new OperationCanceledException();
                    // Each source has a recognized circuit. Skip every pair on
                    // that circuit, including separate branches without a shared
                    // edge. An unclassified bore still uses the other-hole limit.
                    if (visited.Contains(other) || first.Circuit == other.Circuit || other.PlungerFeed==first) continue;
                    double target = other.Circuit.Length == 0 ? targets.Holes : targets.Passages;
                    bool shared = first.Edges.Overlaps(other.Edges);
                    Finding minimum = null, unreadable = null;
                    foreach (var a in first.Faces)
                    {
                        foreach (var b in other.Faces)
                        {
                            if (shared && !a.Edges.Intersect(b.Edges).Any()) continue;
                            if (shared && (a.AccessWallId==b.Id || b.AccessWallId==a.Id)) continue;
                            // Keep looking for other contacts on this pair of
                            // stepped bores. A measured gap is never exempt.
                            if (shared && chamberOpenings!=null && chamberOpenings.Contains(FacePair(a.Id,b.Id))) continue;
                            double bound = shared ? 0 : BoxDistance(a, b);
                            if (!shared && bound >= (minimum == null ? target : minimum.Gap.Value)) continue;
                            if (cancelled()) throw new OperationCanceledException();
                            var row = new Finding { First = a, Second = b, Circuit = first.Circuit,
                                Other = other.Circuit.Length == 0 ? "Other" : other.Circuit, Target = target };
                            try
                            {
                                double gap = shared ? 0 : distanceInches(a.Id, b.Id);
                                if (!(gap >= 0) || double.IsInfinity(gap))
                                    throw new InvalidOperationException("Solid Edge returned an invalid distance.");
                                if (gap >= target || (minimum != null && gap >= minimum.Gap.Value)) continue;
                                row.Gap = gap;
                                row.Status = gap == 0 ? "Contact" : "Review";
                                minimum = row;
                            }
                            catch (OperationCanceledException) { throw; }
                            catch (Exception ex)
                            {
                                row.Status = "Unmeasured";
                                row.Reason = ex.Message;
                                row.LowerBound = bound;
                                if (unreadable == null || bound < unreadable.LowerBound) unreadable = row;
                            }
                        }
                    }
                    if (minimum != null || unreadable != null)
                    {
                        foreach (var row in new[] { minimum, unreadable })
                        {
                            if (row == null) continue;
                            row.FirstFaces = first.Faces.Where(f => f.Feature == row.First.Feature).ToArray();
                            row.SecondFaces = other.Faces.Where(f => f.Feature == row.Second.Feature).ToArray();
                            rows.Add(row);
                        }
                    }
                }
                // Count a passage only after checking all candidate bore pairs.
                advance();
            }
            return rows.OrderBy(r => r.Gap ?? -1).ThenBy(r => r.First.Id).ThenBy(r => r.Second.Id).ToList();
        }
    }
}
