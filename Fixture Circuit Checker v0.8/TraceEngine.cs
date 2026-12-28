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

        // A drilled, chamfered nose can have only two edges on its end
        // face, just like an internal counterbore floor. At an outlet the
        // outside chamfer recedes on the same side as the bore and leads
        // to a larger, coaxial outer wall. Stop before following the skin
        // into the mounting holes. Keep the actual opening in the trace.
        bool OutletFace(Surface plane)
        {
            if (plane.Kind!=Surface.Plane || plane.Edges.Length!=2 || adjacent[plane].Count!=2) return false;
            var bore=adjacent[plane].FirstOrDefault(f=>f.Kind==Surface.Cylinder && f.Inside);
            var chamfer=adjacent[plane].FirstOrDefault(f=>f.Kind==Surface.Cone);
            V point,inward;
            return bore!=null && chamfer!=null && EndPlane(plane,bore,out point,out inward) &&
                (chamfer.Mid-point).Dot(inward)>0 &&
                adjacent[chamfer].Any(f=>!f.Inside && f.Radius>bore.Radius && bore.Coaxial(f));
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

            foreach (var face in part.Where(OutletFace)) exterior.Add(face);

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

        // Only the clearance solver sees these subsets. Trace, color validation
        // and the physical hardware checks still use the original topology.
        public static List<Surface> ClearanceFaces(List<Surface> faces, Func<bool> cancel, bool excludeCounterbores=true)
        {
            List<Surface> all;
            var drilled=ClearanceFaces(faces,cancel,out all);
            return excludeCounterbores ? drilled : all;
        }

        public static List<Surface> ClearanceFaces(List<Surface> faces, Func<bool> cancel, out List<Surface> all)
        {
            foreach(var face in faces)
            {
                face.InferredCircuit=null;
                face.ClearanceTapId=null;
            }
            var graph = new TraceEngine(faces,null) { placement=new Pose() };
            var skip = graph.SaeEntrances(cancel);
            graph.FaceSealRecesses(skip,cancel);
            // Always retain the previous exclusions for exterior rounds and
            // dry access reliefs. Include SAE collars only in the complete set.
            // Interrupted SAE collars may touch multiple decks and resemble
            // an exterior round. Verified port geometry resolves that case.
            all = faces.Where(f => f.ClearanceTapId.HasValue || (!graph.exterior.Contains(f) &&
                (!graph.relief.Contains(f) || SaeLip(f)))).ToList();
            return skip.Count==0 ? all : all.Where(f=>!skip.Contains(f)).ToList();
        }

        void FaceSealRecesses(HashSet<Surface> skip,Func<bool> cancel)
        {
            foreach (var lip in adjacent.Keys.Where(s=>s.Kind==Surface.Cylinder))
            {
                if (cancel!=null && cancel()) throw new OperationCanceledException();
                // Quarter-inch recesses can be identified for clearance
                // without certifying the ring family. A .250 drill of the
                // same depth is ambiguous unless its own annular floor
                // steps down to a smaller concentric passage at the deck.
                bool small=lip.Diameter(.250) && lip.Inside && FaceSealDepth(lip);
                if ((!small && FaceSeal(lip)==null) ||
                    !adjacent[lip].Any(f=>f.Kind==Surface.Plane && Boundary(f))) continue;
                var floors=adjacent[lip].Where(f=>f.Kind==Surface.Plane && !Boundary(f)).ToArray();
                if (floors.Length!=1) continue;
                var floor=floors[0];
                if (small && floor.Edges.Length!=2) continue;
                if (floor.Edges.Length!=1)
                {
                    var inner=adjacent[floor].Where(f=>f!=lip).ToArray();
                    if (inner.Length!=1) continue;
                    var feed=inner[0];
                    if (!lip.Coaxial(feed) || feed.Radius>=lip.Radius || (small && !feed.Inside)) continue;
                    // If only the recess was painted, keep its one unambiguous
                    // clearance color on the feed. Never edit a CAD style or
                    // satisfy the separate requirement to paint circuit drills.
                    string color=ColorLabel(new[]{lip,floor,feed});
                    if (feed.Circuit=="" && color!="" && !color.Contains(" + ")) feed.InferredCircuit=color;
                }
                skip.Add(lip);
                skip.Add(floor);
            }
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

        // Identify the access geometry without requiring, or making any
        // assertion about, an installed plug. The full check also handles
        // copies that can only be identified from a physical occurrence.
        Surface AccessSeat(Surface mouth)
        {
            return Koenig(mouth) ? mouth : adjacent[mouth].Where(s => s.Kind == Surface.Plane && !Boundary(s))
                .SelectMany(s => adjacent[s]).FirstOrDefault(s => s.Radius < mouth.Radius && mouth.Coaxial(s) && Koenig(s));
        }

        bool CheckSeat(Surface mouth)
        {
            var seat = AccessSeat(mouth);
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
