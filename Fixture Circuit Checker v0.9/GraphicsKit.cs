using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace FixtureChecker
{
    // Draw at the size requested by the control. No symbol fonts, external
    // resources or file handles are needed. Each returned image belongs to
    // the caller, which can reuse it until the owning window is disposed.
    internal static class GraphicsKit
    {
        static readonly Color Ink = Color.FromArgb(28, 53, 66);
        static readonly Color Teal = Color.FromArgb(0, 104, 109);
        static readonly Color Steel = Color.FromArgb(103, 132, 145);
        static readonly Color Paper = Color.FromArgb(245, 249, 250);
        static readonly Color Water = Color.FromArgb(168, 235, 236);
        static readonly Color Orange = Color.FromArgb(255, 170, 55);

        // Use a common logical canvas for each family. Oversampling helps the
        // thin diagonals and arc ends stay legible even on a 16-pixel button.
        static Bitmap Paint(int w, int h, float logicalWidth, float logicalHeight,
                            Color background, Action<Graphics> draw)
        {
            if (w < 1 || h < 1) throw new ArgumentOutOfRangeException("Image dimensions");
            const int factor = 3;
            using (var large = new Bitmap(w*factor, h*factor, PixelFormat.Format32bppPArgb))
            {
                using (Graphics g = Graphics.FromImage(large))
                {
                    g.Clear(background);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    float scale = Math.Min(large.Width / logicalWidth, large.Height / logicalHeight);
                    g.TranslateTransform((large.Width-logicalWidth*scale)/2, (large.Height-logicalHeight*scale)/2);
                    g.ScaleTransform(scale, scale);
                    draw(g);
                }
                var result = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
                try
                {
                    using (Graphics g = Graphics.FromImage(result))
                    using (var sampling = new ImageAttributes())
                    {
                        // Mirror the edges of opaque tiles during resampling so
                        // the edge pixels never acquire a dark transparent rim.
                        sampling.SetWrapMode(WrapMode.TileFlipXY);
                        g.CompositingMode = CompositingMode.SourceCopy;
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        g.DrawImage(large, new Rectangle(0,0,w,h), 0,0,large.Width,large.Height,
                            GraphicsUnit.Pixel, sampling);
                    }
                    return result;
                }
                catch { result.Dispose(); throw; }
            }
        }

        static Pen Stroke(Color color, float width)
        {
            return new Pen(color, width) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
        }

        static PointF[] Points(params float[] xy)
        {
            var points = new PointF[xy.Length/2];
            for (int i=0; i<points.Length; ++i) points[i] = new PointF(xy[2*i], xy[2*i+1]);
            return points;
        }

        static HatchBrush SectionHatch()
        {
            return new HatchBrush(HatchStyle.ForwardDiagonal,Color.FromArgb(167,197,206),
                Color.FromArgb(219,234,240));
        }

        // A small section through the plate, using the same water, steel and
        // amber wall as the expanded gap diagram. The right drill is shown
        // from the side when its axis is perpendicular to the left one.
        static void BoreGap(Graphics g,bool perpendicular)
        {
            using(var plate=SectionHatch())
            using(var border=new Pen(Steel,1))
            using(var wall=new SolidBrush(Orange))
            using(var passage=new SolidBrush(Water))
            using(var edge=new Pen(Ink,1.25f))
            using(var arrow=new SolidBrush(Ink))
            {
                g.FillRectangle(plate,1,2,32,18);
                g.DrawRectangle(border,1,2,32,18);
                g.FillEllipse(passage,3,5,12,12);
                g.DrawEllipse(edge,3,5,12,12);
                if(perpendicular)
                {
                    var drill=Points(19,3, 30,3, 30,16, 24.5f,19, 19,16);
                    g.FillPolygon(Brushes.White,drill);
                    g.DrawPolygon(edge,drill);
                    g.FillEllipse(Brushes.LightSteelBlue,19,1,11,4);
                    g.DrawEllipse(edge,19,1,11,4);
                }
                else
                {
                    g.FillEllipse(Brushes.White,19,5,12,12);
                    g.DrawEllipse(edge,19,5,12,12);
                }
                g.FillRectangle(wall,15.7f,4,2.6f,14);
                g.DrawLine(edge,6,11,14,11);
                g.DrawLine(edge,20,11,28,11);
                g.FillPolygon(arrow,Points(15,11,10,8.5f,10,13.5f));
                g.FillPolygon(arrow,Points(19,11,24,8.5f,24,13.5f));
            }
        }

        // Section through a small open sensing tip. The three short strokes
        // fan out above the face so the air outlet stays visibly open.
        static void SensingOrifice(Graphics g)
        {
            using(var metal=SectionHatch())
            using(var cut=new Pen(Ink,1.2f))
            using(var air=new SolidBrush(Water))
            using(var jet=Stroke(Teal,1.8f))
            {
                g.FillRectangle(air,10,8,14,13);
                foreach(var side in new[]{Points(1,8,15,8,15,13,10,16,10,21,1,21),
                    Points(33,8,19,8,19,13,24,16,24,21,33,21)})
                {
                    g.FillPolygon(metal,side);
                    g.DrawPolygon(cut,side);
                }
                g.DrawLine(jet,17,5,17,1);
                g.DrawLine(jet,13,5.5f,9.5f,2.5f);
                g.DrawLine(jet,21,5.5f,24.5f,2.5f);
            }
        }

        // A round cord has a soft highlight along the top of its curved
        // surface. Layer progressively narrower strokes toward the light,
        // leaving the center transparent on both tab backgrounds.
        static void ORing(Graphics g,Color ink)
        {
            bool light=ink.GetBrightness()>.8f;
            Color shade=light ? Color.FromArgb(46,136,141) : Color.FromArgb(6,32,40);
            Color middle=light ? Color.FromArgb(158,218,220) : Color.FromArgb(13,82,90);
            Color glint=light ? Color.White : Color.FromArgb(156,232,229);
            using(var outside=new Pen(shade,5.2f))
            using(var body=new Pen(middle,3.9f))
            using(var gleam=new LinearGradientBrush(new PointF(3,4),new PointF(20,18),glint,middle))
            using(var shine=new Pen(gleam,1.65f))
            {
                g.DrawEllipse(outside,3.25f,6.3f,17.5f,11.4f);
                g.DrawEllipse(body,3.05f,5.95f,17.5f,11.4f);
                g.DrawEllipse(shine,2.9f,5.4f,17.5f,11.4f);
            }
        }

        public static Bitmap Icon(string key, int size, Color ink)
        {
            if(key=="betweenCircuits" || key=="otherHoles" || key=="outlet")
                return Paint((int)Math.Round(size*34.0/22),size,34,22,Color.Transparent,
                    g=>{ if(key=="outlet") SensingOrifice(g); else BoreGap(g,key=="otherHoles"); });
            return Paint(size,size,24,24,Color.Transparent,delegate(Graphics g)
            {
                using (Pen p = Stroke(ink,size <= 16 ? 2.3f : 2.05f))
                using (var fill = new SolidBrush(ink))
                {
                    switch (key)
                    {
                        case "load":
                            g.DrawLines(p,Points(2,19, 2,5, 9,5, 12,8, 19,8, 19,11));
                            g.DrawPolygon(p,Points(2,19, 5,11, 22,11, 19,19));
                            break;
                        case "scan":
                            g.DrawEllipse(p,2,2,20,20);
                            g.FillPolygon(fill,Points(9,6.8f, 17.2f,12, 9,17.2f));
                            break;
                        case "stop":
                            g.DrawEllipse(p,2,2,20,20);
                            g.FillRectangle(fill,8,8,8,8);
                            break;
                        case "restore":
                            g.DrawLines(p,Points(3,9, 3,3, 9,3));
                            g.DrawLines(p,Points(15,3, 21,3, 21,9));
                            g.DrawLines(p,Points(3,15, 3,21, 9,21));
                            g.DrawLines(p,Points(15,21, 21,21, 21,15));
                            g.DrawLine(p,8,12,16,12);
                            break;
                        case "reset":
                            g.DrawArc(p,3,3,18,18,164,-322);
                            g.DrawLines(p,Points(2.5f,3, 3,9.5f, 9.5f,9));
                            break;
                        case "overview":
                            g.FillRectangle(fill,2,2,9,9);
                            g.DrawRectangle(p,14,3,7,7);
                            g.DrawRectangle(p,3,14,7,7);
                            g.DrawRectangle(p,14,14,7,7);
                            break;
                        case "table":
                            g.DrawRectangle(p,2,4,20,16);
                            g.DrawLine(p,2,9,22,9);
                            g.DrawLine(p,2,14.5f,22,14.5f);
                            g.DrawLine(p,9,9,9,20);
                            break;
                        case "clearance":
                            g.DrawEllipse(p,1.8f,11,8,8);
                            g.DrawEllipse(p,14.2f,11,8,8);
                            g.DrawLine(p,3,5.5f,21,5.5f);
                            g.DrawLines(p,Points(6,2.5f, 2,5.5f, 6,8.5f));
                            g.DrawLines(p,Points(18,2.5f, 22,5.5f, 18,8.5f));
                            break;
                        case "integrity":
                            g.DrawEllipse(p,2,9,6,6);
                            g.DrawEllipse(p,16,2,6,6);
                            g.DrawEllipse(p,16,16,6,6);
                            g.DrawLines(p,Points(16,5, 12,5, 12,19, 16,19));
                            g.DrawLine(p,8,12,12,12);
                            break;
                        case "highlight":
                            g.DrawPolygon(p,Points(10,3, 12.5f,10, 19,12.5f, 12.5f,15, 10,22, 7.5f,15, 1.5f,12.5f, 7.5f,10));
                            g.DrawLine(p,19,2,19,7);
                            g.DrawLine(p,16.5f,4.5f,21.5f,4.5f);
                            break;
                        case "trace":
                            g.DrawEllipse(p,2,14,7,7);
                            g.DrawLines(p,Points(9,17.5f, 12,17.5f, 12,6.5f, 21,6.5f));
                            g.DrawLines(p,Points(17,2.5f, 21,6.5f, 17,10.5f));
                            break;
                        case "filter":
                            g.DrawPolygon(p,Points(2,4, 22,4, 14,13, 14,19, 10,21, 10,13));
                            break;
                        case "error":
                            g.DrawPolygon(p,Points(8,2, 16,2, 22,8, 22,16, 16,22, 8,22, 2,16, 2,8));
                            g.DrawLine(p,8,8,16,16);
                            g.DrawLine(p,8,16,16,8);
                            break;
                        case "review":
                            g.DrawPolygon(p,Points(12,2, 22.5f,21, 1.5f,21));
                            g.DrawLine(p,12,9,12,13);
                            g.FillEllipse(fill,10.5f,15.5f,3,3);
                            break;
                        case "ok":
                            g.DrawEllipse(p,2,2,20,20);
                            g.DrawLines(p,Points(6.5f,12, 10.5f,16, 17.5f,8.5f));
                            break;
                        case "plug":
                            g.DrawPolygon(p,Points(4,5, 6,3, 18,3, 20,5, 20,9, 4,9));
                            g.DrawLines(p,Points(7,9, 7,18, 9,21, 15,21, 17,18, 17,9));
                            g.DrawLine(p,7,14,17,12);
                            g.DrawLine(p,7,18,17,16);
                            break;
                        case "external":
                            // A raised hose with a ferrule at each end.
                            g.DrawArc(p,4,3,16,16,180,180);
                            foreach(int x in new[]{4,20})
                            {
                                g.DrawLine(p,x,11,x,15);
                                g.DrawRectangle(p,x-2.5f,15,5,4);
                                g.DrawLine(p,x,19,x,22);
                            }
                            break;
                        case "seal":
                            ORing(g,ink);
                            break;
                        case "recess":
                            g.DrawLines(p,Points(1,4, 5,4, 5,11, 9,11, 9,21, 1,21));
                            g.DrawLines(p,Points(23,4, 19,4, 19,11, 15,11, 15,21, 23,21));
                            break;
                        case "threads":
                            g.DrawRectangle(p,4,2,16,5);
                            g.DrawLines(p,Points(7,7, 7,19, 10,22, 14,22, 17,19, 17,7));
                            for (int y=12;y<=20;y+=4) g.DrawLine(p,6,y,18,y-3);
                            break;
                        case "inlet":
                            g.DrawLines(p,Points(3,14, 3,20, 21,20, 21,14));
                            g.DrawLine(p,12,2,12,15);
                            g.DrawLines(p,Points(7,10, 12,15, 17,10));
                            break;
                        case "zoom":
                            g.DrawEllipse(p,2,2,15,15);
                            g.DrawLine(p,15,15,22,22);
                            g.DrawLine(p,6.5f,9.5f,12.5f,9.5f);
                            g.DrawLine(p,9.5f,6.5f,9.5f,12.5f);
                            break;
                        case "part":
                            g.DrawPolygon(p,Points(2,8, 7,3, 22,3, 22,15, 17,20, 2,20));
                            g.DrawLines(p,Points(2,8, 17,8, 22,3));
                            g.DrawLine(p,17,8,17,20);
                            g.DrawEllipse(p,6.5f,11,6,6);
                            break;
                        case "assembly":
                            g.DrawPolygon(p,Points(12,2, 22,7, 12,12, 2,7));
                            g.DrawLines(p,Points(2,12, 12,17, 22,12));
                            g.DrawLines(p,Points(2,17, 12,22, 22,17));
                            break;
                        case "help":
                            g.DrawEllipse(p,2,2,20,20);
                            g.DrawArc(p,8.5f,6,7,6,185,255);
                            g.DrawLine(p,12.5f,12,12,13.5f);
                            g.FillEllipse(fill,10.5f,16,3,3);
                            break;
                        case "contact":
                            g.DrawEllipse(p,2,9,10,10);
                            g.DrawEllipse(p,12,9,10,10);
                            g.DrawLine(p,12,2,12,6.5f);
                            g.DrawLine(p,5.5f,4,8,6.5f);
                            g.DrawLine(p,18.5f,4,16,6.5f);
                            break;
                        case "expand":
                            g.DrawLines(p,Points(4,8,12,16,20,8));
                            break;
                        case "collapse":
                            g.DrawLines(p,Points(4,16,12,8,20,16));
                            break;
                        case "back":
                            g.DrawLine(p,21,12,3,12);
                            g.DrawLines(p,Points(10,5, 3,12, 10,19));
                            break;
                        case "arrow":
                            g.DrawLine(p,3,12,21,12);
                            g.DrawLines(p,Points(14,5, 21,12, 14,19));
                            break;
                        case "slider":
                            g.DrawLine(p,2,7,5,7);
                            g.DrawEllipse(p,5,4,6,6);
                            g.DrawLine(p,11,7,22,7);
                            g.DrawLine(p,2,17,13,17);
                            g.DrawEllipse(p,13,14,6,6);
                            g.DrawLine(p,19,17,22,17);
                            break;
                        case "info":
                        default:
                            g.DrawEllipse(p,2,2,20,20);
                            g.FillEllipse(fill,10.5f,5.5f,3,3);
                            g.DrawLines(p,Points(10,11, 12,11, 12,17));
                            g.DrawLine(p,9.5f,17,14.5f,17);
                            break;
                    }
                }
            });
        }

        // These diagrams are visual legends. They deliberately omit specific
        // port tolerances, thread pitches, and seal sizes from the artwork.
        public static Bitmap Sketch(string key, int width, int height)
        {
            return Paint(width,height,205,96,Paper,delegate(Graphics g)
            {
                switch (key)
                {
                    case "gap": Gap(g); break;
                    case "seal": Seal(g); break;
                    case "plug": Plug(g); break;
                    case "trace": Trace(g); break;
                    default: throw new ArgumentException("Unknown sketch", "key");
                }
            });
        }

        // Opposite hatch angles separate the spacer and plate at the joint.
        // Clip the hatch in logical coordinates so its spacing scales with DPI.
        static void Material(Graphics g, int direction, params float[] xy)
        {
            var outline = Points(xy);
            using (var path = new GraphicsPath())
            using (var metal = new LinearGradientBrush(new Point(0,0),new Point(0,96),
                       Color.FromArgb(234,242,245),Color.FromArgb(194,213,222)))
            using (Pen edge = Stroke(Steel,1.25f))
            using (Pen hatch = Stroke(Color.FromArgb(82,122,150,161),.9f))
            {
                path.AddPolygon(outline);
                g.FillPath(metal,path);
                if (direction != 0)
                {
                    GraphicsState saved = g.Save();
                    g.SetClip(path,CombineMode.Intersect);
                    for (int x = -96; x <= 301; x += 9)
                        g.DrawLine(hatch,x,0,x+direction*96,96);
                    g.Restore(saved);
                }
                g.DrawPath(edge,path);
            }
        }

        static void Gap(Graphics g)
        {
            Material(g,0, 9,36, 16,29, 189,29, 196,36, 196,81, 189,88, 16,88, 9,81);
            using (var border = Stroke(Ink,1.4f))
            using (var arrow = new SolidBrush(Ink))
            using (var center = Stroke(Color.FromArgb(150,255,255,255),1))
            using (var label = new Font("Segoe UI",13,FontStyle.Bold,GraphicsUnit.Pixel))
            using (var format = new StringFormat { Alignment = StringAlignment.Center })
            {
                foreach (int x in new[] {44,161})
                {
                    Color bore = x == 44 ? Color.FromArgb(16,145,91) : Color.FromArgb(207,63,59);
                    using (var fill = new SolidBrush(bore))
                        g.FillEllipse(fill,x-22,36,44,44);
                    g.DrawEllipse(border,x-22,36,44,44);
                    g.DrawLine(center,x-10,58,x+10,58);
                    g.DrawLine(center,x,48,x,68);
                }
                // Witness lines terminate at the nearest walls, not the axes.
                g.DrawLine(border,66,17,66,58);
                g.DrawLine(border,139,17,139,58);
                g.DrawLine(border,66,21,139,21);
                g.FillPolygon(arrow,Points(66,21, 75,17.5f, 75,24.5f));
                g.FillPolygon(arrow,Points(139,21, 130,17.5f, 130,24.5f));
                g.DrawString(".250\"",label,arrow,new PointF(102.5f,1),format);
            }
        }

        static void Flow(Graphics g, float x, float y, float angle)
        {
            GraphicsState saved = g.Save();
            g.TranslateTransform(x,y);
            g.RotateTransform(angle);
            using (var fill = new SolidBrush(Teal))
            {
                g.FillRectangle(fill,-9,-1.25f,11,2.5f);
                g.FillPolygon(fill,Points(9,0, 0,-5, 0,5));
            }
            g.Restore(saved);
        }

        static void Seal(Graphics g)
        {
            using (var fluid = new SolidBrush(Water))
                g.FillPolygon(fluid,Points(92,8, 113,8, 113,33, 124,33, 124,48, 120,48, 120,88,
                    85,88, 85,48, 81,48, 81,33, 92,33));
            Material(g,1, 25,8, 92,8, 92,33, 61,33, 61,48, 20,48, 20,13);
            Material(g,1, 113,8, 180,8, 185,13, 185,48, 144,48, 144,33, 113,33);
            Material(g,-1, 10,48, 85,48, 85,88, 10,88);
            Material(g,-1, 120,48, 195,48, 195,88, 120,88);
            using (Pen rim = Stroke(Ink,1.6f))
            using (var rubber = new SolidBrush(Orange))
            {
                foreach (int x in new[] {72,133})
                {
                    g.FillEllipse(rubber,x-10,33,20,15);
                    g.DrawEllipse(rim,x-10,33,20,15);
                }
            }
            Flow(g,102.5f,69,-90);
            Flow(g,102.5f,23,-90);
        }

        static void Plug(Graphics g)
        {
            // Sectioned view with an unhatched screw, socket drive, shoulder,
            // thread indication, and a colored passage ending below the seat.
            using (var fluid = new SolidBrush(Water))
                g.FillPolygon(fluid,Points(83,60, 122,60, 122,66, 114,72, 114,89, 91,89, 91,72, 83,66));
            Material(g,-1, 12,16, 63,16, 63,33, 78,33, 83,42, 83,66, 91,72, 91,89, 12,89);
            Material(g,-1, 193,16, 142,16, 142,33, 127,33, 122,42, 122,66, 114,72, 114,89, 193,89);
            using (var rim = Stroke(Ink,1.5f))
            using (var body = new LinearGradientBrush(new Point(69,0),new Point(136,0),
                Color.FromArgb(95,145,174),Color.FromArgb(41,87,113)))
            using (var seal = new SolidBrush(Orange))
            using (var threads = Stroke(Color.FromArgb(193,219,231),1.7f))
            {
                PointF[] shape = Points(69,13, 75,7, 94,7, 94,20, 111,20, 111,7, 130,7, 136,13,
                    136,33, 118,33, 118,41, 122,44, 122,59, 118,63, 87,63, 83,59, 83,44, 87,41,
                    87,33, 69,33);
                g.FillPolygon(body,shape);
                g.DrawPolygon(rim,shape);
                g.DrawLine(rim,69,26,136,26);
                for (int y=48; y<=60; y+=4) g.DrawLine(threads,85,y,120,y-4);
                foreach (int x in new[] {80,118})
                {
                    g.FillEllipse(seal,x,33,7,7);
                    g.DrawEllipse(rim,x,33,7,7);
                }
            }
            Flow(g,102.5f,77,-90);
        }

        static void Trace(Graphics g)
        {
            Material(g,0, 9,15, 16,8, 189,8, 196,15, 196,81, 189,88, 16,88, 9,81);
            // Draw the junctions as uninterrupted channels. End each branch
            // with a round port, and cap the access drill with a slotted plug.
            using (Pen rim = Stroke(Ink,15))
            using (Pen channel = Stroke(Water,12))
            using (Pen outline = Stroke(Ink,1.6f))
            using (var hub = new SolidBrush(Teal))
            using (var fitting = new SolidBrush(Orange))
            {
                foreach (Pen p in new[] {rim,channel})
                {
                    g.DrawLine(p,25,48,184,48);
                    g.DrawLine(p,68,48,68,22);
                    g.DrawLine(p,111,48,111,74);
                    g.DrawLine(p,155,48,155,22);
                }
                foreach (Point pt in new[] {new Point(25,48),new Point(68,22),new Point(111,74),new Point(155,22)})
                {
                    g.FillEllipse(hub,pt.X-10,pt.Y-10,20,20);
                    g.DrawEllipse(outline,pt.X-10,pt.Y-10,20,20);
                    g.FillEllipse(Brushes.White,pt.X-5,pt.Y-5,10,10);
                }
                g.FillRectangle(fitting,179,38,12,20);
                g.DrawRectangle(outline,179,38,12,20);
                g.DrawLine(outline,185,42,185,54);
            }
            Flow(g,47,48,0);
            Flow(g,89,48,0);
            Flow(g,133,48,0);
        }
    }
}
