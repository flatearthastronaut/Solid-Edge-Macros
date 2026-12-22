using System;
using System.Collections.Generic;
using System.Linq;

namespace FixtureChecker
{
    // No COM dependencies. A path must cross shared solid edges. A nearby bore,
    // or another disconnected bore of the same color, cannot complete a circuit.
    internal sealed partial class TraceEngine
    {
        readonly Inventory assembly;
        readonly Dictionary<Surface,List<Surface>> adjacent = new Dictionary<Surface,List<Surface>>();
        readonly List<IntegrityFinding> results = new List<IntegrityFinding>();
        readonly HashSet<Hardware> claimed = new HashSet<Hardware>();
        readonly HashSet<Tuple<Hardware,Surface>> inspectedGlands = new HashSet<Tuple<Hardware,Surface>>();
        readonly HashSet<Surface> relief = new HashSet<Surface>();
        string circuit;

        static bool Boundary(Surface s)
        {
            // Keep annular steps and drill bottoms. Stop at broad plate faces
            // and pocket floors, even where multiple ports share the same deck.
            return s.Kind == Surface.Plane && s.Edges.Length > 2;
        }

        TraceEngine(List<Surface> part, Inventory assembly)
        {
            this.assembly = assembly;
            var edges = new Dictionary<int,List<Surface>>();
            foreach (var s in part)
            {
                adjacent.Add(s, new List<Surface>());
                foreach (int id in s.Edges)
                {
                    List<Surface> owners;
                    if (!edges.TryGetValue(id, out owners)) edges[id] = owners = new List<Surface>();
                    foreach (var other in owners)
                    {
                        if (s == other || adjacent[s].Contains(other)) continue;
                        adjacent[s].Add(other);
                        adjacent[other].Add(s);
                    }
                    owners.Add(s);
                }
            }

            // An oversize access cut OUTSIDE a counterdrill can meet a screw
            // clearance hole. It is dry only if a distinct coaxial seat lies
            // inside its floor. The smaller seat still requires plug verification.
            foreach (var seat in part.Where(Koenig))
                foreach (var floor in adjacent[seat].Where(Boundary))
                    foreach (var collar in adjacent[floor])
                        if (collar.Radius > seat.Radius && seat.Coaxial(collar) &&
                            (collar.Mid - seat.Point).Dot(seat.Normal) < 0 &&
                            collar.Circuit == seat.Circuit)
                            relief.Add(collar);
        }

        bool Koenig(Surface f)
        {
            return f.Counterdrill && f.Diameter(.238) &&
                adjacent[f].Any(c => c.Kind == Surface.Cone &&
                    adjacent[c].Any(q => f.Coaxial(q) && q.Radius < f.Radius));
        }

        public static List<IntegrityFinding> Check(List<Surface> part, Inventory assembly,
            Func<bool> cancelled = null, Action<ScanProgress> progress = null)
        {
            var graph = new TraceEngine(part, assembly);
            var seeds = part.Where(f => f.Kind == Surface.Cylinder && f.Circuit != "" &&
                !graph.relief.Contains(f)).OrderBy(f => f.Id).ToList();
            if (seeds.Count == 0)
                throw new InvalidOperationException("No green, red, blue or violet bores found. Check the part and its face styles.");

            var seen = new HashSet<Surface>();
            var groups = new List<List<Surface>>();
            foreach (var seed in seeds)
            {
                if (!seen.Add(seed)) continue;
                var group = new List<Surface> { seed };
                for (int i=0; i<group.Count; ++i)
                {
                    if (cancelled != null && cancelled()) throw new OperationCanceledException();
                    foreach (var next in graph.adjacent[group[i]])
                        if (!Boundary(next) && !graph.relief.Contains(next) && seen.Add(next)) group.Add(next);
                }
                groups.Add(group);
            }
            for (int i=0; i<groups.Count; ++i)
            {
                if (cancelled != null && cancelled()) throw new OperationCanceledException();
                if (progress != null) progress(new ScanProgress(ScanStage.Circuits, i, groups.Count));
                var group = groups[i];
                var colors = group.Select(x => x.Circuit).Where(c => c != "").Distinct().OrderBy(x => x).ToArray();
                graph.circuit = String.Join(" + ", colors);
                bool split = groups.Any(g => g != group && g.Any(s => colors.Contains(s.Circuit)));
                graph.Trace(group, colors.Length > 1, split);
            }
            if (assembly != null)
            {
                graph.circuit = "Assembly";
                foreach (string note in assembly.Warnings.Distinct())
                    graph.Add("Review", "Component", null, note);
                graph.UnfedGlands();
            }
            if (progress != null) progress(new ScanProgress(ScanStage.Circuits, groups.Count, groups.Count));
            return graph.results;
        }

