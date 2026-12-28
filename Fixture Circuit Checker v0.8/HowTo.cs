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
            static readonly string[] names={"Starting a check","Basic and Detailed","Clearance rules","Circuit tracing","Connections","Plugs and seals","Piston chambers","External lines","Air sensing"};
            static readonly string[] icons={"assembly","filter","clearance","trace","integrity","seal","seal","external","inlet"};
            static readonly string[] diagrams={"picker","views","counterbores","path","joint","plug","piston","external","sensing"};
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
                        Padding=new Padding(9,4,3,4),Dock=DockStyle.Top,Height=38,Margin=new Padding(0,1,0,2),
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
                    "Finish editing in place. The checker can trace selected parts inside subassemblies at any depth. A single part supports clearances and tracing. Use an assembly for joints, seals and plugs.",
                    "load","2   Choose parts beside Load active file",
                    "Assemblies start with All Visible Parts, including visible parts inside subassemblies. Choose Select circuit parts for colored passages and supported clamp ports, or check individual parts.",
                    "external","3   Choose what to check",
                    "Start with both boxes clear for drilled passages. Select Include external lines to trace color-coded plumbing. Select Include seals and plugs when the hardware is installed. You can use either option or both.",
                    "scan","4   Click Run checks",
                    "The checker activates parts as needed and refreshes All Visible Parts when the scan starts. After editing or switching files, use Load active file and run again.");

                sections[1]=Topic("Review findings on one screen",
                    "overview","Start in Basic View",
                    "Circuit Clearance & Connections shows the issues to fix or review. Sealing & Plugging shows hardware findings after a full check. Not checked means that step is still pending.",
                    "integrity","Expand an issue",
                    "Click a group heading to list every location underneath it. Keep several groups open to compare them. Click the same heading again to collapse that group.",
                    "zoom","Click a location to zoom in",
                    "A gold line joins the closest points on the cyan and magenta faces. Rotate the view if the dots overlap. A yellow trace shows the circuit. Reset view clears the preview and restores the camera.",
                    "table","Switch to Detailed View",
                    "Click the switch or either view name at the top. The same scan opens in a table. Use Overview for paths, Clearances for gaps and All checks for integrity results. Switch back to see your expanded groups.");

                sections[2]=Topic("Check wall thickness within each part",
                    "clearance","Set limits in Detailed View under Clearances",
                    "Both minimum gaps start at .250 in. Compare different circuits or check passages against other holes. Same-color pairs are exempt. The air sensing limit applies separately to outlet diameter.",
                    "seal","Exclude face-seal and SAE port counterbores",
                    "On by default. A pair can still appear if the drills or taps are close. Click it to see the measured faces. Clear the box to include recess walls and floors without rescanning. Tracing and hardware checks stay the same.",
                    "review","Gaps display to three decimal places",
                    "The checker compares the unrounded distance to the limit. A gap displayed as .250 in can fall just below .250 in. Contact means the faces meet. Unmeasured means no distance was available.",
                    "slider","Preview a temporary cutoff",
                    "Drag the slider from .000 to .500 in to highlight pairs below the cutoff. Reset view returns to your typed limits. Restore defaults resets them to .250 in. Run again if a limit exceeds the measured range.");

                sections[3]=Topic("Follow a color-coded circuit",
                    "trace","Color each hydraulic and air drill",
                    "Use one named style per circuit. Green and Green (dull) are separate circuits. Thread alone is ignored, but threaded ports still count. Counterbores, countersinks and spotfaces can stay uncolored.",
                    "integrity","Follow shared edges and mating ports",
                    "Traces follow drilled surfaces and aligned openings across selected parts. Clamp ports only means the trace ends at the inlet. The checker skips clamp finishes, screw holes and internal gaps.",
                    "error","Find dead ends",
                    "With circuits only, open holes and SAE ports count as possible connections. Confirmed Koenig (CV) plug seats do not. Choose Dead ends in All checks to see paths with too few openings for supply and delivery.",
                    "review","Compare with the schematic",
                    "To continue this scan only, choose Allow Un-colored Holes and confirm Yes. Checks start from colored passages. Verify uncolored branches and unknown openings against the schematic.");

                sections[4]=Topic("Check connections between parts",
                    "assembly","Use actual assembly positions",
                    "Select both parts to trace through a joint. A full check also looks for a matching face seal and feed in an unselected part. The trace stops at that interface. Port centers must align within .002 in.",
                    "integrity","Check the mating faces",
                    "In All Visible Parts, a port can align even on an invalid solid. In Detailed View, filter All checks by Connections. Click the row to see the passage. Verify internal flow and sealing separately.",
                    "review","Review a possible block-off",
                    "A flat face covering a port or a blind pocket can indicate a deliberate closure. The trace stops there. Verify the intended block-off, the mating faces and the seal before accepting it.",
                    "seal","Find an exposed face seal",
                    "After a full check, choose Missing mates. A seated O-ring needs an opposing component. A nearby part alone cannot prove a match. Show all required components when using All Visible Parts.");

                sections[5]=Topic("Verify plugs and seals",
                    "scan","Start a full assembly check",
                    "Open Sealing & Plugging and choose Run full check to scan again with hardware. You can also select Include seals and plugs before Run checks. A seated plug can turn a possible flow path into a dead end.",
                    "seal","Check the seat and alignment",
                    "Check plug size, axis and depth at SAE and Koenig (CV) seats. Each recognized face-seal recess needs its own ring of the expected family, centered and seated at the correct depth and orientation.",
                    "error","Investigate file and solid errors",
                    "A broken link can leave a name and placement. Resolve the file before concluding a part is missing. An imported plug may match its seat even when Solid Edge reports an invalid solid.",
                    "info","Know what the results establish",
                    "Matched covers the individual model check. Verify purchased internals, banjo seals, seal material and compression separately. This geometry review cannot certify flow, pressure capability or leak tightness.");
                sections[6]=Topic("Check the seal between piston chambers",
                    "assembly","Show the body, piston and O-ring",
                    "Choose All Visible Parts to include each chuck. Run a check with Include seals and plugs on to verify the ring. A circuits-only check leaves the seal check pending.",
                    "integrity","Check where the passages open",
                    "In Detailed View, choose Connections. Matched feeds can open into the piston bore without a contact warning. Ports on the same side can still share a chamber.",
                    "error","Locate a missing piston O-ring",
                    "In Sealing & Plugging, expand the issue and click its location. Check the groove, show or install the matching ring and run again. Use the O-rings filter in Detailed View to see successful matches.",
                    "review","Verify the rest of the stroke separately",
                    "The checker uses the modeled piston position. Verify sealing throughout the stroke and check ring compression separately.");
                sections[7]=Topic("Trace external lines in an assembly",
                    "assembly","Show the plumbing in Solid Edge",
                    "Select the drilled parts and clamps. Show both ends of each tube and its fittings. A matching side line on the same clamp can explain an unused mounting inlet.",
                    "external","Select Include external lines",
                    "Click Run checks to trace visible tubes. Select Include seals and plugs to check the unused inlet for an O-ring and backing or a matching plug.",
                    "trace","Check both ends of each line",
                    "In Detailed View, choose External lines. Clear Issues only to see matches. Tube and passage styles must match, including the finish. A connection between Red and Red (dull) flags a possible cross-feed.",
                    "review","Check the installation separately",
                    "The clearance limits apply to drilled passages. Check hose routing clearances, seals at tube joints and pressure ratings separately.");
                sections[8]=Topic("Recognize open air sensing holes",
                    "inlet","Check the tip and the fixture side",
                    "An air sensing hole opens at the part stop and has a face seal at the fixture. The passage can step down to a smaller tip or run straight through a short stop.",
                    "slider","Set the maximum outlet diameter",
                    "Open Detailed View and choose Clearances. Max air sensing \u00D8 starts at .0625 in. Enter the largest allowed tip diameter in inches and click Run checks. Restore defaults returns it to .0625 in.",
                    "trace","Follow one circuit to the outlet",
                    "An unpainted sensing tip can take its circuit from one unambiguous colored feed. Check openings with uncertain routing against the schematic.",
                    "integrity","Inspect the result",
                    "In Detailed View, open All checks and choose Connections. Clear Issues only to see recognized outlets. Select Include seals and plugs and run again to check the fixture-side O-ring.");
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
                        var examples=new[] {"Body in Chuck","Spacer","Cover"};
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
                        // Show the same switch as the title bar, with a
                        // selected gap under its expanded Basic heading.
                        g.DrawString("Basic View",bold,teal,7,4);
                        g.DrawImage(owner.images["basicSwitch"],82,2,42,21);
                        g.DrawString("Detailed View",label,ink,133,4);
                        g.TranslateTransform(0,29);
                        g.FillRectangle(teal,5,3,216,29);
                        g.DrawString("2 gaps below .250 in",bold,Brushes.White,30,8);
                        g.FillRectangle(Brushes.White,5,32,216,60);
                        g.DrawRectangle(edge,5,32,216,60);
                        using(var selection=new SolidBrush(Color.FromArgb(205,235,238)))
                            g.FillRectangle(selection,6,33,214,29);
                        g.DrawString("Base plate",label,ink,30,38);
                        g.DrawString("0.095 in",bold,teal,144,38);
                        g.DrawString("Manifold",label,ink,30,68);
                        g.DrawString("0.134 in",label,ink,144,68);
                        using(var arrow=new Pen(Color.White,2))
                            g.DrawLines(arrow,new[] {new Point(12,15),new Point(17,20),new Point(22,15)});
                    }
                    else if(diagrams[page]=="counterbores") DrawCounterbores(g,bold,ink);
                    else if(diagrams[page]=="path") DrawPath(g,bold,ink);
                    else if(diagrams[page]=="joint") DrawJoint(g,bold,ink);
                    else if(diagrams[page]=="external") DrawExternal(g,bold,ink);
                    else if(diagrams[page]=="sensing") DrawSensing(g,bold,ink);
                    else if(diagrams[page]=="piston")
                    {
                        g.DrawString("Piston O-ring",bold,ink,72,2);
                        IssueArt.Draw(g,new Rectangle(0,26,112,74),"piston");
                        IssueArt.Draw(g,new Rectangle(114,26,112,74),"pistonMissing");
                        g.DrawString("Seated",bold,teal,33,104);
                        g.DrawString("Missing",bold,ink,145,104);
                    }
                }
                g.Restore(saved);
            }

            // Both sections have the same fixture-side O-ring and the same
            // outlet diameter. Only the taller stop has a larger feed bore.
            static void DrawSensing(Graphics g,Font label,Brush ink)
            {
                using(var metal=new SolidBrush(Color.FromArgb(209,225,231)))
                using(var air=new SolidBrush(Color.FromArgb(134,223,235)))
                using(var arrow=new Pen(Teal,3) {EndCap=LineCap.ArrowAnchor})
                {
                    for (int i=0;i<2;i++)
                    {
                        int x=56+114*i, top=i==0?21:48;
                        g.FillRectangle(metal,x-41,top,82,104-top);
                        g.DrawRectangle(Pens.SlateGray,x-41,top,82,104-top);
                        g.DrawLine(Pens.SlateGray,x-41,84,x+41,84);
                        g.FillRectangle(air,x-12,74,24,30);
                        if (i==0) g.FillRectangle(air,x-12,46,24,29);
                        g.FillRectangle(air,x-4,top,8,74-top);
                        foreach (int at in new[]{x-25,x+12})
                        {
                            g.FillEllipse(Brushes.Orange,at,74,13,10);
                            g.DrawEllipse(Pens.SlateGray,at,74,13,10);
                        }
                        g.DrawLine(arrow,x,68,x,top-17);
                        g.DrawString(i==0?"Stepped":"Straight",label,ink,x-25,111);
                    }
                }
            }

            static void DrawExternal(Graphics g,Font label,Brush ink)
            {
                // The route and two drilled passages share a circuit color.
                // Separate collars show where to inspect the two connections.
                using(var metal=new SolidBrush(Color.FromArgb(209,225,231)))
                using(var tube=new GraphicsPath())
                using(var outline=new Pen(Ink,12))
                using(var line=new Pen(CircuitPalette.Ink("Green"),8))
                {
                    g.DrawString("External line",label,ink,73,0);
                    tube.AddLine(48,58,48,46);
                    tube.AddArc(48,26,40,40,180,90);
                    tube.AddArc(138,26,40,40,270,90);
                    tube.AddLine(178,46,178,58);
                    g.DrawPath(outline,tube);
                    g.DrawPath(line,tube);
                    foreach(int x in new[]{48,178})
                    {
                        g.FillRectangle(metal,x-42,71,84,38);
                        g.DrawRectangle(Pens.SlateGray,x-42,71,84,38);
                        g.DrawLine(outline,x,70,x,109);
                        g.DrawLine(line,x,70,x,109);
                        g.FillRectangle(ink,x-12,56,24,15);
                        g.FillRectangle(metal,x-9,59,18,4);
                        g.DrawString("Port",label,ink,x-14,113);
                    }
                }
            }

            static void DrawCounterbores(Graphics g,Font label,Brush ink)
            {
                // Dashed walls are the optional recesses. The solid passage
                // below each shoulder is measured in either checkbox state.
                using(var metal=new SolidBrush(Color.FromArgb(209,225,231)))
                using(var skipped=new Pen(Amber,2) { DashStyle=DashStyle.Dash })
                using(var measured=new Pen(Teal,3))
                {
                    g.DrawString("Face seal",label,ink,25,0);
                    g.DrawString("SAE port",label,ink,141,0);
                    for(int i=0;i<2;i++)
                    {
                        int x=57+112*i;
                        int bore=i==0?9:16;
                        int shoulder=i==0?36:47;
                        g.FillRectangle(metal,x-49,20,98,59);
                        g.DrawRectangle(Pens.SlateGray,x-49,20,98,59);
                        g.FillRectangle(Brushes.White,x-33,19,66,17);
                        g.FillRectangle(Brushes.White,x-bore,36,2*bore,44);
                        foreach(int side in new[]{-1,1})
                        {
                            var lip=new Point(x+side*33,20);
                            var floor=new Point(lip.X,36);
                            var wall=new Point(x+side*bore,shoulder);
                            var land=new Point(wall.X+side*(i==0?0:8),36);
                            if(i==1) g.FillPolygon(Brushes.White,new[]{land,wall,new Point(wall.X,36)});
                            g.DrawLines(skipped,new[]{lip,floor,land,wall});
                            g.DrawLine(measured,wall.X,wall.Y,wall.X,79);
                        }
                    }
                    g.DrawLine(skipped,12,96,40,96);
                    g.DrawString("Excluded when checked",label,ink,46,87);
                    g.DrawLine(measured,12,119,40,119);
                    g.DrawString("Always measured",label,ink,46,110);
                }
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
                step.Text="Fixture Circuit Checker v0.8    /    "+(page+1)+" of "+names.Length;
                previous.Enabled=page>0;
                next.Enabled=page+1<names.Length;
            }
        }
    }
}
