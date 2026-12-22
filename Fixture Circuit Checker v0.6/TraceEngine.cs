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
        HashSet<Hardware> claimed = new HashSet<Hardware>();
        HashSet<Tuple<Hardware,Surface>> inspectedGlands = new HashSet<Tuple<Hardware,Surface>>();
        readonly HashSet<Surface> relief = new HashSet<Surface>();
        string circuit;

        readonly HashSet<Surface> exterior = new HashSet<Surface>();

        bool Boundary(Surface s)
        {
            // Keep annular steps and drill bottoms. Stop at broad plate faces
            // and pocket floors, even where multiple ports share the same deck.
            return (s.Kind == Surface.Plane && s.Edges.Length > 2) || exterior.Contains(s);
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

            // Rounded external corners may carry a drilled plug seat. Never
            // walk along that outside wall into another access opening.
            foreach (var skin in part.Where(s => s.Kind == Surface.Cylinder && s.Circuit == "" &&
                adjacent[s].Count(p => p.Kind == Surface.Plane && Boundary(p)) >= 3))
                exterior.Add(skin);
            foreach (var lip in part.Where(SharedSaeCollar)) relief.Add(lip);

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

        static string SizeOfSeat(Surface f)
        {
            if (f.Diameter(.199)) return "Koenig 5 mm";
            if (f.Diameter(.238)) return "Koenig 6 mm";
            if (f.Diameter(.278)) return "Koenig 7 mm";
            if (f.Diameter(.317)) return "Koenig 8 mm";
            if (f.Diameter(.396)) return "Koenig 10 mm";
            if (f.Diameter(.474)) return "Koenig 12 mm";
            return null;
        }

        // Keep actual feature colors intact for cross-feed checks. A copied
        // SAE port sometimes loses paint on the whole coaxial feed. Infer
        // that feed's clearance color only when the port shape and a single
        // connected color agree. Never propagate it to an unrelated hole.
        public static List<Surface> ClearanceFaces(List<Surface> faces, Func<bool> cancel)
        {
            var graph = new TraceEngine(faces,null) { placement=new Pose() };
            foreach (var path in graph.Paths(cancel).Where(p => p.Painted))
            {
                string color = ColorLabel(path.Faces.Where(f => f.Kind == Surface.Cylinder));
                if (color.Contains("+")) continue;
                foreach (var lip in path.Ends.Select(m => m.Face).Where(SaeLip))
                {
                    var floors = graph.adjacent[lip].Where(p => p.Kind == Surface.Plane && !graph.Boundary(p));
                    if (!floors.Any(p => graph.adjacent[p].Where(c => c.Kind == Surface.Cone)
                        .SelectMany(graph.SaeTaps).Any(t => SaeAligned(lip,p,t)))) continue;
                    foreach (var bore in path.Faces.Where(s => s.Circuit == "" && s.Coaxial(lip)))
                        bore.InferredCircuit = color;
                }
            }
            // Exterior corner rounds and the split, overlapping outer lips
            // of shared SAE spotfaces are not additional drilled passages.
            return faces.Where(f => !graph.exterior.Contains(f) && !graph.relief.Contains(f)).ToList();
        }

        bool Koenig(Surface f)
        {
            return SizeOfSeat(f) != null && adjacent[f].Any(c => c.Kind == Surface.Cone &&
                adjacent[c].Any(q => f.Coaxial(q) && q.Radius < f.Radius));
        }

        public static List<IntegrityFinding> Check(List<Surface> part, Inventory assembly,
            Func<bool> cancelled = null, Action<ScanProgress> progress = null)
        {
            return CheckAssembly(new Dictionary<string,List<Surface>> { { "",part } },
                new Dictionary<string,ScanLocation> { { "",new ScanLocation {
                    Placement = assembly == null ? null : assembly.Plate } } },assembly,cancelled,progress);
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

        // On an angled or interrupted entrance the bounding-box midpoint is
        // not the seat midpoint. Recover the complete inner circular end from
        // the extreme along the best-conditioned coordinate of the drill.
        static V SeatDatum(Surface f)
        {
            int j = Enumerable.Range(0,3).OrderByDescending(i => Math.Abs(f.Axis[i])).First();
            double a = f.Axis[j], edge = a > 0 ? f.High[j] : f.Low[j];
            double center = edge - Math.Sign(a)*f.Radius*Math.Sqrt(Math.Max(0,1-a*a));
            return f.Point + f.Normal*((center-f.Origin[j])/a + .3/25.4);
        }

        bool CheckSeat(Surface mouth)
        {
            var seat = Koenig(mouth) ? mouth : adjacent[mouth].Where(s => s.Kind == Surface.Plane && !Boundary(s))
                .SelectMany(s => adjacent[s]).FirstOrDefault(s => s.Radius < mouth.Radius && mouth.Coaxial(s) && Koenig(s));
            if (seat == null) return false;
            V datum = SeatDatum(seat);
            string family = SizeOfSeat(seat);
            // A mirror or part copy may lose its native hole definition. A
            // diameter by itself cannot distinguish a plug from a dowel seat.
            if (!seat.Counterdrill && (seat.NativeHole || assembly == null || !assembly.Parts.Any(p =>
                p.Family.StartsWith("Koenig ") && (p.Pose.Offset-assembly.Plate.World(datum)).Length <= Position)))
            {
                Add("Review","Open end",seat,"Possible " + family + " seat. Verify the counterdrill and required closure.");
                return true;
            }
            Plug(seat,family,datum);
            if (!seat.Counterdrill) results.Last().Detail += "  Stepped geometry and hardware used. Native type unavailable.";
            return true;
        }
    }
}
