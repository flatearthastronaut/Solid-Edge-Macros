using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows.Forms;
using Hammill.Automation;

namespace FixtureInspector
{
    internal static class Tests
    {
        static void Require(bool ok, string note)
        {
            if (!ok) throw new Exception(note);
        }

        [STAThread]
        public static int Main(string[] args)
        {
            try
            {
                Application.EnableVisualStyles();
                using (new OleMessageFilter())
                {
                    if (args.Contains("-window")) WindowSmoke.Run();
                    else if (args.Contains("-live")) Live();
                    else Offline();
                }
                Console.WriteLine("PASS");
                return 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        }

        static void Live()
        {
            var name = SolidEdgeSource.ListParts().First(n => n.StartsWith("mounting plate 17729.par:", StringComparison.OrdinalIgnoreCase));
            using (var source = new SolidEdgeSource(name))
            {
                var plate = source.Read(null,null);
                var hardware = source.ReadHardware(null,null);
                var list = TraceEngine.Check(plate, hardware);
                source.VerifyCurrent();
                foreach (var f in list.OrderBy(x => x.Circuit))
                    Console.WriteLine("{0} {1} {2} {3} {4}", f.Circuit, f.Status, f.Check, f.First == null ? "" : f.First.Caption, f.Detail);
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
        static void Offline() { Regression.Run(); }
    }
}
