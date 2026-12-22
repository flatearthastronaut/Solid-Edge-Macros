using System;
using System.Collections.Generic;
using System.Linq;

namespace FixtureChecker
{
    internal sealed partial class TraceEngine
    {
        public static List<IntegrityFinding> CheckAssembly(Dictionary<string,List<Surface>> parts,
            Dictionary<string,ScanLocation> locations, Inventory hardware, Func<bool> cancel, Action<ScanProgress> progress,
            Func<Surface,V,V,bool> hasFace = null, bool requireColors = false,
            Func<CircuitColorException,bool> allowUncolored = null)
        {
            var bodies = new List<TraceEngine>();
            var used = new HashSet<Hardware>();
            var inspected = new HashSet<Tuple<Hardware,Surface>>();
            var paths = new List<Path>();
            // Keep library hardware in its existing seat/transfer checks.
            // A plug's drive socket is not a continuation of a drilled line.
            var accessories = hardware == null ? new HashSet<string>() :
                new HashSet<string>(hardware.Parts.Where(h => h.Family!="Transfer" || h.Bores.Any(Gland))
                    .Select(h => h.Name));
            foreach (var pair in parts)
            {
                if (cancel != null && cancel()) throw new OperationCanceledException();
                Pose pose = locations[pair.Key].Placement ?? new Pose();
                var data = hardware == null ? null : new Inventory { Plate=pose, Parts=hardware.Parts };
                var body = new TraceEngine(pair.Value,data) { selection=pair.Key, placement=pose,
                    claimed=used, inspectedGlands=inspected, circuit="Assembly" };
                bodies.Add(body);
                if (!accessories.Contains(pair.Key) || pair.Value.Any(s => s.Kind==Surface.Cylinder && s.Circuit!=""))
                    paths.AddRange(body.Paths(cancel));
            }
            Join(paths,bodies,cancel,hasFace);

            // Flood the full physical network. A cap receives a seal check on
            // the live side only. It cannot bridge two separate fluid paths.
            var seen = new HashSet<Path>();
            var networks = new List<List<Path>>();
            foreach (var path in paths.Where(p => p.Painted).OrderBy(p => p.Cap))
            {
                if (!seen.Add(path) || (path.Cap && path.Ends[0].Peer != null && !path.Ends[0].Peer.Path.Cap &&
                    seen.Contains(path.Ends[0].Peer.Path))) continue;
                var network = new List<Path> { path };
                for (int j=0;j<network.Count;++j)
                    foreach (var end in network[j].Ends.Where(m => m.OpenJoin))
                        if (seen.Add(end.Peer.Path)) network.Add(end.Peer.Path);
                networks.Add(network);
            }
            if (requireColors) RequireColors(paths,networks,locations,cancel,allowUncolored);
            // Continuing without a colored seed cannot establish a route.
            // Keep this lack of coverage explicit even with no other findings.
            if (bodies.Count>0 && networks.Count==0)
                bodies[0].Add("Review","Component",null,"No recognized passage colors in this selection. No local clearance checks.");
            var handled = new HashSet<Mouth>();
            for (int i=0;i<networks.Count;++i)
            {
                if (cancel != null && cancel()) throw new OperationCanceledException();
                if (progress != null) progress(new ScanProgress(ScanStage.Circuits,i,networks.Count));
                TraceNetwork(networks[i],handled);
            }
            if (hardware != null)
            {
                var first = bodies[0];
                first.circuit = "Assembly";
                if (hardware.Warnings.Count != 0)
                    first.Add("Review","Component",null,hardware.Warnings.Count +
                        " component(s) could not be fully inspected. " + String.Join(" ",hardware.Warnings.Distinct()));
                first.UnfedGlands();
            }
            if (progress != null) progress(new ScanProgress(ScanStage.Circuits,networks.Count,networks.Count));
            return bodies.SelectMany(b => b.results).ToList();
        }

        // A copied tap or tiny split piece can retain the source face style
        // on an otherwise continuous drill. Isolate that discrepancy for review
        // only when supported by the actual entrance or same cylinder geometry.
        bool AccessColor(Surface s)
        {
            return (s.Diameter(.3906) || s.Diameter(.3834) || s.Diameter(.2674)) &&
                adjacent[s].Any(t => t.Kind == Surface.Cone) || SaeLip(s) || Koenig(s);
        }

        static string ColorLabel(IEnumerable<Surface> faces)
        {
            return String.Join(" + ",faces.Select(s => s.Circuit).Where(c => c != "").Distinct().OrderBy(c => c));
        }

