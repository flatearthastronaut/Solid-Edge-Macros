using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace FixtureChecker
{
    internal static class IssueArtTests
    {
        public static void Run()
        {
            string[] keys={"gap","contact","ring","mate","plug","dead","inlet",
                "breakout","color","component","review","transfer","stop","banjo",
                "connection","open","cross","piston","pistonReview","pistonMissing",null};
            foreach (Size size in new[] {new Size(86,60),new Size(150,94)})
            using (var image=new Bitmap(size.Width+12,size.Height+12))
            using (var g=Graphics.FromImage(image))
            {
                // A grid cell is painted with a pre-existing transform and
                // clip. A leaked transform would move the next row's text.
                g.TranslateTransform(2,3);
                g.SetClip(new Rectangle(0,0,size.Width+8,size.Height+6));
                g.SmoothingMode=SmoothingMode.None;
                var clip=g.ClipBounds;
                var expected=new Rectangle(6,6,size.Width,size.Height);
                var target=new Rectangle(4,3,size.Width,size.Height);
                IssueArt.Draw(g,Rectangle.Empty,"gap");
                foreach (var key in keys)
                {
                    g.Clear(Color.Transparent);
                    IssueArt.Draw(g,target,key);
                    using (var m=g.Transform)
                    {
                        if (m.OffsetX!=2 || m.OffsetY!=3 || g.ClipBounds!=clip ||
                            g.SmoothingMode!=SmoothingMode.None)
                            throw new Exception("Diagram changed graphics state: "+key);
                    }
                    int painted=0;
                    for (int y=0;y<image.Height;++y)
                        for (int x=0;x<image.Width;++x)
                        {
                            if (image.GetPixel(x,y).A==0) continue;
                            if (!expected.Contains(x,y)) throw new Exception("Diagram outside target: "+key);
                            ++painted;
                        }
                    if (painted < size.Width*size.Height/5)
                        throw new Exception("Missing or undersized issue diagram: "+key);
                }
            }
            Console.WriteLine("PASS issue diagrams fit both sizes and preserve the caller's graphics state.");
        }
    }
}
