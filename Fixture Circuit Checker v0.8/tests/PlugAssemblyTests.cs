using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Hammill.Automation;
using A = SolidEdge.Assembly.Interop;
using F = SolidEdge.Framework.Interop;

namespace FixtureChecker
{
    // Opt-in live check of the saved plug specimen. Do not open a file,
    // change the active document, select geometry or activate hidden parts.
    internal static class PlugAssemblyTests
    {
        const string AssemblyName = "Circuit Checker Test Assembly.asm";
        const string Plate = "Circuit Checker Test.par:1";
        const string ImportedPlug = "2_HP5ON-S_1.par:1";
        static readonly StringComparer Names = StringComparer.OrdinalIgnoreCase;
        static readonly string[] Occurrences = {
            Plate, "MB-850-050.par:1", "MB-850-060.par:1", "MB-850-070.par:1",
            "MB-850-080.par:1", "MB-850-080.par:3", "MB-850-080.par:6",
            "MB-850-080.par:7", "MB-850-080.par:8", "MB-850-080.par:9",
            "MB-850-100.par:1", "MB-850-120.par:1", ImportedPlug,
            "SAE PLUG-4.par:1", "SAE PLUG-6.par:1", "SAE PLUG-8.par:1", "SAE PLUG-10.par:1",
            "O-RING .500 OD.par:3", "O-RING_.375_OD.par:1", "O-RING 438 OD.par:1"
        };

        // A count alone could miss a seat and double-count one of the six
        // nominally identical 8 mm plugs. Check each opening on the test plate.
        static readonly Dictionary<int,string> Plugs = new Dictionary<int,string> {
            {133,"Koenig 5 mm"}, {277,"Koenig 6 mm"}, {349,"Koenig 7 mm"},
            {421,"Koenig 8 mm"}, {493,"Koenig 10 mm"}, {565,"Koenig 12 mm"},
            {789,"SAE #2"}, {1866,"Koenig 8 mm"},
            {861,"SAE #4"}, {2017,"Koenig 8 mm"},
            {933,"SAE #6"}, {2175,"Koenig 8 mm"},
            {1005,"SAE #8"}, {2357,"Koenig 8 mm"},
            {1625,"SAE #10"}, {2535,"Koenig 8 mm"}
        };
        static readonly int[] Seals = {213,645,717};
        // Each group is a separate dead end, even when the paint is shared.
        // The final three pairs are a face seal and its own blind feed wall.
        static readonly int[][] Branches = {
            new[] {133}, new[] {277}, new[] {349}, new[] {421}, new[] {493}, new[] {565},
            new[] {789,1866}, new[] {861,2017}, new[] {933,2175}, new[] {1005,2357}, new[] {1625,2535},
            new[] {213,221}, new[] {645,653}, new[] {717,725}
        };

        static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        static bool SameNames(IEnumerable<string> actual, string[] expected)
        {
            return actual.OrderBy(n=>n,Names).SequenceEqual(expected.OrderBy(n=>n,Names),Names);
        }

        static void CheckDocument(F.Application application)
        {
            using (var scope=new ComScope())
            {
                var doc=(object)scope.Own((object)application.ActiveDocument) as A.AssemblyDocument;
                Require(doc!=null && Names.Equals(doc.Name,AssemblyName),"Activate "+AssemblyName+" first.");
                var parts=(A.Occurrences)scope.Own(doc.Occurrences);
                var names=new List<string>();
                for (int i=1;i<=parts.Count;i++)
                using (var item=new ComScope())
                {
                    var part=(A.Occurrence)item.Own(parts.Item(i));
                    Require(part.Visible && part.Activate,"The reference specimen requires visible, active hardware: "+part.Name);
                    names.Add(part.Name);
                }
                Require(SameNames(names,Occurrences),"Expected the original plate, 16 plugs and three rings.");
            }
        }

        static int Seat(IntegrityFinding row)
        {
            Require(row.First!=null && Names.Equals(row.First.Selection,Plate),
                "Expected the "+row.Check+" face on "+Plate+".");
            return row.First.Id;
        }

