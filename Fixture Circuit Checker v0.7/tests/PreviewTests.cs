using System;

namespace FixtureChecker
{
    internal static class PreviewTests
    {
        static void Require(bool passed, string error)
        {
            if (!passed) throw new Exception(error);
        }

        public static void Geometry()
        {
            var a = new[] {.01, .02, .03};
            var b = new[] {.03, .02, .03};
            var part = new ZoomBox(a, b, null, .1);
            Require(Math.Abs(part.Center[0] - .02) < 1e-10, "Part midpoint changed.");
            var assembly = new ZoomBox(a, b, new double[] {
                 0,1,0,0, -1,0,0,0, 0,0,1,0, .04,.12,.2,1 }, .1);
            Require(Math.Abs(assembly.Center[0] - .02) < 1e-10 &&
                    Math.Abs(assembly.Center[1] - .14) < 1e-10 &&
                    Math.Abs(assembly.Center[2] - .23) < 1e-10, "Occurrence rotation or translation failed.");
            Require(new ZoomBox(a, a, null, 0).HalfSize > 0 && part.HalfSize > .01, "Inspection range is too small.");
            var scan = new ScanLocation { Window = 17, Generation = 1, Occurrence = 42, Placement = new Pose() };
            scan.Verify(new ScanLocation { Window = 17, Generation = 1, Occurrence = 42, Placement = new Pose() });
            var parent = SolidEdgeSource.ChildName("Fixture.asm:2","Manifold.asm:1");
            var path = SolidEdgeSource.ChildName(parent,"SAE PLUG-4.par:1");
            Require(SolidEdgeSource.LeafName(path)=="SAE PLUG-4.par:1" &&
                PartPicker.PartFirst(path).StartsWith("SAE PLUG-4.par:1") && PartPicker.PartFirst(path).Contains(parent),
                "Nested part display must preserve the assembly path.");
            Require(new ScanLocation { Selection=path, Placement=new Pose() }.Family=="SAE #4",
                "The parent assembly hid the local plug name.");
            foreach (var changed in new[] {
                new ScanLocation { Window = 18, Generation = 1, Occurrence = 42, Placement = new Pose() },
                new ScanLocation { Window = 17, Generation = 2, Occurrence = 42, Placement = new Pose() },
                new ScanLocation { Window = 17, Generation = 1, Occurrence = 43, Placement = new Pose() },
                new ScanLocation { Window = 17, Generation = 1, Occurrence = 42, Branch="25/11", Placement = new Pose() },
                new ScanLocation { Window = 17, Generation = 1, Occurrence = 42,
                    Placement = new Pose { Offset = new V(0, .01, 0) } },
                new ScanLocation { Window = 17, Generation = 1, Occurrence = 42,
                    Placement = new Pose { X = new V(0,1,0), Y = new V(-1,0,0) } } })
            {
                try { scan.Verify(changed); }
                catch (InvalidOperationException) { continue; }
                throw new Exception("Stale result accepted.");
            }
            Console.WriteLine("PASS part and assembly zoom bounds, contact size and stale results.");
        }
    }
}