        IntegrityFinding Add(string status, string check, Surface face, string text)
        {
            var row = new IntegrityFinding { Circuit = circuit, Status = status, Check = check, Detail = text,
                First = face, Focus = face == null ? new V() : face.Point,
                Members = face == null ? new Surface[0] : new[] { face } };
            results.Add(row);
            return row;
        }

        string Supply(Surface f)
        {
            // Require the stepped entrance behind the outer diameter as well.
            if (f.Diameter(.72834646) && adjacent[f].Any(n => f.Coaxial(n) && n.Diameter(.72834646)))
                return "Hydraulic";
            if (f.Diameter(1.25) && adjacent[f].Any(p => p.Kind == Surface.Plane && !Boundary(p) &&
                adjacent[p].Any(c => c.Kind == Surface.Cone &&
                adjacent[c].Any(b => f.Coaxial(b) && b.Diameter(.80807))))) return "Air";
            return null;
        }

        void Trace(List<Surface> group, bool mixed, bool split)
        {
            var mouths = group.Where(x => adjacent[x].Any(Boundary)).ToList();
            int supplies = 0, seats = 0, transfers = 0, unknown = 0;
            var functions = new List<string>();
            foreach (var f in mouths)
            {
                string inlet = Supply(f);
                if (inlet != null)
                {
                    supplies++;
                    functions.Add(inlet + " inlet " + f.Caption);
                    Coupler(f, inlet);
                }
                else if (Koenig(f))
                {
                    seats++;
                    // In the MB-850-060 model, local X points out of the seat.
                    // The seating end is 0.3 mm from the model datum. Use the
                    // actual axial length, including for an angled counterdrill.
                    var bottom = f.Point + f.Normal * (2 * (f.Mid - f.Point).Dot(f.Normal));
                    Plug(f, "Koenig 6 mm", bottom + f.Normal * (.3/25.4));
                }
                else if (f.Diameter(.838) || f.Diameter(.682))
                {
                    seats++;
                    Sae(f);
                }
                else if (f.Diameter(.1875))
                {
                    transfers++;
                    Transfer(f);
                }
                else if (f.Diameter(.344) && adjacent[f].Any(p => p.Kind == Surface.Plane &&
                    !Boundary(p) && adjacent[p].Any(n => n.Diameter(.1875) && f.Coaxial(n))))
                {
                    transfers++;
                    AirOutlet(f);
                }
                else if (f.Kind == Surface.Cone && adjacent[f].Any(b => b.Diameter(.501)))
                {
                    transfers++;
                    Banjo(f, adjacent[f].First(b => b.Diameter(.501)));
                }
                else
                {
                    unknown++;
                    Add("Review", "Open end", f, "Unclassified opening. Check the mating component or required closure.");
                }
                if (adjacent[f].Count(Boundary) > 1)
                    Add("Review", "Breakout", f, "The opening crosses more than one exterior face. Check the seat at the edge.");
            }

            var issues = new List<string>();
            if (mixed) issues.Add("Different circuit colors meet inside the plate.");
            if (split) issues.Add("This color occurs in separate paths.");
            if (supplies == 0) issues.Add("No recognized inlet.");
            if (supplies > 1) issues.Add("Multiple supply openings.");
            if (transfers == 0) issues.Add("No recognized delivery point.");
            if (unknown != 0) issues.Add(unknown + " unclassified opening(s).");
            string status = mixed || mouths.Count == 0 ? "Error" : issues.Count > 0 ? "Review" : "Traced";
            var trace = Add(status, "Trace", group[0], String.Join(" ", issues.Concat(functions)) +
                String.Format("   /   Outlets {0}, plug seats {1}, connected plate faces {2}.", transfers, seats, group.Count));
            trace.Members = group.ToArray();
        }

        void Sae(Surface f)
        {
            bool small = f.Diameter(.682);
            string thread = small ? "5/16-24" : "7/16-20";
            string size = small ? "SAE #2" : "SAE #4";
            // Follow the annular spotface to its own tapered entry and threaded
            // bore. Never borrow a thread from a crossing drill farther in.
            var shoulders = adjacent[f].Where(s => s.Kind == Surface.Plane && !Boundary(s) &&
                adjacent[s].Any(c => c.Kind == Surface.Cone && HasTap(f, c, thread, small))).ToList();
            if (shoulders.Count != 1)
            {
                Add("Review", "Port", f, "Verify spotface, entrance and " + thread + " thread before assigning a plug.");
                return;
            }
            Plug(f, size, shoulders[0].Mid);
        }

        bool HasTap(Surface f, Surface entry, string thread, bool small)
        {
            var openings = new[] { entry }.Concat(adjacent[entry].Where(x => x.Kind == Surface.Cone));
            return openings.SelectMany(c => adjacent[c]).Any(b => b.Diameter(small ? .2674 : .3834) &&
                f.Coaxial(b) && (b.Thread ?? "").Replace(" ", "").StartsWith(thread, StringComparison.OrdinalIgnoreCase));
        }
    }
}