        static void CheckResults(CombinedScan scan, bool allVisible, string[] eligible)
        {
            string mode=allVisible ? "All Visible Parts" : "Default selection";
            Require(scan.Assembly && !scan.AllowedUncoloredDrills.HasValue &&
                SameNames(scan.Locations.Keys,allVisible ? eligible : new[] {Plate}),
                mode+" did not read the expected occurrences with strict color checks.");
            if (allVisible)
                Require(scan.VisibleChoices!=null && SameNames(scan.VisibleChoices
                    .Where(p=>p.Available && p.Visible).Select(p=>p.Name),eligible),
                    "All Visible Parts did not include every eligible single solid.");

            var rows=scan.Integrity;
            var plugs=rows.Where(CombinedScan.IsPlug).ToArray();
            var rings=rows.Where(r=>r.Check=="O-ring").ToArray();
            var transfers=rows.Where(r=>r.Check=="Transfer").ToArray();
            var traces=rows.Where(r=>r.Check=="Trace").ToArray();
            Console.WriteLine("{0}: {1} selected, {2} matched plugs, {3} matched rings, {4} transfer errors, {5} trace errors.",
                mode,scan.Locations.Count,plugs.Count(r=>r.Status=="Matched"),rings.Count(r=>r.Status=="Matched"),
                transfers.Count(r=>r.Status=="Error"),traces.Count(r=>r.Status=="Error"));
            foreach (var expected in Plugs)
                Require(plugs.Count(r=>Seat(r)==expected.Key && r.Status=="Matched" && r.Check==expected.Value+" plug")==1,
                    mode+" expected one matched "+expected.Value+" plug at face "+expected.Key+".");
            Require(plugs.Length==16 && !rows.Any(r=>r.Check=="Port" || r.Check=="Open end"),
                mode+" produced a duplicate plug or an unclassified opening.");
            Require(rows.Count(r=>r.Status=="Error")==17 && rows.Count(r=>r.Status=="Review")==1 &&
                rows.Any(r=>r.Check=="Component" && r.Status=="Review" && Seat(r)==789 && r.Detail.Contains(ImportedPlug)),
                mode+" expected only the invalid #2 solid for review and 17 errors.");

            // Matching a ring proves neither a mating part nor an open path.
            // Require independent outcomes at the same three physical ports.
            Require(rings.Length==3 && transfers.Length==3,mode+" expected three face seals and three mating checks.");
            foreach (int id in Seals)
            {
                Require(rings.Count(r=>Seat(r)==id && r.Status=="Matched")==1,mode+" missing ring match on face "+id+".");
                Require(transfers.Count(r=>Seat(r)==id && r.Status=="Error" && r.MissingMate && r.Against==null)==1,
                    mode+" missing unmatched mating port error on face "+id+".");
            }

            Require(traces.Length==Branches.Length && traces.All(t=>t.Status=="Error" && t.DeadEnd && t.Members!=null),
                mode+" expected 11 wholly plugged and three blind face-seal trace errors.");
            var anchors=new HashSet<int>(Branches.SelectMany(b=>b));
            var actual=traces.Select(t=>t.Members.Where(f=>Names.Equals(f.Selection,Plate) && anchors.Contains(f.Id))
                .Select(f=>f.Id).OrderBy(id=>id).ToArray()).ToArray();
            foreach (var branch in Branches)
                Require(actual.Count(ids=>ids.SequenceEqual(branch))==1,
                    mode+" lost, duplicated or merged the path at faces "+String.Join(", ",branch)+".");
            Console.WriteLine("PASS "+mode+" verified the 16 plug seats, three seals, three missing mates and 14 dead ends.");
        }

        public static void Run()
        {
            using (new OleMessageFilter())
            using (var scope=new ComScope())
            {
                var app=(F.Application)scope.Own(Marshal.GetActiveObject("SolidEdge.Application"));
                CheckDocument(app);
                var choices=SolidEdgeSource.Discover(()=>false,null);
                var visible=choices.Where(p=>p.Available && p.Visible).ToArray();
                // Solid Edge reports the original #2 as an invalid solid.
                // Its occurrence still participates in the hardware checks.
                var eligible=Occurrences.Where(n=>n!=ImportedPlug).ToArray();
                Require(SameNames(visible.Select(p=>p.Name),eligible) &&
                    choices.Any(p=>p.Name==ImportedPlug && !p.Available && p.Reason.Contains("Invalid solid")),
                    "Expected 19 eligible solids and the imported #2 with invalid body.");
                var defaults=visible.Where(p=>p.Colors.Length>0).Select(p=>p.Name).ToArray();
                Require(SameNames(defaults,new[] {Plate}),"Only the test plate should have detected circuit colors.");
                foreach (bool allVisible in new[] {false,true})
                {
                    CheckDocument(app);
                    // Pass the same initial choice twice. The bulk path must
                    // rediscover visible occurrences rather than trust the input.
                    var scan=CombinedScan.Read(defaults,new Targets(),()=>false,null,allVisible);
                    CheckDocument(app);
                    CheckResults(scan,allVisible,eligible);
                }
            }
        }
    }
}
