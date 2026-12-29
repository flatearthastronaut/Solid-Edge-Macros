using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using Hammill.Automation;

namespace FixtureChecker
{
    internal static class Tests
    {
        [STAThread]
        static int Main(string[] args)
        {
            try
            {
                RuleTests.Run();
                StageTests.Run();
                PistonTests.Run();
                TurnedAccessTests.Run();
                PlungerBoreTests.Run();
                GuidanceTests.Run();
                IssueArtTests.Run();
                CheckProgress();
                CheckTopology();
                SliderTests.Run();
                PreviewTests.Geometry();
                Regression.Run();
                InterfaceTests.Run();
                SmallSealTests.Run();
                ExcludedPortTests.Run();
                SensingTests.Run();
                PortAlignmentTests.Run();
                SaeClearanceTests.Run();
                CounterboreTests.Run();
                SaePlugTests.Run();
                CircuitColorTests.Run();
                CheckDisplayIds();
                NativeThreadReaderTests.Run();
                ExternalReaderTests.Run();
                ExternalTraceTests.Run();
                ExternalClosureTests.Run();
                CheckCombined();
                Console.WriteLine("PASS independent clearance and integrity checks on shared faces.");
                if (args.Contains("-PlugAssembly", StringComparer.OrdinalIgnoreCase))
                    PlugAssemblyTests.Run();
                if (args.Contains("-PlugWindow", StringComparer.OrdinalIgnoreCase))
                {
                    Application.EnableVisualStyles();
                    WindowSmoke.PlugWindow();
                }
                if (args.Contains("-Live", StringComparer.OrdinalIgnoreCase))
                    using (new OleMessageFilter()) CheckLive();
                if (args.Contains("-Network17729", StringComparer.OrdinalIgnoreCase))
                    using (new OleMessageFilter()) Network17729Tests.Run();
                if (args.Contains("-Network18895", StringComparer.OrdinalIgnoreCase))
                    using (new OleMessageFilter()) Network18895Tests.Run();
                if (args.Contains("-Network17863", StringComparer.OrdinalIgnoreCase))
                    using (new OleMessageFilter()) Network17863Tests.Run();
                if (args.Contains("-Teeter17863", StringComparer.OrdinalIgnoreCase))
                    using (new OleMessageFilter()) Network17863Tests.TeeterBlocks();
                if (args.Contains("-Tombstone17863", StringComparer.OrdinalIgnoreCase))
                    using (new OleMessageFilter()) Network17863Tests.Tombstone();
                if (args.Contains("-Parts17863", StringComparer.OrdinalIgnoreCase))
                {
                    Application.EnableVisualStyles();
                    using (new OleMessageFilter()) WindowSmoke.Parts17863();
                }
                if (args.Contains("-Network17732", StringComparer.OrdinalIgnoreCase))
                {
                    Application.EnableVisualStyles();
                    using (new OleMessageFilter()) Network17732Tests.Run();
                }
                if (args.Contains("-Network17733", StringComparer.OrdinalIgnoreCase))
                {
                    Application.EnableVisualStyles();
                    using (new OleMessageFilter()) WindowSmoke.Network17733();
                }
                if (args.Contains("-Network18722", StringComparer.OrdinalIgnoreCase))
                {
                    Application.EnableVisualStyles();
                    using (new OleMessageFilter()) WindowSmoke.Network18722();
                }
                if (args.Contains("-Network17734", StringComparer.OrdinalIgnoreCase))
                {
                    Application.EnableVisualStyles();
                    using (new OleMessageFilter()) WindowSmoke.Network17734();
                }
                if (args.Contains("-Piston17733", StringComparer.OrdinalIgnoreCase))
                    using (new OleMessageFilter()) WindowSmoke.Piston17733();
                if (args.Contains("-Activation", StringComparer.OrdinalIgnoreCase))
                    WindowSmoke.Activation();
                bool allParts = args.Contains("-WindowAll", StringComparer.OrdinalIgnoreCase);
                bool allow = args.Contains("-WindowAllow", StringComparer.OrdinalIgnoreCase);
                bool liveWindow = allParts || allow || args.Contains("-WindowLive", StringComparer.OrdinalIgnoreCase);
                if (liveWindow || args.Contains("-Window", StringComparer.OrdinalIgnoreCase))
                {
                    Application.EnableVisualStyles();
                    WindowSmoke.Run(liveWindow,allParts,allow);
                }
                return 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        }

        static void CheckDisplayIds()
        {
            Require(SolidEdgeSource.NeedsDisplayPaint("",true,true) &&
                SolidEdgeSource.NeedsDisplayPaint("Red",false,true) &&
                !SolidEdgeSource.NeedsDisplayPaint(null,true,false) &&
                !SolidEdgeSource.NeedsDisplayPaint("",false,true),
                "Display-only paint needs a mirrored internal wall or an inherited style.");
            var owners=new Dictionary<int,SolidEdgeSource.Owner>();
            var mirror=new SolidEdgeSource.Owner { Mirrored=true, Name="Renamed mirror" };
            var thread=new SolidEdgeSource.Owner { Thread="7/16-20 UNF" };
            SolidEdgeSource.RecordOwner(owners,1,mirror,false);
            SolidEdgeSource.RecordOwner(owners,1,thread,true);
            SolidEdgeSource.RecordOwner(owners,2,thread,false);
            SolidEdgeSource.RecordOwner(owners,2,mirror,false);
            Require(owners.Values.All(o=>o.Mirrored && o.Thread==thread.Thread),
                "An overlapping feature hid mirrored geometry or thread evidence.");
            // Native signed style IDs are local to one document. Conflicting
            // triangles on a face must not hide an inherited color warning.
            const int green=-2147483612, dull=-2147483610, red=-2147483604, violet=-2147483588;
            var ids=new[]{45709,45507,45709,45906,46,47,47,47};
            var colors=new[]{green,red,green,violet,dull,red,green,red};
            var map=SolidEdgeSource.DisplayedStyles(ids.Length,ids,colors,null);
            Require(map.Count==4 && map[45709]==green && map[45507]==red &&
                map[45906]==violet && map[46]==dull && !map.ContainsKey(47),"Display paint mixed distinct faces.");
            Require(SolidEdgeSource.DisplayedStyles(1,new[]{45709},new[]{red},null)[45709]==red &&
                SolidEdgeSource.DisplayedStyles(1,ids,colors,null).Count==0 &&
                SolidEdgeSource.DisplayedStyles(ids.Length,ids,null,null).Count==0,
                "Incomplete or cross-part display data supplied a face color.");
            bool stopped=false;
            try { SolidEdgeSource.DisplayedStyles(ids.Length,ids,colors,()=>true); }
            catch (OperationCanceledException) { stopped=true; }
            Require(stopped,"Display reading ignored cancellation.");
            Console.WriteLine("PASS displayed face IDs, distinct finishes, incomplete data and cancellation.");
        }

        static Surface Example(int id, string color, int kind, double x, params int[] edges)
        {
            return new Surface { Id = id, Color = color, Kind = kind, Origin = new[] { x, 0, 0 },
                Axis = new[] { 0.0, 0, 1 }, Radius = .125, Edges = edges, Feature = "Drill",
                Low = new[] { x - .125, -.125, 0 }, High = new[] { x + .125, .125, 1 } };
        }

        static void CheckProgress()
        {
            var surfaces = new List<Surface> {
                Example(1, "Blue", 10, 0, 1, 2), Example(2, "Red", 10, .35, 3, 4),
                Example(3, null, 10, .70, 5, 6)
            };
            var updates = new List<ScanProgress>();
            int calls = 0;
            Scan.Run(surfaces, new Targets(), (a, b) => {
                // No incoming measurement can be counted as complete.
                if (updates.Last().Completed != calls++) throw new Exception("Premature progress update.");
                return .1;
            }, () => false, updates.Add);
            if (calls != 2 || updates.Any(p => p.Stage != ScanStage.Passages || p.Total != 2) ||
                !updates.Select(p => p.Completed).SequenceEqual(new[] { 0, 1, 2 }))
                throw new Exception("Progress must count complete passages, excluding other holes.");
            Console.WriteLine("PASS passage progress and completion counts.");
        }

        static void CheckTopology()
        {
            // Coaxial step through an unpainted annular floor and entrance cone.
            var floor = Example(2, null, 6, 0, 2, 3);
            floor.Low[2] = floor.High[2] = 0;
            var cone = Example(3, null, 7, 0, 3, 4);
            cone.High[2] = .02;
            var faces = new List<Surface> { Example(1, "Red", 10, 0, 1, 2), floor, cone,
                Example(4, null, 10, 0, 4, 5), Example(5, null, 10, .35, 6, 7) };
            var rows = Scan.Run(faces, new Targets(), (a,b) => a == 4 ? .12 : .2, () => false, s => {});
            if (rows.Count != 1 || rows[0].Gap != .12 || rows[0].First.Id != 4)
                throw new Exception("A stepped bore must give a single closest pair.");
            // Count comparisons with a nearby uncolored hole so this test
            // still verifies fragment grouping when same-circuit pairs are skipped.
            var split = new List<Surface> { Example(1, "Red", 10, 0, 1, 2), Example(2, "Red", 10, 0, 3, 4),
                Example(3, "Red", 10, .12, 2, 3), Example(4, null, 10, -.40, 5, 6) };
            if (Scan.Run(split, new Targets(), (a,b) => .15, () => false, s => {}).Count != 1)
                throw new Exception("A split passage must produce just one result against a nearby hole.");
            split.RemoveAt(2);
            if (Scan.Run(split, new Targets(), (a,b) => .15, () => false, s => {}).Count != 2)
                throw new Exception("Opposing blind bores must each be checked against a nearby hole.");
        }

        static void Require(bool passed, string reason)
        {
            if (!passed) throw new InvalidOperationException(reason);
        }

        static void CheckCombined()
        {
            // The same two red bores are exempt from clearance checks but
            // still require a warning when their paths are disconnected.
            var deck = Example(1, null, Surface.Plane, 0, 10, 11, 12);
            var a = Example(2, "Red", Surface.Cylinder, 0, 10, 20);
            var b = Example(3, "red", Surface.Cylinder, .4, 11, 21);
            var plate = new List<Surface> { deck, a, b };
            int calls = 0;
            Func<int,int,double> measure = (x,y) => { ++calls; return .15; };
            var limits = new Targets();
            var results = Scan.Run(plate, ClearanceResults.Envelope(limits), measure, () => false, p => { });
            var progress = new List<ScanProgress>();
            var all = TraceEngine.Check(plate, null, () => false, progress.Add);
            Require(calls == 0 && results.Count == 0, "Same-color bores entered the clearance scan.");
            Require(all.Count(x => x.Check == "Trace" && x.Status == "Review") == 2,
                "Same-color clearance exclusions hid a disconnected branch.");
            Require(CombinedScan.TraceFor(all,null)==null &&
                CombinedScan.TraceFor(all,all.First(f=>f.First==b && f.Check!="Trace")).Members.Contains(b),
                "A selected opening must trace its own branch, even if another branch has the same color.");
            Require(progress.All(p => p.Stage == ScanStage.Circuits && p.Total == 2) &&
                progress.Select(p => p.Completed).SequenceEqual(new[] { 0, 1, 2 }),
                "Per-circuit progress mixed with passage measurement counts.");

            // Run in reverse order to ensure tracing does not suppress a
            // cross-circuit contact or alter its original face references.
            b.Color = "Green";
            b.Edges[1] = 20;
            var trace = TraceEngine.Check(plate, null).Single(x => x.Check == "Trace");
            var hit = Scan.Run(plate, limits, measure, () => false, p => { }).Single();
            Require(trace.Status == "Error" && hit.Status == "Contact" && calls == 0 &&
                trace.Members.Contains(hit.First) && trace.Members.Contains(hit.Second),
                "The same cross-drill must be visible in both checks.");
            foreach (string color in new[] {"Red","Green"})
                Require(CombinedScan.Includes(hit,color) && CombinedScan.Includes(trace,color),
                    "A two-color issue disappeared under one circuit filter.");
            Require(!CombinedScan.Includes(hit,"Blue") && !CombinedScan.Includes(trace,"Blue"),
                "Filter showed another circuit's results.");
            var snapshot=new CombinedScan { Envelope=ClearanceResults.Envelope(limits), Measurements=new List<Finding>{hit} };
            Require(snapshot.At(new Targets(.125,.5)).Configured().Count==1 &&
                snapshot.At(new Targets(.501,.125))==null && snapshot.At(new Targets(.125,.501))==null,
                "Do not show a truncated cached result above a measured maximum.");
        }

        // This regression fixture is the original 17729 assembly with missing
        // links. Do not activate a document or make a change to satisfy a test.
        static void CheckLive()
        {
            var name = SolidEdgeSource.Discover(null,null).Where(p=>p.Available).Select(p=>p.Name).First(n =>
                n.StartsWith("mounting plate 17729.par:", StringComparison.OrdinalIgnoreCase));
            using (var source = new SolidEdgeSource(name))
            {
                var plate = source.Read(() => false, p => { });
                var hardware = source.ReadHardware(() => false, p => { });
                Require(hardware != null, "Open the assembly to verify its hardware.");
                Console.WriteLine("Testing {0} with {1} faces and {2} cylinders.",
                    name, plate.Count, plate.Count(f => f.Kind == Surface.Cylinder));

                // Issue native measurements only once, across the entire slider
                // range. The remaining comparisons can replay their exact values.
                var distances = new Dictionary<Tuple<int,int>,double>();
                var limits = new Targets();
                var drilled = TraceEngine.ClearanceFaces(plate,() => false);
                var scanned = Scan.Run(drilled, ClearanceResults.Envelope(limits),
                    (a,b) => distances[Tuple.Create(a,b)] = source.Distance(a,b), () => false, p => { });
                var list = TraceEngine.Check(plate, hardware);
                source.VerifyCurrent();
                CheckClearances(drilled, scanned, distances);
                CheckIntegrity(plate, hardware, list);
            }
        }

        static void CheckClearances(List<Surface> plate, List<Finding> scanned,
            Dictionary<Tuple<int,int>,double> distances)
        {
            var defaults = new ClearanceResults(new Targets(), scanned);
            var rows = defaults.Configured();
            Console.WriteLine("Clearances at .250 in = {0}, contacts = {1}, .500 in = {2}, measured face pairs = {3}.",
                rows.Count, rows.Count(r => r.Status == "Contact"), scanned.Count, distances.Count);
            Require(scanned.All(r => r.Gap.HasValue && r.Circuit != r.Other), "Unmeasured or same-color pair.");
            Require(rows.Any(r => r.Status == "Contact") && rows.Any(r => r.Status == "Review") &&
                scanned.Count > rows.Count && defaults.Below(0).Count == 0, "Unexpected clearance range.");
            Require(defaults.Below(250).Count == rows.Count && defaults.Below(500).Count == scanned.Count,
                "Slider range does not match the measured envelope.");

            // Compare both adjusted targets against independent runs on the
            // same faces. Missing cached distances fail the replay explicitly.
            foreach (var setting in new[] {new Targets(.125, .25), new Targets(.25, .125)})
            {
                var replay = Scan.Run(plate, setting, (a,b) => distances[Tuple.Create(a,b)], () => false, p => { });
                var adjusted = new ClearanceResults(setting, scanned).Configured();
                Require(replay.All(r => r.Gap.HasValue) && adjusted.Count == replay.Count &&
                    adjusted.Zip(replay, (x,y) => x.First == y.First && x.Second == y.Second &&
                        x.Gap == y.Gap && x.Target == y.Target).All(equal => equal),
                    "Independent targets returned the wrong closest pairs.");
                Console.WriteLine("Targets {0} / {1} returned {2} rows.", setting.Passages, setting.Holes, adjusted.Count);
            }
        }

        static void CheckIntegrity(List<Surface> plate, Inventory hardware, List<IntegrityFinding> list)
        {
            var traces = list.Where(f => f.Check == "Trace").ToList();
            var counts = new Dictionary<string,int> { {"Blue",19}, {"Green",52}, {"Red",66}, {"Violet",24} };
            foreach (var expected in counts)
            {
                var trace = traces.Single(x => x.Circuit == expected.Key);
                Require(trace.Members.Length == expected.Value && trace.Members.All(plate.Contains),
                    "Unexpected trace on " + expected.Key);
                Console.WriteLine("{0} {1} {2}", trace.Circuit, trace.Status, trace.Detail);
            }
            foreach (var f in list.Where(x => x.Status == "Error" || x.Status == "Review"))
                Console.WriteLine("{0} {1} {2} {3} {4}", f.Circuit, f.Status, f.Check, f.First == null ? "" : f.First.Caption, f.Detail);
            Require(list.Count(x => x.Check == "SAE #2 plug" && x.Status == "Matched") == 3 &&
                list.Count(x => x.Check == "SAE #4 plug" && x.Status == "Matched") == 7 &&
                list.Count(x => x.Check == "Koenig 6 mm plug" && x.Status == "Matched") == 3,
                "Wrong plug family or quantity.");
            Require(list.Count(x => x.Check == "Trace" && x.Status == "Traced") == 4, "Circuit count");
            Require(list.Count(x => x.Check.Contains("plug") && x.Status == "Matched") == 13, "Plug count");
            Require(list.Count(x => x.Check == "O-ring" && x.Status == "Error" && x.Detail.Contains("spacer")) == 4, "Spacer ring flags");
            Require(list.Count(x => x.Check == "O-ring" && x.Status == "Error" && x.Detail.Contains("locator")) == 2, "Locator ring flags");
            Require(list.Count(x => x.Check == "Transfer" && x.Status == "Matched") == 6, "Six aligned clamp feeds");
            Require(list.Count(x => x.Check == "Air inlet" && x.Status == "Error") == 1, "Missing air coupler");
            Require(list.Count(x => x.Status=="Error")==7 && list.Count(x => x.Status=="Review")==2, "Unanticipated issues");
            Require(list.Where(x => x.Check=="Trace").Sum(x => x.Members.Length)==161, "Unexpected connected surfaces");

            // Mutate only detached .NET values. Neither case changes a CAD
            // placement, loads a missing file or writes a document.
            foreach (var ring in hardware.Parts.Where(h => h.Family=="P4300"))
            {
                ring.Problem = null;
                ring.Center = ring.Pose.Offset + ring.Pose.Z*.026;
            }
            var repaired = TraceEngine.Check(plate, hardware);
            Require(repaired.Count(x => x.Status=="Matched" && x.Check=="O-ring")==7,
                "Six simulated repairs plus real air plunger ring");
            hardware.Parts.RemoveAll(p => p.Family == "Koenig 6 mm");
            var unplugged = TraceEngine.Check(plate, hardware);
            Require(unplugged.Count(x => x.Status=="Error" && x.Check=="Koenig 6 mm plug")==3,
                "Missing Koenig plugs including angled hole");
            Console.WriteLine("PASS live geometry with simulated seal repair and absent plugs in memory.");
        }
    }
}