        static void TraceNetwork(List<Path> paths, HashSet<Mouth> handled)
        {
            var faces = paths.SelectMany(p => p.Faces).ToList();
            var root = paths[0].Body;
            var main = new List<Surface>();
            var odd = new List<Surface>();
            foreach (var p in paths)
            {
                var cylinders = p.Faces.Where(f => f.Kind == Surface.Cylinder && f.Circuit != "").ToList();
                foreach (var s in cylinders)
                {
                    if (p.Body.AccessColor(s) || cylinders.Any(b => s.Circuit != b.Circuit &&
                        s.Feature == b.Feature && s.Diameter(2*b.Radius) && s.Coaxial(b) &&
                        (s.Point-b.Point).Length < .00001 && p.Body.adjacent[s].Intersect(p.Body.adjacent[b]).Any() &&
                        (new V(s.High)-new V(s.Low)).Length < (new V(b.High)-new V(b.Low)).Length))
                        odd.Add(s);
                    else main.Add(s);
                }
                // Do not discard the only color evidence on a particular part.
                if (!cylinders.Any(main.Contains)) main.AddRange(cylinders);
            }
            string label = ColorLabel(main);
            foreach (var body in paths.Select(p => p.Body)) body.circuit = label;
            int inconsistencies = 0;
            foreach (var s in odd.Where(f => !main.Any(t => f.Circuit == t.Circuit))
                .GroupBy(f => new { f.Selection,f.Circuit }).Select(g => g.First()))
            {
                var body = paths.First(p => p.Faces.Contains(s)).Body;
                var row = body.Add("Review","Color",s,s.Circuit+" on a "+label+
                    " path. Check the copied or split faces and intended circuit.");
                row.Circuit = label + " + " + s.Circuit;
                row.Focus = s.Mid;
                // Pair the suspect wall with the adjacent passage. The
                // entrance taper sometimes lies between these two cylinders.
                row.Against = body.adjacent[s].Concat(body.adjacent[s].Where(t => t.Kind==Surface.Cone)
                    .SelectMany(t => body.adjacent[t])).FirstOrDefault(t => main.Contains(t) && t.Circuit != s.Circuit);
                ++inconsistencies;
            }
            int crossings=0, terminals=0, supplies=0, plugs=0, unknown=0;
            foreach (var m in paths.SelectMany(p => p.Ends))
            {
                var body = m.Path.Body;
                if (m.Peer != null || m.Backing != null)
                {
                    if (m.OpenJoin) ++crossings;
                    body.Joint(m,handled);
                    continue;
                }
                if (m.Nearby.Count > 0)
                {
                    var n = m.Nearby.OrderBy(x => (x.Point-m.Point).Length).First();
                    bool ambiguous = m.Nearby.Count != 1 || n.Nearby.Count != 1;
                    var issue = body.Add(ambiguous ? "Review" : "Error","Connection",m.Face,ambiguous ?
                        "Multiple openings overlap. Verify the joint." :
                        String.Format("Openings do not align. Center separation {0:0.0000} in. Check position and axes.",(n.Point-m.Point).Length));
                    issue.Against = n.Face;
                    issue.Focus = m.Local;
                    ++unknown;
                    continue;
                }
                body.Endpoint(m,ref terminals,ref supplies,ref plugs,ref unknown);
            }
            var issues = new List<string>();
            bool mixed = label.Contains(" + ");
            if (mixed) issues.Add("Different passage colors meet. Verify possible cross-feed.");
            if (inconsistencies != 0) issues.Add("Verify inconsistent face colors.");
            if (supplies == 0 && terminals < 2) issues.Add("No confirmed supply and delivery pair.");
            if (supplies > 1) issues.Add("Multiple supplies.");
            if (supplies != 0 && terminals == 0) issues.Add("No delivery found.");
            if (unknown != 0) issues.Add(unknown+" unresolved end(s).");
            bool closed = paths.All(p => p.Ends.All(m => m.OpenJoin));
            if (closed) issues.Add("No external openings.");
            var trace = root.Add(mixed || closed ? "Error" : issues.Count == 0 ? "Traced" : "Review",
                "Trace",faces[0],String.Format("{0} part(s), {1} joints, {2} external port(s), {3} plug seat(s). ",
                paths.Select(p => p.Body).Distinct().Count(),crossings/2,terminals+supplies,plugs)+String.Join(" ",issues));
            trace.Members = faces.ToArray();
        }

        void Endpoint(Mouth m,ref int terminals,ref int supplies,ref int plugs,ref int unknown)
        {
            var f = m.Face;
            string inlet = Supply(f);
            if (inlet != null) { ++supplies; Coupler(f,inlet); }
            else if (CheckSeat(f))
            {
                if (results.Last().Check == "Open end") ++unknown;
                else ++plugs;
            }
            else if (SaePort(f))
            {
                if (results.Last().Check == "Fitting") ++terminals;
                else if (results.Last().Check == "Port") ++unknown;
                else ++plugs;
            }
            else if (m.Ring != null)
            {
                if (assembly != null) Seal(f,m.Point,m.Inward,m.Ring,selection).Focus = m.Local;
                Add("Review",m.Path.Cap ? "Block-off" : "Transfer",f,
                    "No mating opening in the selection. Check the external component and seal surface.").Focus = m.Local;
                ++terminals;
            }
            else if (f.Diameter(.188) && m.Flat && assembly != null && assembly.Parts.Any(h =>
                (h.Family.StartsWith("P4300") || h.Family=="Other ring") &&
                (h.Pose.Offset-(m.Point-m.Inward*.052)).Length < .05))
            {
                // An unselected air sensor can carry a modeled mating ring.
                // Diameter alone cannot prove a ring is required here.
                Seal(f,m.Point,m.Inward*(-1),"P4300","External port").Focus = m.Local;
                ++terminals;
            }
            else if (f.Diameter(.1875)) { ++terminals; Transfer(f); }
            else if (f.Diameter(.344) && adjacent[f].Any(p => p.Kind == Surface.Plane &&
                !Boundary(p) && adjacent[p].Any(n => n.Diameter(.1875) && f.Coaxial(n))))
            { ++terminals; AirOutlet(f); }
            else if (f.Kind == Surface.Cone && adjacent[f].Any(b => b.Diameter(.501)))
            { ++terminals; Banjo(f,adjacent[f].First(b => b.Diameter(.501))); }
            else
            {
                ++unknown;
                Add("Review","Open end",f,"Unclassified opening. Check the mating component or required closure.");
            }
        }
    }
}
