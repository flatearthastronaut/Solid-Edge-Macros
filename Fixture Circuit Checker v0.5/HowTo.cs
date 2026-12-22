using System;
using System.Drawing;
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
            readonly string[] names={"Getting started","Clearance rules","Circuit tracing","Plugs and seals","Reading results"};
            readonly string[] icons={"scan","clearance","trace","seal","overview"};
            readonly string[] diagrams={"trace","gap","trace","plug","seal"};
            readonly Button[] links=new Button[5];
            readonly Control[] sections=new Control[5];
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
                ClientSize=new Size(912,558);
                MinimumSize=new Size(785,490);
                var root=Stack(3,1);
                root.Padding=new Padding(16,10,16,12);
                Controls.Add(root);
                var title=owner.Caption(Text,true,Ink,16);
                step=owner.Caption("",true,Teal);
                step.Anchor=AnchorStyles.Right;
                root.Controls.Add(Strip(2,owner.Picture(owner.images["product"]),title,step),0,0);
                var main=new TableLayoutPanel { ColumnCount=2,RowCount=1,Dock=DockStyle.Fill,Margin=new Padding(0,10,0,4) };
                main.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,218));
                main.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
                root.Controls.Add(main,0,1);
                var menu=Stack(6,5);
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
                picture=new PictureBox {SizeMode=PictureBoxSizeMode.Zoom,Height=108,Anchor=AnchorStyles.Left|AnchorStyles.Right,
                    Margin=new Padding(0,2,0,0)};
                menu.Controls.Add(picture,0,5);

                sections[0]=Topic("Run both checks in one scan",
                    "assembly","1   Open the fixture in Solid Edge",
                    "Finish editing in place. Activate the mounting plate, spacers, locator blocks and clamps. A standalone part supports clearance measurements and tracing. Use the assembly for hardware checks.",
                    "load","2   Select the mounting plate",
                    "The part list loads automatically. Choose an active, single-body part at the top level. Click Load active file after switching documents.",
                    "scan","3   Click Run checks",
                    "The checker reads the plate once, measures gaps, follows the drilled passages and compares their openings with assembly hardware. Cancel discards unfinished results.",
                    "overview","4   Start on Overview",
                    "Click a total to open those results. Click a circuit row to highlight its path. A traced circuit can still have a missing seal. Run checks again after edits, moving parts or fixing a file link.");
                sections[1]=Topic("When does a gap get flagged?",
                    "clearance","Two minimum wall thicknesses",
                    "Between circuits compares different colors. To other holes compares passages with other bores, including pilots and screw holes. Both start at .250 in. Holes of the same circuit color are excluded from the gap check.",
                    "review","Below target calls for review",
                    "The checker compares the closest modeled surfaces using unrounded distances. A .240 in gap appears at a .250 in limit. A gap exactly at .250 in does not. Contact means the faces meet. Check whether the connection is intentional.",
                    "slider","Adjust limits or preview a temporary cutoff",
                    "Type separate limits on Clearances. A larger value beyond the measured range needs a new scan. Drag the slider from .000 to .500 in to apply one temporary cutoff. Both sides of each measured pair below it turn magenta.",
                    "restore","Return to your settings",
                    "Restore view clears the preview and shows the two typed limits again. Restore defaults resets both limits and the slider to .250 in.");
                sections[2]=Topic("How the checker follows a passage",
                    "trace","Start with the color-coded bores",
                    "Green, red, blue and violet face or feature styles identify starting bores. A face override takes precedence. An unrecognized color alone cannot start a trace.",
                    "integrity","Follow the actual openings",
                    "The checker follows shared edges through steps, tapers, drill tips and uncolored faces. It stops on planar faces with more than two edges, such as the plate surface. Nearby holes alone do not establish a connection.",
                    "error","Review unexpected paths",
                    "Different colors meeting internally raise an error. Separate paths of the same color, an unrecognized supply or an unknown open end need review. Compare the destinations with the design schematic.",
                    "filter","Focus on a circuit",
                    "Pick a color to filter all tabs. A gap involving two colors appears under either color and counts once in the total. Select a row and click Trace circuit to follow that branch in yellow.");
                sections[3]=Topic("What counts as a hardware match?",
                    "plug","SAE and Koenig plugs",
                    "The checker reads the #2 or #4 SAE spotface, tapered entrance and native thread. A 6 mm Koenig (CV) seat needs a .238 in counterdrill and a smaller bore. It compares the plug family, axis and seating position with the actual seat depth.",
                    "seal","O-rings on spacers and locator blocks",
                    "A .1875 in transfer is checked against a .375 × .052 in P4300 pocket. Each pocket needs its own resolved ring at the right center and orientation. A missing file can leave a listed part at the correct position and still raise an error.",
                    "inlet","Follow the feed to the clamp",
                    "Feed alignment and seal presence are separate checks. A matched feed can have an O-ring error. Click the error to zoom to the plate opening and its mating recess.",
                    "info","Know the limits",
                    "The .002 in placement allowance is for CAD matching only. Check unsupported fittings, banjo seals and clamp internals separately. Geometry cannot establish pressure capability or leak tightness.");
                sections[4]=Topic("Read the results and inspect the model",
                    "error","Error",
                    "Inspect a missing or incorrect component, conflicting colors or a blocked path. For a missing file, check the assembly link before assuming the physical part is absent.",
                    "review","Review, Contact or Unmeasured",
                    "Check an exception against design intent. Contact may be an intended connection. Unmeasured means Solid Edge could not provide the distance. Hover over the status for the reason.",
                    "ok","Matched and Traced",
                    "Matched refers to the specific hardware or alignment test. Traced means a route reaches a recognized inlet and outlet. Verify intended destinations and any missing branches separately.",
                    "zoom","Inspect the two faces",
                    "Click a row to zoom. Cyan marks the plate passage, magenta the other feature and yellow a full trace. Use the arrow keys to step through rows. Restore view returns to the starting camera. The checker does not save or repair files.");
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
                var back=owner.Caption("Read-only   /   Keep this window open while checking the fixture.",false,Muted,9);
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
                picture.Image=owner.images["guide-"+diagrams[index]];
                picture.AccessibleName=names[index];
                step.Text="Fixture Circuit Checker v0.5    /    "+(page+1)+" of "+names.Length;
                previous.Enabled=page>0;
                next.Enabled=page+1<names.Length;
            }
        }
    }
}
