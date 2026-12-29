using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace FixtureChecker
{
    // Generic sections explain the check. Only Solid Edge previews show the
    // specific geometry, so these diagrams use no dimensions or model labels.
    internal static class IssueArt
    {
        static readonly Color Ink = Color.FromArgb(28,53,66);
        static readonly Color Edge = Color.FromArgb(68,99,115);
        static readonly Color Steel = Color.FromArgb(201,220,230);
        static readonly Color Water = Color.FromArgb(168,235,236);
        static readonly Color Light = Color.FromArgb(242,248,250);
        static readonly Color Amber = Color.FromArgb(161,91,0);
        static readonly Color Sand = Color.FromArgb(255,241,202);
        static readonly Color Red = Color.FromArgb(181,48,39);
        static readonly Color Rose = Color.FromArgb(255,228,223);

        public static void Draw(Graphics g, Rectangle bounds, string key)
        {
            if (bounds.Width <= 0 || bounds.Height <= 0) return;
            // Both the grid and the issue preview share the same drawing.
            // Leave the caller's selection fill, clip and DPI transform intact.
            var state = g.Save();
            try
            {
                float scale = Math.Min(bounds.Width/128f,bounds.Height/80f);
                g.SetClip(bounds,CombineMode.Intersect);
                g.TranslateTransform(bounds.X+(bounds.Width-128*scale)/2,
                    bounds.Y+(bounds.Height-80*scale)/2);
                g.ScaleTransform(scale,scale);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var pen = new Pen(Edge,1.5f) { LineJoin=LineJoin.Round })
                using (var brush = new SolidBrush(Steel))
                using (var section = new HatchBrush(HatchStyle.LightUpwardDiagonal,
                    Color.FromArgb(160,189,203),Steel))
                    new Sketch(g,pen,brush,section).Paint(key);
            }
            finally { g.Restore(state); }
        }

        // Reuse one pen and two brushes for the duration of a paint event.
        // No bitmaps, native handles or references to a form survive Draw.
        sealed class Sketch
        {
            readonly Graphics g;
            readonly Pen stroke;
            readonly SolidBrush ink;
            readonly HatchBrush hatch;
            public Sketch(Graphics surface, Pen pen, SolidBrush solid, HatchBrush metal)
            {
                g=surface; stroke=pen; ink=solid; hatch=metal;
            }

            Pen Line(Color color, float width=1.6f, bool dashed=false)
            {
                stroke.Color=color;
                stroke.Width=width;
                stroke.DashStyle=dashed ? DashStyle.Dash : DashStyle.Solid;
                return stroke;
            }

            static Point[] Points(int[] xy)
            {
                var p=new Point[xy.Length/2];
                for (int i=0; i<p.Length; ++i) p[i]=new Point(xy[i*2],xy[i*2+1]);
                return p;
            }

            void Metal(params int[] xy)
            {
                var p=Points(xy);
                g.FillPolygon(hatch,p);
                g.DrawPolygon(Line(Edge),p);
            }

            void Plate(int x,int y,int w,int h)
            {
                g.FillRectangle(hatch,x,y,w,h);
                g.DrawRectangle(Line(Edge),x,y,w,h);
            }

            void Fill(Color color,int x,int y,int w,int h)
            {
                ink.Color=color;
                g.FillRectangle(ink,x,y,w,h);
            }

            void Disk(Color color,int x,int y,int radius)
            {
                ink.Color=color;
                g.FillEllipse(ink,x-radius,y-radius,2*radius,2*radius);
            }

            void Question(int x,int y)
            {
                // A drawn symbol works on systems without a matching icon font.
                Disk(Sand,x,y,12);
                g.DrawEllipse(Line(Amber,2),x-12,y-12,24,24);
                g.DrawBezier(Line(Amber,2.8f),x-4,y-3,x-4,y-11,x+9,y-7,x+2,y);
                g.DrawLine(stroke,x+2,y-1,x,y+3);
                Disk(Amber,x,y+7,2);
            }

            void Mismatch(int x,int y)
            {
                Disk(Rose,x,y,14);
                g.DrawEllipse(Line(Red,2),x-14,y-14,28,28);
                g.DrawLine(Line(Red,3),x-6,y-6,x+6,y+6);
                g.DrawLine(stroke,x+6,y-6,x-6,y+6);
            }

            public void Paint(string key)
            {
                switch (key)
                {
                    case "gap": case "contact": Clearance(key=="contact"); break;
                    case "ring": case "mate": case "stop": case "transfer": Joint(key); break;
                    case "piston": case "pistonReview": case "pistonMissing": Piston(key); break;
                    case "dead": case "open": case "plug": case "inlet": Access(key); break;
                    case "threadMismatch": case "threadUnknown": case "fittingSeal": Fitting(key); break;
                    case "color": case "cross": Intersection(key=="cross"); break;
                    case "connection":
                        // Show a lateral offset between two opposing openings.
                        Fill(Water,34,6,24,31); Fill(Water,70,43,24,31);
                        Plate(6,6,28,31); Plate(58,6,64,31);
                        Plate(6,43,64,31); Plate(94,43,28,31);
                        g.DrawLine(Line(Ink,1.5f,true),46,3,46,58);
                        g.DrawLine(stroke,82,22,82,77);
                        g.DrawLine(Line(Red,2.5f),46,40,82,40);
                        g.DrawLines(stroke,Points(new[]{54,34,46,40,54,46}));
                        g.DrawLines(stroke,Points(new[]{74,34,82,40,74,46}));
                        break;
                    case "breakout":
                        Fill(Water,14,8,93,64);
                        Metal(14,8,70,8,70,36,86,36,86,72,14,72);
                        Plate(103,36,4,36);
                        Fill(Sand,107,8,12,28);
                        g.DrawLines(Line(Amber,2,true),Points(new[]{70,8,119,8,119,36,107,36}));
                        g.DrawLine(Line(Red,3),107,8,107,36);
                        break;
                    case "banjo":
                        Fill(Water,9,59,110,15);
                        Plate(9,59,57,15); Plate(79,59,40,15);
                        Metal(7,28,44,28,44,19,101,19,101,55,44,55,44,45,7,45);
                        Fill(Edge,55,15,35,43);
                        Fill(Ink,50,6,45,12);
                        Fill(Water,7,32,72,9); Fill(Water,66,39,13,24);
                        Fill(Ink,44,54,15,5); Fill(Ink,87,54,14,5);
                        Question(107,28);
                        break;
                    case "component":
                        ink.Color=Steel;
                        var cube=Points(new[]{15,24,55,6,99,21,99,57,59,75,15,59});
                        g.FillPolygon(ink,cube);
                        g.DrawPolygon(Line(Edge,2),cube);
                        g.DrawLines(stroke,Points(new[]{15,24,59,40,99,21}));
                        g.DrawLine(stroke,59,40,59,75);
                        Question(94,52);
                        break;
                    default:
                        Plate(12,14,95,52);
                        Disk(Water,44,40,16);
                        g.DrawEllipse(Line(Edge),28,24,32,32);
                        Question(91,33);
                        break;
                }
            }

            void Clearance(bool contact)
            {
                Plate(6,7,116,66);
                int r=contact ? 26 : 21;
                Disk(Water,38,40,r); Disk(Light,90,40,r);
                g.DrawEllipse(Line(Edge),38-r,40-r,2*r,2*r);
                g.DrawEllipse(stroke,90-r,40-r,2*r,2*r);
                if (contact)
                {
                    g.DrawEllipse(Line(Amber,3),54,30,20,20);
                    return;
                }
                // Arrows point to the wall surfaces, not hole centers.
                Fill(Color.FromArgb(255,202,111),60,20,8,40);
                g.DrawLine(Line(Ink,1.9f),35,40,93,40);
                g.DrawLines(stroke,Points(new[]{50,35,58,40,50,45}));
                g.DrawLines(stroke,Points(new[]{78,35,70,40,78,45}));
            }

            void Joint(string key)
            {
                // A pocket and its mating component are separate checks.
                // Draw an uncertain mate dashed, a deliberate stop as solid
                // material, and a missing ring as a pair of empty sections.
                if (key=="stop") Plate(8,7,112,24);
                else if (key=="ring")
                {
                    Fill(Water,55,7,18,24);
                    Plate(8,7,47,24); Plate(73,7,47,24);
                }
                else
                {
                    bool missing=key=="mate";
                    Fill(missing?Rose:Sand,8,5,112,23);
                    g.DrawRectangle(Line(missing?Red:Amber,2,true),8,5,112,23);
                    if (!missing) Question(64,17);
                }
                Fill(Water,8,34,112,39);
                Metal(8,34,32,34,32,49,55,49,55,73,8,73);
                Metal(120,34,96,34,96,49,73,49,73,73,120,73);
                for(int x=42;x<=86;x+=44)
                {
                    if(key=="ring")
                    {
                        Disk(Rose,x,40,8);
                        g.DrawEllipse(Line(Red,2,true),x-8,32,16,16);
                    }
                    else
                    {
                        Disk(Ink,x,40,8);
                        g.DrawArc(Line(Steel,1.3f),x-5,35,10,10,188,95);
                    }
                }
            }

            // One annular seal appears twice in a section through the piston.
            // The two ports enter on opposite sides of the same groove. Use
            // an empty dashed outline and a cross to distinguish a missing
            // ring from the solid sections in the guide's matched example.
            void Piston(string key)
            {
                Fill(Water,30,6,92,20);
                Fill(Rose,6,54,92,20);
                Plate(8,6,22,50); Plate(8,68,22,6);
                Plate(98,6,22,6); Plate(98,24,22,50);
                Fill(Edge,55,6,18,68);
                Metal(32,26,96,26,96,33,84,33,84,47,96,47,96,54,
                    32,54,32,47,44,47,44,33,32,33);
                bool missing=key=="pistonMissing";
                foreach (int x in new[]{37,91})
                {
                    Disk(missing?Rose:Ink,x,40,7);
                    g.DrawEllipse(Line(missing?Red:Ink,2,missing),x-7,33,14,14);
                    if (missing)
                    {
                        g.DrawLine(Line(Red,2),x-3,37,x+3,43);
                        g.DrawLine(stroke,x+3,37,x-3,43);
                    }
                    else g.DrawArc(Line(Steel,1.4f),x-5,35,10,10,188,95);
                }
                if (key=="pistonReview") Question(64,40);
            }

            void Access(string key)
            {
                int top=key=="inlet" ? 36 : 14;
                Fill(Water,8,top,112,73-top);
                Metal(8,top,43,top,43,49,55,55,55,73,8,73);
                Metal(120,top,85,top,85,49,73,55,73,73,120,73);
                if(key=="inlet")
                {
                    Fill(Edge,49,5,30,12); Fill(Ink,42,17,44,10);
                    Fill(Edge,46,27,36,20); Fill(Water,58,5,12,49);
                    Question(95,20);
                }
                else if(key=="open")
                {
                    g.DrawLine(Line(Amber,3),64,48,64,7);
                    g.DrawLines(stroke,Points(new[]{55,17,64,7,73,17}));
                }
                else
                {
                    Fill(Edge,46,10,36,37);
                    Fill(Ink,46,10,36,10); Fill(Light,56,10,16,7);
                    for(int y=24;y<47;y+=6)
                        g.DrawLine(Line(Steel,2),46,y+2,82,y-2);
                    if(key=="plug") Question(95,20);
                    else
                    {
                        // Show the passage terminating at a closure. Do not
                        // imply that a seated plug is itself a defective part.
                        g.DrawLine(Line(Amber,3),64,70,64,53);
                        g.DrawLine(stroke,56,53,72,53);
                    }
                }
            }

            void Fitting(string key)
            {
                // Put the question at the threaded wall for missing data and
                // at the shoulder when only seating and sealing need review.
                bool seal=key=="fittingSeal", mismatch=key=="threadMismatch";
                Fill(Water,8,29,112,45);
                Metal(8,29,42,29,42,56,54,62,54,74,8,74);
                Metal(120,29,86,29,86,56,74,62,74,74,120,74);
                Fill(Edge,47,4,34,50);
                Fill(Ink,32,12,64,12);
                Fill(Water,58,4,12,52);
                foreach (int side in new[]{-1,1})
                {
                    int shoulder=64+side*22;
                    if (seal)
                    {
                        Disk(Sand,shoulder,26,5);
                        g.DrawEllipse(Line(Amber,2),shoulder-5,21,10,10);
                    }
                    // The short angled strokes meet at the same pitch on a
                    // matched pair. Leave the unknown side unmarked.
                    int wall=64+side*17;
                    for (int y=32;y<55;y+=6)
                        g.DrawLine(Line(Edge,2),wall,y,wall+side*10,y+3);
                    if (seal || mismatch)
                        for (int y=32;y<55;y+=(mismatch?10:6))
                            g.DrawLine(Line(mismatch?Red:Steel,2),wall-side*10,y-3,wall,y);
                }
                if (mismatch) Mismatch(100,44);
                else if (seal) Question(105,17);
                else Question(99,44);
            }

            void Intersection(bool mixed)
            {
                Fill(Color.FromArgb(134,189,239),7,7,114,66);
                Fill(mixed?Color.FromArgb(239,155,146):Color.FromArgb(119,205,170),53,7,22,66);
                Plate(7,7,46,22); Plate(75,7,46,22);
                Plate(7,51,46,22); Plate(75,51,46,22);
                if(mixed) Mismatch(64,40);
                else Question(86,25);
            }
        }
    }
}
