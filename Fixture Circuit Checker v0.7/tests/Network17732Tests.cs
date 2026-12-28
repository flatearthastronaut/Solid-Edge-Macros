using System;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using Hammill.Automation;
using A = SolidEdge.Assembly.Interop;
using F = SolidEdge.Framework.Interop;

namespace FixtureChecker
{
    // Expose the detached scan only in the test assembly. Verify that the
    // actual switch and the port assertions use the very same results.
    internal sealed partial class CheckerWindow
    {
        internal CombinedScan TestSnapshot { get { return snapshot; } }
    }

    // Opt-in regression for the All Visible Parts scan that previously traced
    // the Thread_1 feature on face 1105 of three initially inactive M8 nuts.
    internal static class Network17732Tests
    {
        const string Nut = "Nut_ANSI_B18_2_4_5_M8_v6.50.par:";
        static readonly StringComparer Names = StringComparer.OrdinalIgnoreCase;

        static void Require(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }

        static void CheckDocument()
        {
            using (var scope=new ComScope())
            {
                var app=(F.Application)scope.Own(Marshal.GetActiveObject("SolidEdge.Application"));
                var doc=(object)scope.Own((object)app.ActiveDocument) as A.AssemblyDocument;
                Require(doc!=null && Names.Equals(doc.Name,"Assembly 17732.asm"),
                    "Activate Assembly 17732.asm before running this test.");
            }
        }

        static bool OnNut(Surface f)
        {
            return f!=null && f.Selection!=null && f.Selection.StartsWith(Nut,StringComparison.OrdinalIgnoreCase);
        }

        static void CheckDrills(Surface[] missing)
        {
            // Permit only the original three plate drills. If any of them
            // have since been painted, the list may be shorter or absent.
            Require(!missing.Any(OnNut),"An M8 nut triggered the uncolored drill prompt.");
            Require(missing.All(f=>f.Selection=="mounting plate 17732.par:1" &&
                (f.Id==5704 || f.Id==22258 || f.Id==22440)),"Unexpected uncolored drill on 17732.");
        }

        public static void Run()
        {
            CheckDocument();
            Console.WriteLine("17732 scanning all visible parts and hardware...");
            var elapsed=Stopwatch.StartNew();
            var scan=WindowSmoke.CheckAssemblyWindow("17732",CheckDrills);
            CheckDocument();

            var rows=scan.Integrity;
            var traces=rows.Where(r=>r.Check=="Trace").ToArray();
            var members=traces.SelectMany(r=>r.Members).ToArray();
            var threads=members.Where(f=>f.Kind==Surface.Cylinder && !String.IsNullOrWhiteSpace(f.Thread)).ToArray();
            var ports=rows.Where(r=>r.Check=="Fitting" || r.Check.StartsWith("SAE #",StringComparison.Ordinal)).ToArray();
            var gaps=scan.At(new Targets()).Configured();
            Console.WriteLine("17732 {0:0.0}s, {1} parts, {2} uncolored drills, {3} traces. Circuits: {4}",
                elapsed.Elapsed.TotalSeconds,scan.Locations.Count,scan.AllowedUncoloredDrills ?? 0,
                traces.Length,String.Join(", ",scan.Circuits));
            Console.WriteLine("SAE ports {0} ({1} matched), port reviews {2}, threaded walls {3} [{4}].",
                ports.Length,ports.Count(r=>r.Status=="Matched"),rows.Count(r=>r.Check=="Port"),
                threads.Length,String.Join(", ",threads.Select(f=>f.Thread).Distinct().Take(8)));
            Console.WriteLine("Gaps at .250 in {0} ({1} contacts), integrity errors {2}, reviews {3}.",
                gaps.Count,gaps.Count(g=>g.Status=="Contact"),rows.Count(r=>r.Status=="Error"),
                rows.Count(r=>r.Status=="Review"));
            foreach (var r in rows.Where(r=>CombinedScan.Issue(r) || r.Check=="Trace"))
                Console.WriteLine("{0} {1} {2} {3}: {4}",r.Status,r.Check,r.Circuit,
                    r.First==null ? "" : r.First.Selection+" "+r.First.Caption,r.Detail);
            // Show an example for every custom style, without restricting
            // fixture designers to the palette of an earlier assembly.
            foreach (var label in scan.Circuits.Where(c=>!System.Drawing.Color.FromName(c).IsKnownColor))
            {
                var example=members.FirstOrDefault(f=>Names.Equals(f.Circuit,label));
                Console.WriteLine("Named style {0} on {1}",label,example==null ? "no traced wall" :
                    example.Selection+" "+example.Caption);
            }

            Require(scan.Assembly && scan.HardwareChecked && scan.Locations.Count==88,
                "Expected the original 88 visible eligible parts and a full hardware scan.");
            foreach (int i in new[] {3,4,6})
            {
                string name=Nut+i;
                Require(scan.Locations.ContainsKey(name) && scan.Uncolored.Contains(name) &&
                    scan.VisibleChoices.Any(p=>Names.Equals(p.Name,name) && p.Available && p.Visible &&
                        !p.ClampPorts && p.Colors.Length==0),"Expected an ordinary, scanned M8 nut: "+name);
            }
            Require(!scan.Circuits.Contains("Thread") && !rows.Any(r=>CombinedScan.Includes(r,"Thread")),
                "Thread finish became a circuit.");
            Require(!rows.Any(r=>OnNut(r.First) || OnNut(r.Against) || (r.Members!=null && r.Members.Any(OnNut)) ||
                (r.Mate!=null && r.Mate.Name.StartsWith(Nut,StringComparison.OrdinalIgnoreCase))),
                "A nut entered the trace or hardware results.");
            Require(!scan.Measurements.Concat(scan.WithCounterbores).Any(g=>OnNut(g.First) || OnNut(g.Second)),
                "A nut entered the clearance results.");
            Require(members.Any(f=>f.Kind==Surface.Cylinder && f.Circuit!="" && scan.Circuits.Contains(f.Circuit)),
                "No colored passage wall was traced.");
            // The reported full scan has 11 matched ports. An empty list
            // must fail even if the nut findings correctly disappear.
            Require(ports.Length==11 && ports.All(p=>p.Status=="Matched" && p.First!=null && members.Contains(p.First)) &&
                threads.Any(f=>f.Thread.Contains("7/16-20")),
                "An SAE port disappeared from its trace.");
            Console.WriteLine("PASS 17732 all visible parts, including M8 nuts 3, 4 and 6 without nut findings.");
        }
    }
}
