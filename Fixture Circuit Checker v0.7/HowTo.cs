using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace FixtureChecker
{
    internal sealed partial class CheckerWindow
    {
        // An owned, modeless window lets the user try each step in the checker
        // while reading. F1 and the toolbar always reuse the same open guide.
        HelpWindow helpWindow;
        void OpenHelp()
        {
            if (helpWindow==null || helpWindow.IsDisposed)
            {
                helpWindow=new HelpWindow(this);
                helpWindow.Show(this);
            }
            if(helpWindow.WindowState==FormWindowState.Minimized) helpWindow.WindowState=FormWindowState.Normal;
            helpWindow.Activate();
        }

        sealed class HelpWindow : Form
        {
            readonly CheckerWindow owner;
            static readonly string[] names={"Starting a check","Basic and Detailed","Clearance rules","Circuit tracing","Connections","Plugs and seals"};
            static readonly string[] icons={"assembly","filter","clearance","trace","integrity","seal"};
            static readonly string[] diagrams={"picker","views","gap","path","joint","plug"};
            readonly Button[] links=new Button[names.Length];
            readonly Control[] sections=new Control[names.Length];
            readonly Button previous,next;
            readonly PictureBox picture;
            readonly Label step;
            int page;

            public HelpWindow(CheckerWindow owner)
            {
                this.owner=owner;
                Text="How to Use this Macro";
                Name="MacroHelp";
                Icon=owner.Icon;
                ShowInTaskbar=false;
                StartPosition=FormStartPosition.CenterParent;
                Font=owner.Font;
                AutoScaleMode=AutoScaleMode.Font;
                BackColor=Color.White;
                ForeColor=Ink;
                ClientSize=new Size(952,620);
                MinimumSize=new Size(824,550);
                var root=Stack(3,1);
                root.Padding=new Padding(16,10,16,12);
                Controls.Add(root);
                var title=owner.Caption(Text,true,Ink,16);
                step=owner.Caption("",true,Teal);
                step.Anchor=AnchorStyles.Right;
                root.Controls.Add(Strip(2,owner.Picture(owner.images["product"]),title,step),0,0);
                var main=new TableLayoutPanel { ColumnCount=2,RowCount=1,Dock=DockStyle.Fill,Margin=new Padding(0,10,0,4) };
                main.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,245));
                main.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
                root.Controls.Add(main,0,1);
                var menu=Stack(names.Length+1,names.Length);
                menu.BackColor=Color.FromArgb(245,249,250);
                menu.Padding=new Padding(6,6,6,10);
                main.Controls.Add(menu,0,0);
                var content=new Panel {Dock=DockStyle.Fill,Margin=new Padding(18,0,0,0)};
                main.Controls.Add(content,1,0);
                for(int i=0;i<names.Length;i++)
                {
                    int n=i;
                    var b=new Button { Name="Topic"+i,Text="  "+names[i],TextAlign=ContentAlignment.MiddleLeft,
                        ImageAlign=ContentAlignment.MiddleLeft,TextImageRelation=TextImageRelation.ImageBeforeText,
                        Padding=new Padding(9,5,3,5),Dock=DockStyle.Top,Height=43,Margin=new Padding(0,1,0,2),
                        FlatStyle=FlatStyle.Flat,Cursor=Cursors.Hand,UseVisualStyleBackColor=false };
                    b.FlatAppearance.BorderSize=0;
                    b.Click+=delegate { SelectTopic(n); };
                    links[i]=b;
                    menu.Controls.Add(b,0,i);
                }
                picture=new PictureBox {SizeMode=PictureBoxSizeMode.Zoom,Dock=DockStyle.Fill,Margin=new Padding(0,2,0,0)};
                picture.Paint+=DrawExample;
                menu.Controls.Add(picture,0,names.Length);

                sections[0]=Topic("Choose the parts and checks",
                    "assembly","1   Open the assembly in Solid Edge",
                    "Finish editing in place. Show the top-level parts you want to check. A single part supports clearances and tracing. Use an assembly for joints, seals and plugs.",
                    "load","2   Choose parts beside Load active file",
                    "Use Select circuit parts for visible parts with a detected circuit color. All Visible Parts includes uncolored mates and excludes hidden hardware. Check individual rows for a manual selection. Click OK.",
                    "seal","3   Decide whether to check hardware",
                    "Start with Include seals and plugs off to check the passages before installing hardware. Turn it on when the assembly is ready. The box controls the next run.",
                    "scan","4   Click Run checks",
                    "The checker activates parts as needed and refreshes All Visible Parts when the scan starts. After editing or switching files, use Load active file and run again.");

                sections[1]=Topic("Inspect a finding without scanning again",
                    "overview","Start in Basic View",
                    "Circuit Clearance & Connections groups errors and items for review. Sealing & Plugging shows hardware findings after a full check. Not checked means this step is still pending.",
                    "zoom","Choose Inspect",
                    "Use Previous and Next to step through a group. All issues returns to the list. Cyan and magenta mark a pair of faces. Yellow shows a trace. Restore view clears the highlights.",
                    "filter","Switch to Detailed View",
                    "See the same finding in the table. On the circuit tab, use Overview for paths, Clearances for gaps or All checks for the full list of integrity checks.",
                    "integrity","Narrow the list",
                    "Filter by part or circuit. Choose Issues only to hide successful checks in the table. Return to Basic View for guidance. Both views use the same run.");

                sections[2]=Topic("Check wall thickness within each part",
                    "clearance","Open Detailed View and choose Clearances",
                    "The checker measures each selected part separately. Between circuits compares different colors. To other holes compares passages with other bores, including pilots and screw holes. Both start at .250 in.",
                    "review","Review gaps below the limit",
                    "SAE checks start at the tapped bore and continue deeper, skipping the spotface and entrance chamfer. Same-color holes are exempt only from gap checks. At a .250 in limit, .240 in appears and .250 in does not.",
                    "slider","Preview a temporary cutoff",
                    "Drag the slider from .000 to .500 in to highlight both sides of every measured pair below that value. Contact means the faces meet. Unmeasured means no distance was available. Hover over the status for the reason.",
                    "restore","Return to your settings",
                    "Restore view returns to your two typed limits. Restore defaults resets the limits and slider to .250 in. If the new minimum exceeds the measured range, run the checks again.");

                sections[3]=Topic("Follow a color-coded circuit",
                    "trace","Color each hydraulic and air drill",
                    "Use the same color on each drill in a path. Custom colors are detected automatically. Counterbores, countersinks and spotfaces can stay uncolored.",
                    "integrity","Follow shared edges and mating ports",
                    "The checker follows drilled surfaces through steps, tapers and drill tips. It can continue into another selected part at an aligned joint. Matching colors or nearby holes alone cannot establish a connection.",
                    "error","Find dead ends",
                    "With circuits only, open holes and SAE ports count as possible connections. Confirmed Koenig (CV) plug seats do not. Choose Dead ends in All checks to see paths with too few openings for supply and delivery.",
                    "review","Compare with the schematic",
                    "To continue this scan only, choose Allow Un-colored Holes and confirm Yes. Checks start from colored passages. Verify uncolored branches and unknown openings against the schematic.");

                sections[4]=Topic("Check connections between parts",
                    "assembly","Use actual assembly positions",
                    "Select both mating parts. Each occurrence uses its own position and orientation. A repeated spacer may line up at one location and miss at another. The checker looks for opposing, aligned openings at the joint.",
                    "integrity","Inspect the connection",
                    "In Detailed View, choose All checks and filter by Connections. Click a row to see the mating faces. The checker allows .002 in when matching CAD positions. Use the drawing for manufacturing tolerances.",
                    "review","Review a possible block-off",
                    "A flat face covering a port or a blind pocket can indicate a deliberate closure. The trace stops there. Verify the intended block-off, the mating faces and the seal before accepting it.",
                    "seal","Find an exposed face seal",
                    "After a full check, choose Missing mates. Even a correctly seated O-ring needs an opposing component. A possible mate outside the selection needs review. Show all required parts before using All Visible Parts.");

                sections[5]=Topic("Verify plugs and seals",
                    "scan","Start a full assembly check",
                    "Open Sealing & Plugging and choose Run full check to scan again with hardware. You can also select Include seals and plugs before Run checks. A seated plug can turn a possible flow path into a dead end.",
                    "seal","Check the seat and alignment",
                    "Check plug size, axis and depth at SAE and Koenig (CV) seats. Each recognized face-seal recess needs its own ring of the expected family, centered and seated at the correct depth and orientation.",
                    "error","Investigate file and solid errors",
                    "A broken link can leave a name and placement. Resolve the file before concluding a part is missing. An imported plug may match its seat even when Solid Edge reports an invalid solid.",
                    "info","Know what the results establish",
                    "Matched covers the individual model check. Verify purchased internals, banjo seals, seal material and compression separately. This geometry review cannot certify flow, pressure capability or leak tightness.");
                foreach(var section in sections) content.Controls.Add(section);
                previous=NavButton("Previous","Previous");
                next=NavButton("Next","Next");
                var close=NavButton("CloseHelp","Close");
                close.BackColor=Teal;
                close.ForeColor=Color.White;
                previous.Click+=delegate { SelectTopic(page-1); };
                next.Click+=delegate { SelectTopic(page+1); };
                close.Click+=delegate { Close(); };
                CancelButton=close;
                var back=owner.Caption("Keep this guide open while checking the fixture.",false,Muted,9);
                root.Controls.Add(Strip(0,back,previous,next,close),0,2);
                SelectTopic(0);
            }

            static Button NavButton(string name,string text)
            {
                var button=new Button { Name=name,Text=text,FlatStyle=FlatStyle.Flat,BackColor=Color.White,
                    Padding=new Padding(10,3,10,3),AutoSize=true,Cursor=Cursors.Hand };
                button.FlatAppearance.BorderColor=Line;
                return button;
            }

            // Auto-sized paragraphs can reflow on a narrower monitor without
            // cutting off an instruction. The topics are built once per window.
            Control Topic(string heading,params string[] entries)
            {
                var pane=new Panel {Dock=DockStyle.Fill,AutoScroll=true};
                var text=Stack(1+2*entries.Length/3,-1);
                text.Dock=DockStyle.Top;
                text.AutoSize=true;
                text.AutoSizeMode=AutoSizeMode.GrowAndShrink;
                pane.Controls.Add(text);
                var title=owner.Caption(heading,true,Teal,14);
                title.Margin=new Padding(2,4,0,7);
                text.Controls.Add(title,0,0);
                for(int n=0;n<entries.Length/3;n++)
                {
                    string key=entries[3*n];
                    var caption=owner.Caption(entries[3*n+1],true,Ink,10.5f);
                    var line=Strip(1,owner.Picture(owner.Glyph(key,key=="error"?Danger:key=="review"?Amber:Teal)),caption);
                    line.Margin=new Padding(0,5,0,0);
                    text.Controls.Add(line,0,2*n+1);
                    var paragraph=owner.Caption(entries[3*n+2]);
                    paragraph.Anchor=AnchorStyles.Left|AnchorStyles.Right;
                    paragraph.Margin=new Padding(31,0,9,6);
                    text.Controls.Add(paragraph,0,2*n+2);
                }
                return pane;
            }

            // Illustrate the controls and the distinction between a through
            // joint and a blocked port. Draw these schematics on demand, so
            // DPI changes and window resizing need no cached scaled bitmaps.
            void DrawExample(object sender,PaintEventArgs e)
            {
                if (picture.Image!=null || picture.Width<=0 || picture.Height<=0) return;
                var g=e.Graphics;
                var saved=g.Save();
                const float width=226, height=134;
                float scale=Math.Min(picture.Width/width,picture.Height/height);
                g.TranslateTransform((picture.Width-width*scale)/2,(picture.Height-height*scale)/2);
                g.ScaleTransform(scale,scale);
                g.SmoothingMode=SmoothingMode.AntiAlias;
                g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                using (var label=new Font(Font.FontFamily,12.5f,FontStyle.Regular,GraphicsUnit.Pixel))
                using (var bold=new Font(Font.FontFamily,12.5f,FontStyle.Bold,GraphicsUnit.Pixel))
                using (var ink=new SolidBrush(Ink))
                using (var teal=new SolidBrush(Teal))
                using (var edge=new Pen(Line,1))
                {
                    if(diagrams[page]=="picker")
                    {
                        g.DrawString("All Visible Parts",bold,teal,6,0);
                        g.DrawString("2 selected",label,ink,152,0);
                        var examples=new[] {"Mounting plate","Spacer","Cover"};
                        for(int i=0;i<3;i++)
                        {
                            int y=22+36*i;
                            g.FillRectangle(Brushes.White,5,y,216,32);
                            g.DrawRectangle(edge,5,y,216,32);
                            if(i<2)
                            {
                                g.FillRectangle(teal,14,y+8,16,16);
                                using(var tick=new Pen(Color.White,2))
                                    g.DrawLines(tick,new[] {new Point(17,y+16),new Point(21,y+20),new Point(27,y+12)});
                                if(i==0)
                                {
                                    Dot(g,"Cyan",new Rectangle(143,y,70,32));
                                    g.DrawString("Cyan",label,ink,164,y+7);
                                }
                                else
                                {
                                    g.DrawImage(owner.Glyph("scan",Teal),121,y+8,16,16);
                                    g.DrawString("Activate",label,teal,141,y+7);
                                }
                            }
                            else
                            {
                                g.DrawRectangle(Pens.SlateGray,14,y+8,16,16);
                                g.DrawString("Hidden",label,Brushes.SlateGray,141,y+7);
                            }
                            g.DrawString(examples[i],label,ink,36,y+7);
                        }
                    }
                    else if(diagrams[page]=="views")
                    {
                        // Show the same gap in both views so the reader can
                        // relate a group to one row in the clearance table.
                        g.DrawString("Basic View",bold,teal,5,0);
                        g.FillRectangle(Brushes.White,5,21,216,34);
                        g.DrawRectangle(edge,5,21,216,34);
                        g.DrawString("1 gap below .250 in",label,ink,12,29);
                        g.FillRectangle(teal,145,25,71,26);
                        g.DrawString("Inspect",bold,Brushes.White,158,29);
                        using(var arrow=new Pen(Teal,2) {EndCap=LineCap.ArrowAnchor})
                        {
                            g.DrawLine(arrow,180,59,180,89);
                        }
                        g.DrawString("Detailed View",bold,teal,5,71);
                        g.FillRectangle(Brushes.White,5,94,216,34);
                        g.DrawRectangle(edge,5,94,216,34);
                        g.DrawLine(edge,109,94,109,128);
                        g.DrawString("Gap   .240",label,ink,13,102);
                        g.DrawString("Target   .250",label,ink,118,102);
                    }
                    else if(diagrams[page]=="path") DrawPath(g,bold,ink);
                    else if(diagrams[page]=="joint") DrawJoint(g,bold,ink);
                }
                g.Restore(saved);
            }

            static void DrawPath(Graphics g,Font label,Brush ink)
            {
                using(var face=new SolidBrush(Color.FromArgb(209,225,231)))
                using(var outline=new Pen(Ink,10))
                using(var channel=new Pen(Color.FromArgb(255,216,25),6))
                using(var port=new SolidBrush(CircuitPalette.Ink("Green")))
                {
                    for(int i=0;i<2;i++)
                    {
                        g.FillRectangle(face,5+108*i,3,108,55);
                        g.DrawRectangle(Pens.SlateGray,5+108*i,3,108,55);
                    }
                    foreach(var pen in new[] {outline,channel})
                    {
                        g.DrawLine(pen,26,30,199,30);
                        g.DrawLine(pen,76,30,76,14);
                        g.DrawLine(pen,154,30,154,47);
                    }
                    foreach(var point in new[] {new Point(26,30),new Point(76,14),new Point(154,47),new Point(199,30)})
                    {
                        g.FillEllipse(ink,point.X-8,point.Y-8,16,16);
                        g.FillEllipse(port,point.X-6,point.Y-6,12,12);
                        g.FillEllipse(Brushes.White,point.X-3,point.Y-3,6,6);
                    }
                    // A section through the entrance shows exactly which wall
                    // needs the circuit style. The larger recess may stay plain.
                    g.FillRectangle(face,5,70,92,59);
                    g.DrawRectangle(Pens.SlateGray,5,70,92,59);
                    g.FillRectangle(Brushes.White,25,69,52,20);
                    g.DrawLines(Pens.SlateGray,new[] {new Point(25,70),new Point(25,89),new Point(77,89),new Point(77,70)});
                    g.FillRectangle(port,40,89,22,40);
                    g.FillRectangle(Brushes.White,44,89,14,41);
                    g.DrawLine(Pens.SlateGray,77,80,114,80);
                    g.DrawLine(Pens.SlateGray,62,112,114,112);
                    g.DrawString("Plain recess",label,ink,117,71);
                    g.DrawString("Colored drill",label,ink,117,103);
                }
            }

            static void DrawJoint(Graphics g,Font label,Brush ink)
            {
                using(var face=new SolidBrush(Color.FromArgb(206,223,231)))
                using(var fluid=new SolidBrush(Color.FromArgb(147,232,236)))
                using(var rubber=new SolidBrush(Color.FromArgb(255,170,55)))
                using(var arrow=new Pen(Teal,2.5f) {EndCap=LineCap.ArrowAnchor})
                {
                    for(int i=0;i<2;i++)
                    {
                        int x=54+118*i;
                        g.FillRectangle(face,x-47,9,94,84);
                        g.DrawRectangle(Pens.SlateGray,x-47,9,94,84);
                        g.DrawLine(Pens.SlateGray,x-47,51,x+47,51);
                        g.FillRectangle(fluid,x-10,9,20,i==0?84:42);
                        g.DrawLine(Pens.SlateGray,x-10,9,x-10,i==0?93:51);
                        g.DrawLine(Pens.SlateGray,x+10,9,x+10,i==0?93:51);
                        foreach(int at in new[] {x-24,x+10})
                        {
                            g.FillEllipse(rubber,at,42,14,9);
                            g.DrawEllipse(Pens.SlateGray,at,42,14,9);
                        }
                        g.DrawLine(arrow,x,17,x,i==0?84:41);
                        if(i==1)
                            using(var stop=new Pen(Amber,4)) g.DrawLine(stop,x-10,51,x+10,51);
                        g.DrawString(i==0?"Open path":"Block-off",label,ink,x-31,104);
                    }
                }
            }

            void SelectTopic(int index)
            {
                page=index;
                for(int i=0;i<links.Length;i++)
                {
                    bool here=index==i;
                    sections[i].Visible=here;
                    links[i].ForeColor=here?Color.White:Ink;
                    links[i].BackColor=here?Teal:Color.FromArgb(245,249,250);
                    links[i].Image=owner.Glyph(icons[i],here?Color.White:Teal);
                }
                sections[index].BringToFront();
                Image image;
                owner.images.TryGetValue("guide-"+diagrams[index],out image);
                picture.Image=image;
                picture.Invalidate();
                picture.AccessibleName=names[index];
                step.Text="Fixture Circuit Checker v0.7    /    "+(page+1)+" of "+names.Length;
                previous.Enabled=page>0;
                next.Enabled=page+1<names.Length;
            }
        }
    }
}
