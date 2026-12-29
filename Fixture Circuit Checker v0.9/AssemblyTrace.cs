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
            Func<CircuitColorException,bool> allowUncolored = null, bool includeHardware = true,
            List<PortRecess> recesses = null, ExternalInventory external = null,
            Func<string,Tuple<ScanLocation,List<Surface>>> readMate = null, double maxSensingDiameter=DefaultSensingDiameter,
            ExcludedPortReader readExcluded = null)
        {
            if (!(maxSensingDiameter>0) || Double.IsInfinity(maxSensingDiameter))
                throw new ArgumentOutOfRangeException("maxSensingDiameter");
            var bodies = new List<TraceEngine>();
            var used = new HashSet<Hardware>();
            var inspected = new HashSet<Tuple<Hardware,Surface>>();
            var paths = new List<Path>();
            // Keep library hardware in its existing seat/transfer checks.
            // A plug's drive socket is not a continuation of a drilled line.
            var accessories = hardware == null ? new HashSet<string>() :
                new HashSet<string>(hardware.Parts.Where(h => h.Family!="Transfer" || h.Bores.Any(Gland))
                    .Select(h => h.Name));
            var closures = hardware == null ? new HashSet<string>() :
                new HashSet<string>(hardware.Parts.Where(h => h.Ring || Hardware.IsPlug(h.Family)).Select(h => h.Name));
            foreach (var pair in parts)
            {
                if (cancel != null && cancel()) throw new OperationCanceledException();
                var location = locations[pair.Key];
                Pose pose = location.Placement ?? new Pose();
                if (!includeHardware && location.Placement != null)
                {
                    // All Visible Parts may already include plugs, rings and
                    // spacers. Identify these from detached selected data,
                    // even if the display name differs from the library file.
                    string family = location.Family;
                    if (family!="" && (family!="Transfer" || pair.Value.Any(Gland)))
                        accessories.Add(pair.Key);
                    if (Hardware.IsPlug(family) || Hardware.IsRing(family)) closures.Add(pair.Key);
                }
                var data = !includeHardware || hardware == null ? null : new Inventory { Plate=pose, Parts=hardware.Parts,
                    Unselected=hardware.Unselected, Warnings=hardware.Warnings };
                var body = new TraceEngine(pair.Value,data) { selection=pair.Key, placement=pose,
                    claimed=used, inspectedGlands=inspected, circuit="Assembly" };
                bodies.Add(body);
            }
            if (bodies.Count>0 && locations[bodies[0].selection].Placement!=null)
                IdentifyChambers(bodies,hardware,includeHardware && hardware!=null,cancel);
            foreach (var body in bodies)
            {
                if (locations[body.selection].Family=="Clamp")
                    paths.AddRange(body.ClampInlets(cancel));
                else if (!accessories.Contains(body.selection) || body.adjacent.Keys.Any(s => s.Kind==Surface.Cylinder && s.Circuit!=""))
                    paths.AddRange(body.Paths(cancel));
            }
            // A ring or plug can itself have flat faces. Never use those
            // faces as the component opposing a seal recess.
            var solids=bodies.Where(b => !closures.Contains(b.selection)).ToList();
            Join(paths,solids,cancel,hasFace);
            PairRecesses(paths,recesses,cancel);
            if (external!=null) ConnectExternal(paths,bodies,locations,external,cancel);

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
            // Inspect only reachable, unclaimed ends. A mating component that
            // was not selected can prove an interface, never bridge two paths.
            if (includeHardware && hardware!=null && readMate!=null)
                PairSealMates(networks.SelectMany(n=>n),hardware,accessories,readMate,cancel);
            // A visible body left out of the BOM can still receive fluid.
            // Look at its mounting ports only after the selected graph is fixed.
            if (readExcluded!=null) PairExcludedPorts(networks.SelectMany(n=>n),readExcluded,cancel);
            foreach (var network in networks)
                IdentifySensingOutlets(network,solids,maxSensingDiameter,hasFace,cancel);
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
                TraceNetwork(networks[i],handled,includeHardware);
            }
            if (includeHardware && hardware != null)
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
            return SaeLip(s) || Koenig(s) || (Sizes.Any(size => size.IsTap(s) || s.Diameter(size.Land)) &&
                adjacent[s].Any(t => t.Kind == Surface.Cone));
        }

        static string ColorLabel(IEnumerable<Surface> faces)
        {
            return String.Join(" + ",faces.Select(s => s.Circuit).Where(c => c != "").Distinct().OrderBy(c => c));
        }

        static string Quantity(int count, string item)
        {
            return count+" "+item+(count==1 ? "" : "s");
        }

        static void TraceNetwork(List<Path> paths, HashSet<Mouth> handled, bool includeHardware)
        {
            var faces = paths.SelectMany(p => p.Faces).ToList();
            var root = paths[0].Body;
            var main = new List<Surface>();
            var odd = new List<Surface>();
            // Preserve the physical port faces for highlighting. Supplier
            // face finishes never supply a fixture circuit name.
            foreach (var p in paths.Where(p=>(!p.ClampPort || p.SidePort) && !p.Fitting))
            {
                var cylinders = p.Faces.Where(f => f.Kind == Surface.Cylinder && f.Circuit != "").ToList();
                if (p.Tube || p.SidePort) { main.AddRange(cylinders); continue; }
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
            // Use the same full style identity on both sides of a fitting.
            // A finish suffix can distinguish two independent clamp feeds.
            string label = ColorLabel(main);
            int tubes=paths.Count(p=>p.Tube);
            if (tubes!=0 && label=="") label="Uncolored";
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
            int chambers=paths.Sum(p=>p.Chambers.Count);
            int plungers=paths.Sum(p=>p.Faces.Count(p.Body.plungerFeeds.Contains));
            // An alternate feed explains a branch ending at one component.
            // Never use it as a supply for another component or a mixed path.
            bool alternateInlet=tubes==0 && chambers==0 && paths.Count(p=>p.ClampPort)==1 &&
                paths.Any(p=>p.ExternallyPlumbed && p.Feed.Circuit==label);
            int crossings=0, terminals=chambers+plungers, supplies=0, plugs=0, unknown=0, exposed=0, stops=0, aligned=0;
            foreach (var m in paths.SelectMany(p => p.Ends))
            {
                // The fixture side owns the joint and any associated ring.
                // A confirmed inlet is a delivery, not a through passage.
                if (m.Path.ClampPort)
                {
                    ++crossings;
                    if (m.Path.Feed!=null) ++terminals;
                    else ++unknown;
                    continue;
                }
                var body = m.Path.Body;
                if (m.Path.Tube || m.Path.Fitting || (m.Peer!=null && m.Peer.Path.Fitting))
                {
                    if (m.OpenJoin) ++crossings;
                    else ++unknown;
                    ExternalJoint(m,handled,includeHardware);
                    continue;
                }
                if (m.Peer != null || m.Backing != null || m.SealMate != null)
                {
                    if (m.SealMate!=null && m.SealMate.Path.Cap) ++stops;
                    else if (m.UnverifiedFeed) ++unknown;
                    else if (m.SealMate!=null) ++terminals;
                    else if (m.OpenJoin) ++crossings;
                    else ++stops;
                    body.Joint(m,handled,includeHardware,alternateInlet);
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
                    // Even if a nearby excluded port is offset or ambiguous,
                    // the seat on the selected plate still needs its own ring.
                    if (n.ExcludedPort && includeHardware && body.assembly!=null && m.Ring!=null)
                        body.Seal(m.Face,m.Point,m.Inward,m.Ring,body.selection).Focus=m.Local;
                    ++unknown;
                    continue;
                }
                // The same cylindrical face can serve both ends of a short
                // through drill. Defer only its outlet until Joint has had
                // a chance to check the opposite seal in either walk order.
                if (m==m.Path.SensingExit) continue;
                if (includeHardware)
                    body.Endpoint(m,ref terminals,ref supplies,ref plugs,ref unknown,ref exposed,ref aligned);
                else
                {
                    // A native Koenig counterdrill is an access seat even
                    // before the installer adds its plug. A generic opening
                    // (including an SAE port) could be a feed or a fitting.
                    // Do not guess which of those will eventually be plugged.
                    var seat = body.AccessSeat(m.Face);
                    if (seat!=null && seat.Counterdrill) ++plugs;
                    else if (body.Supply(m.Face)!=null) ++supplies;
                    else
                    {
                        // An incompatible tap or entrance can be seen without
                        // hardware. Never infer a fitted plug from that shape.
                        if (!body.SaePort(m.Face,geometryOnly:true) && seat==null &&
                            m.AlignedRecess!=null && body.Supply(m.Face)==null)
                        {
                            body.ReportAlignedPort(m);
                            ++unknown;
                            ++aligned;
                        }
                        else ++terminals;
                    }
                }
            }
            int sensing=0;
            foreach (var path in paths.Where(p=>p.SensingExit!=null))
            {
                if (ReportSensingOutlet(path,includeHardware)) { ++terminals; ++sensing; }
                else ++unknown;
            }
            var issues = new List<string>();
            bool mixed = label.Contains(" + ");
            if (mixed) issues.Add("Different passage colors meet. Verify possible cross-feed.");
            if (inconsistencies != 0) issues.Add("Verify inconsistent face colors.");
            // A line can link two side ports while neither end reaches a
            // selected supply. Purchased internals cannot prove a feed.
            if (tubes>0 && terminals>=2 && unknown==0 && paths.All(p=>p.Tube || p.Fitting || p.SidePort))
                issues.Add("Only clamp ports are connected. Verify where this line receives its supply.");
            // Count only external flow ports. A joint continues a path, a plug
            // stops it and an exposed gland cannot deliver to another part.
            // A single known inlet or outlet cannot form a through path.
            bool closed = chambers+plungers==0 && paths.All(p => !p.ClampPort && p.Ends.All(m => m.OpenJoin));
            bool externalStop=alternateInlet && terminals==1 && supplies==0;
            bool dead = !externalStop && (!includeHardware || root.assembly != null) && unknown == 0 && (terminals == 0 || terminals+supplies < 2)
                && (!paths.All(p => p.Cap) || exposed != 0);
            if (closed) issues.Add("Dead end. No external openings.");
            else if (dead && !includeHardware) issues.Add("Dead end. Too few flow openings for a supply and delivery path.");
            else if (dead && exposed == 0 && terminals+supplies == 0 && plugs != 0 && stops == 0)
                issues.Add("Dead end. All external openings are plugged.");
            else if (dead) issues.Add("Dead end. No path from a supply to a delivery point.");
            else if (!externalStop && includeHardware && supplies == 0 && terminals < 2) issues.Add("No confirmed supply and delivery pair.");
            else if (sensing>0 && terminals==sensing && supplies==0)
                issues.Add("Verify the supply to the air sensing outlets.");
            if (exposed != 0) issues.Add(Quantity(exposed,"face-seal port")+" without a mate.");
            if (supplies > 1) issues.Add("Multiple supplies.");
            if (includeHardware && !dead && supplies != 0 && terminals == 0) issues.Add("No delivery found.");
            if (aligned!=0) issues.Add(Quantity(aligned,"aligned port")+" with unverified flow and sealing.");
            if (unknown>aligned) issues.Add(Quantity(unknown-aligned,"unresolved end")+".");
            var summary = String.Join(", ",Quantity(paths.Select(p => p.Body).Distinct().Count(),"part"),
                Quantity(crossings/2,"joint"),Quantity(terminals+supplies-chambers-plungers,includeHardware ? "external port" : "possible flow opening"),
                Quantity(plugs,includeHardware ? "matched plug" : "access seat"))+".";
            if (chambers>0) summary+=" "+Quantity(chambers,"piston chamber")+".";
            if (plungers>0) summary+=" "+Quantity(plungers,"plunger")+".";
            if (sensing>0) summary+=" "+Quantity(sensing,"air sensing outlet")+".";
            if (externalStop) summary="Externally plumbed component. Alternate inlet. "+summary;
            if (tubes>0) summary+=" "+Quantity(tubes,"external line")+", "+Quantity(paths.Count(p=>p.Fitting),"fitting")+".";
            if (!includeHardware) summary += " Geometry only. Hardware not checked.";
            var trace = root.Add(mixed || closed || dead ? "Error" : issues.Count == 0 ? "Traced" : "Review",
                "Trace",faces[0],issues.Count == 0 ? summary : String.Join(" ",issues)+" "+summary);
            trace.Members = faces.ToArray();
            trace.External=tubes>0;
            trace.DeadEnd = closed || dead;
        }

        void Endpoint(Mouth m,ref int terminals,ref int supplies,ref int plugs,ref int unknown,ref int exposed,ref int aligned)
        {
            var f = m.Face;
            string inlet = Supply(f);
            if (inlet != null) { ++supplies; Coupler(f,inlet); }
            else if (CheckSeat(f) || SaePort(f))
            {
                var seat = results.Last();
                if (seat.Status != "Matched") ++unknown;
                else if (seat.Check == "Fitting") ++terminals;
                else ++plugs;
            }
            else if (m.Ring != null)
            {
                if (assembly != null) Seal(f,m.Point,m.Inward,m.Ring,selection).Focus = m.Local;
                var candidate = assembly == null ? null : assembly.Unselected.FirstOrDefault(r =>
                    r.Covers(m.Point,m.Inward,m.Face.Radius,Position));
                bool missing = assembly != null && candidate == null && assembly.Warnings.Count == 0;
                string detail = missing ? "Exposed face-seal port. No mating component to seal against." :
                    candidate != null ? "Possible mate outside the selection. Check the sealing face on " + candidate.Name + "." :
                    "Cannot verify the mating surface. Inspect the full assembly.";
                var joint = Add(missing ? "Error" : "Review",m.Path.Cap ? "Block-off" : "Transfer",f,detail);
                joint.Focus = m.Local;
                joint.MissingMate = missing;
                if (missing) ++exposed;
                else ++unknown;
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
                // Preserve all specific supply, plug and seal checks above.
                // A readable ring only refines a previously unclassified end.
                if (m.AlignedRecess!=null)
                {
                    ReportAlignedPort(m);
                    ++aligned;
                }
                else Add("Review","Open end",f,"Unclassified opening. Check the mating component or required closure.");
            }
        }
    }
}
