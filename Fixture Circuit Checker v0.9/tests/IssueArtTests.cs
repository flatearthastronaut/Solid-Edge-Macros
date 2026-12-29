using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;

namespace FixtureChecker
{
    internal static class IssueArtTests
    {
        static void CheckBoreColors(Bitmap image)
        {
            // Sample the lower walls, clear of the dark centers and white highlights.
            Color left=image.GetPixel(61*image.Width/256,137*image.Height/256);
            Color right=image.GetPixel(147*image.Width/256,137*image.Height/256);
            if (left.G<=Math.Max(left.R,left.B) || right.R<=Math.Max(right.G,right.B))
                throw new Exception("The checker icon needs a green left bore and a red right bore.");
        }

        static void CheckerIcon()
        {
            var assembly=typeof(CheckerWindow).Assembly;
            using (var stream=assembly.GetManifestResourceStream("FixtureChecker.Logo"))
            using (var logo=new Bitmap(stream))
                CheckBoreColors(logo);
            // Read the PNG frames directly. Framework Icon.ToBitmap can interpret
            // compressed ICO bytes as raw pixels or choose a different size.
            using (var stream=assembly.GetManifestResourceStream("FixtureChecker.Icon"))
            using (var reader=new BinaryReader(stream))
            {
                int[] sizes={16,20,24,32,40,48,64,96,128,256};
                stream.Position=4;
                if (reader.ReadUInt16()!=sizes.Length) throw new Exception("Missing checker icon sizes.");
                for (int i=0;i<sizes.Length;++i)
                {
                    stream.Position=6+16*i+8; // Byte length and offset in the ICO directory.
                    int length=reader.ReadInt32();
                    stream.Position=reader.ReadUInt32();
                    using (var frame=new MemoryStream(reader.ReadBytes(length)))
                    using (var image=new Bitmap(frame))
                    {
                        if (image.Width!=sizes[i] || image.Height!=sizes[i])
                            throw new Exception("Unexpected checker icon size.");
                        CheckBoreColors(image);
                    }
                }
            }
        }

        static void GapLabels()
        {
            var plate=new Surface { Selection="Mounting plate.par:1",Feature="Hole_96",Id=6599 };
            var second=new Surface { Selection=plate.Selection,Feature="Hole_50",Id=3835 };
            var pair=new Finding { First=plate,Second=second,Gap=.0627,Target=.25,Circuit="Red plastic",Other="Other" };
            var labels=new GapRow(pair);
            if(labels.FirstComponent!=plate.Selection || labels.SecondComponent!=plate.Selection ||
               labels.FirstFeature!=plate.Caption || labels.SecondFeature!=second.Caption ||
               labels.Distance!=.063.ToString("0.000")+" in")
                throw new Exception("A same-part gap must show the part twice and keep each drill with its face ID.");
            foreach(bool tooltip in new[]{true,false})
            {
                string text=GapRow.Describe(pair,tooltip);
                if(text.IndexOf(plate.Selection,StringComparison.Ordinal)==text.LastIndexOf(plate.Selection,StringComparison.Ordinal))
                    throw new Exception("The second occurrence is missing from copied or hovered gap details.");
            }

            // Deliberately give the two sides different owners. A display
            // that repeats First.Selection would pass every local-wall case.
            pair.First=plate.ForOccurrence("Fixture.asm:1 / Chuck.asm:2 / Part stop.par:3");
            pair.Second=second.ForOccurrence("Fixture.asm:1 / Chuck.asm:1 / Spacer.par:4");
            pair.Other="Green (dull)";
            pair.Gap=0;
            labels=new GapRow(pair);
            if(labels.FirstComponent!="Part stop.par:3" || labels.SecondComponent!="Spacer.par:4" ||
               labels.FirstFeature!=plate.Caption || labels.SecondFeature!=second.Caption ||
               labels.Distance!=0.0.ToString("0.000")+" in")
                throw new Exception("Contact row used the wrong occurrence, feature or distance.");
            string[] lines=GapRow.Describe(pair,true).Split(new[]{Environment.NewLine},StringSplitOptions.None);
            if(lines.Length!=3 || !lines[0].Contains(pair.First.Selection) || !lines[0].Contains(plate.Caption) ||
               !lines[1].Contains(pair.Second.Selection) || !lines[1].Contains(second.Caption) ||
               !lines[1].Contains(pair.Other) || !lines[2].Contains(labels.Target))
                throw new Exception("The tooltip must identify both full assembly paths, faces, circuits and target.");

            pair.Second=second.ForOccurrence("Fixture.asm:1 / Chuck.asm:1 / Part stop.par:3");
            pair.Gap=null;
            labels=new GapRow(pair);
            string copied=GapRow.Describe(pair,false);
            if(labels.FirstComponent!=labels.SecondComponent || !copied.Contains(pair.First.Selection) ||
               !copied.Contains(pair.Second.Selection) || !copied.Contains("Unmeasured"))
                throw new Exception("Duplicate nested leaf names lost their distinct paths or missing measurement.");
        }

        public static void Run()
        {
            CheckerIcon();
            Console.WriteLine("PASS green and red bores in the header and window icons.");
            GapLabels();
            Console.WriteLine("PASS gap rows identify both component occurrences, full paths and feature faces.");
            string[] keys={"gap","contact","ring","mate","plug","dead","inlet",
                "breakout","color","component","review","transfer","stop","banjo",
                "connection","open","cross","piston","pistonReview","pistonMissing",
                "threadMismatch","threadUnknown",null};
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
