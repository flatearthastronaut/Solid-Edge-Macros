using System;
using System.Collections.Generic;
using System.Linq;

namespace FixtureChecker
{
    // The error dialog receives only detached geometry and scan identities.
    // No partial measurements, hardware results or COM references are exposed.
    internal sealed class CircuitColorException : InvalidOperationException
    {
        public const string Required = "The parts cannot be checked without all circuits color coded.";
        public readonly Surface[] Missing;
        public readonly Dictionary<string,ScanLocation> Locations;
        public List<PartChoice> VisibleChoices;

        public CircuitColorException(string message, Surface[] missing=null, Dictionary<string,ScanLocation> locations=null)
            : base(message)
        {
            Missing = missing ?? new Surface[0];
            Locations = locations;
        }
    }

    internal sealed partial class TraceEngine
    {
        // A cross-drill may cut one cylindrical wall into several trimmed
        // faces. A single painted fragment is enough for that drill, provided
        // the fragments actually meet or share an intersecting face. A second
        // hole farther along the same axis is still a separate drilling.
        bool SameDrill(Surface a, Surface b)
        {
            return a.Diameter(2*b.Radius) && a.Coaxial(b) &&
                (adjacent[a].Contains(b) || ((a.Point-b.Point).Length<.00001 &&
                    adjacent[a].Any(f => !Boundary(f) && adjacent[b].Contains(f))));
        }

        // Counterbores, threaded port steps, plug seats and spotfaces open
        // onto a smaller coaxial diameter. Cones, floors and drill points
        // never enter the drill list. Do not use InferredCircuit here.
        bool Entrance(Surface wall)
        {
            if (FaceSeal(wall)!=null || Koenig(wall)) return true;
            // Only follow this physical stack of steps. A smaller coaxial
            // hole reached via another branch cannot turn this drill into
            // a counterbore. Taps can be split at a thread-depth boundary.
            var stack = new List<Surface> { wall };
            for (int i=0; i<stack.Count; ++i)
                foreach (var next in adjacent[stack[i]])
                {
                    if (stack.Contains(next) || Boundary(next) || relief.Contains(next)) continue;
                    if (next.Kind==Surface.Cylinder)
                    {
                        if (!wall.Coaxial(next)) continue;
                        if (next.Radius < wall.Radius-.00005) return true;
                    }
                    stack.Add(next);
                }
            return false;
        }

        bool FluidOpening(Surface wall)
        {
            if (FaceSeal(wall)!=null || Koenig(wall) || Supply(wall)!=null) return true;
            // Require actual SAE entrance geometry, not just a common hole
            // diameter, before flagging a disconnected unpainted circuit.
            var size = Sizes.FirstOrDefault(s => wall.Diameter(s.Spot));
            return size!=null && adjacent[wall].Any(floor => floor.Kind==Surface.Plane &&
                adjacent[floor].Any(cone => cone.Kind==Surface.Cone && EntryChains(cone,size)
                    .Any(chain => SaeAligned(wall,floor,chain.Last()) &&
                        !chain.Any(f => SaeThreadConflict(f.Thread,size.Thread)))));
        }

        static void RequireColors(List<Path> paths, List<List<Path>> networks,
            Dictionary<string,ScanLocation> locations, Func<bool> cancel, Func<CircuitColorException,bool> allowUncolored)
        {
            var missing = new List<Surface>();
            var connected = new HashSet<Path>(networks.SelectMany(n=>n));
            bool painted = false;
            foreach (var path in paths)
            {
                if (cancel != null && cancel()) throw new OperationCanceledException();
                if (path.Cap || path.ClampPort || path.Fitting) continue;
                if (path.Tube)
                {
                    // An occurrence override colors the entire run, including
                    // its bends. Ask only once for an unpainted tube.
                    if (path.Ends[0].Face.Circuit=="") missing.Add(path.Ends[0].Face);
                    else painted=true;
                    continue;
                }
                var body = path.Body;
                var walls = path.Faces.Where(f => f.Kind==Surface.Cylinder).ToList();
                // Leave unrelated unpainted holes and hardware alone. A path
                // can also be identified by an inlet, plug or face-seal seat
                // even if none of its own drills have any paint.
                if (!connected.Contains(path) && !walls.Any(body.FluidOpening)) continue;
                var drills = walls.Where(f => !body.Entrance(f)).ToList();
                var grouped = new HashSet<Surface>();
                foreach (var drill in drills)
                {
                    if (!grouped.Add(drill)) continue;
                    var run = new List<Surface> {drill};
                    for (int i=0; i<run.Count; ++i)
                        foreach (var other in drills)
                            if (!grouped.Contains(other) && body.SameDrill(run[i],other) && grouped.Add(other))
                                run.Add(other);
                    if (run.Any(f => f.Circuit.Length>0)) painted = true;
                    // An unpainted sensing tip has just one possible circuit
                    // when the aligned feed is painted. No other drilling or
                    // independent path inherits this exception.
                    else if (path.SensingColor==null || !run.Contains(path.SensingExit.Face)) missing.Add(drill);
                }
            }
            if (!painted || missing.Count!=0)
            {
                var error = new CircuitColorException(missing.Count==0 ? "No color-coded passage bores were found." :
                    String.Format("Found {0} uncolored passage drill{1}.",missing.Count,missing.Count==1?"":"s"),
                    missing.OrderBy(f=>f.Selection).ThenBy(f=>f.Id).ToArray(),locations);
                if (cancel!=null && cancel()) throw new OperationCanceledException();
                if (allowUncolored==null || !allowUncolored(error)) throw error;
                if (cancel!=null && cancel()) throw new OperationCanceledException();
            }
        }
    }
}
