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
            Require((assembly.First-new V(.02,.13,.23)).Length<1e-10 &&
                    (assembly.Second-new V(.02,.15,.23)).Length<1e-10 &&
                    (part.First-new V(a)).Length<1e-10 && (part.Second-new V(b)).Length<1e-10,
                "Both closest points must follow the occurrence, including rotation and translation.");
            Require(assembly.HasSegment(.02/.0254) && !assembly.HasSegment(null) && !assembly.HasSegment(0) &&
                !assembly.HasSegment(.125) && !new ZoomBox(a,a,null,0).HasSegment(0),
                "Contact, bounds-only zoom and inconsistent endpoints must not draw a line.");
            CheckDistanceArt();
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
            Console.WriteLine("PASS part and assembly zoom, minimum distance endpoints, line drawing, contact and stale results.");
        }

        static void CheckDistanceArt()
        {
            var size=new System.Drawing.Size(300,200);
            var a=new System.Drawing.Point(95,100);
            foreach (var b in new[] {new System.Drawing.Point(205,100),new System.Drawing.Point(95,194),a})
            {
                System.Drawing.Point corner;
                using (var image=GapOverlay.Render(size,a,b,"0.145 in",1,out corner))
                {
                    var first=image.GetPixel(a.X-corner.X,a.Y-corner.Y);
                    var second=image.GetPixel(b.X-corner.X,b.Y-corner.Y);
                    if (a==b) Require(first.R>220 && first.G>170,"Missing end-on marker.");
                    else
                    {
                        Require(first.G>200 && first.B>200 && first.R<40 &&
                            second.R>200 && second.B>200 && second.G<40,"Closest points have the wrong colors.");
                        var middle=image.GetPixel((a.X+b.X)/2-corner.X,(a.Y+b.Y)/2-corner.Y);
                        Require(middle.R>220 && middle.G>170 && middle.B<90,"No line across the actual gap.");
                    }
                }
            }
        }
    }
}
