using System;
using System.Drawing;
using System.Windows.Forms;

namespace FixtureChecker
{
    internal sealed partial class CheckerWindow
    {
        static readonly Color Ink=Color.FromArgb(28,53,66), Teal=Color.FromArgb(0,100,104),
            Muted=Color.FromArgb(49,75,89), Pale=Color.FromArgb(237,244,246),
            Line=Color.FromArgb(207,222,227), Danger=Color.FromArgb(174,43,44),
            Amber=Color.FromArgb(142,82,0), Good=Color.FromArgb(14,110,80);

        // Images are shared across grid cells and controls for the life of the
        // window. A drag must not allocate a new bitmap for every repainted cell.
        Image Glyph(string key, Color color, int size=19)
        {
            string id = key + "-" + size + "-" + color.ToArgb();
            Image image;
            if (!images.TryGetValue(id,out image)) images[id] = image = GraphicsKit.Icon(key,size,color);
            return image;
        }

        Button ActionButton(string name,string text,string key,string hint,bool primary=false)
        {
            var b = new Button { Name=name, Text=" "+text, AccessibleName=text, AutoSize=true,
                AutoSizeMode=AutoSizeMode.GrowAndShrink, FlatStyle=FlatStyle.Flat,
                BackColor=primary ? Teal : Color.White, ForeColor=primary ? Color.White : Ink,
                Anchor=AnchorStyles.Left, Margin=new Padding(2,2,3,2), Padding=new Padding(9,4,9,4),
                TextImageRelation=TextImageRelation.ImageBeforeText, UseVisualStyleBackColor=false,
                Image=Glyph(key,primary?Color.White:Teal), Cursor=Cursors.Hand };
            b.FlatAppearance.BorderColor=primary?Teal:Line;
            b.FlatAppearance.MouseOverBackColor=primary?Color.FromArgb(0,123,127):Pale;
            tips.SetToolTip(b,hint);
            return b;
        }

        Label Caption(string text, bool bold=false, Color? color=null, float size=10.5f)
        {
            return new Label { Text=text, AutoSize=true, UseMnemonic=false, ForeColor=color??Ink,
                Anchor=AnchorStyles.Left, Margin=new Padding(4,3,5,3),
                Font=new Font(bold?"Segoe UI":"Segoe UI Semibold",Math.Max(size,10.5f),bold?FontStyle.Bold:FontStyle.Regular) };
        }

        // The variable dimension receives all remaining space. Auto-sized controls
        // keep their labels and image margins when Windows scales the form.
        static TableLayoutPanel Stack(int rows,int flexible)
        {
            var box = new TableLayoutPanel { ColumnCount=1, RowCount=rows, Dock=DockStyle.Fill, Margin=Padding.Empty };
            box.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            for(int i=0;i<rows;i++) box.RowStyles.Add(i==flexible ?
                new RowStyle(SizeType.Percent,100) : new RowStyle(SizeType.AutoSize));
            return box;
        }

        static TableLayoutPanel Strip(int flexible,params Control[] fields)
        {
            var row = new TableLayoutPanel { AutoSize=true, Dock=DockStyle.Top, Margin=Padding.Empty,
                ColumnCount=fields.Length, RowCount=1 };
            for (int i=0;i<fields.Length;i++)
            {
                row.ColumnStyles.Add(i==flexible?new ColumnStyle(SizeType.Percent,100):new ColumnStyle(SizeType.AutoSize));
                row.Controls.Add(fields[i],i,0);
            }
            return row;
        }

        PictureBox Picture(Image img)
        {
            return new PictureBox { Image=img, Width=img.Width, Height=img.Height, Anchor=AnchorStyles.Left,
                SizeMode=PictureBoxSizeMode.CenterImage, Margin=new Padding(4) };
        }

        void BuildWindow()
        {
            var layout=Stack(6,3);
            layout.Padding=new Padding(16,8,16,7);
            Controls.Add(layout);
            // Use the original PNG for the in-window logo. Converting the
            // multi-resolution shell icon can lose the PNG alpha channel.
            using (var stream=typeof(CheckerWindow).Assembly.GetManifestResourceStream("FixtureChecker.Logo"))
            using (var logo=Image.FromStream(stream)) images["product"]=new Bitmap(logo,34,34);
            guide=ActionButton("QuickGuide","Quick guide","overview","Show the illustrated guide. Click Back to return to your results.");
            var manual=ActionButton("HowTo","How to Use this Macro","help","Open the instructions, checking rules and result key. Press F1 anytime.");
            manual.Click+=delegate { OpenHelp(); };
            KeyPreview=true;
            KeyDown+=delegate(object sender,KeyEventArgs e) {
                if(e.KeyCode==Keys.F1) { e.Handled=true; e.SuppressKeyPress=true; OpenHelp(); }
            };
            restore=ActionButton("RestoreView","Reset view","restore","Clear highlights and restore the camera and both clearance limits.");
            var title=Caption(Title,true,Ink,14);
            var version=Caption(" v0.9 ",true,Teal,9);
            version.BackColor=Pale;
            version.Padding=new Padding(4,3,4,3);
            colorWarning=Caption("",true,Amber,9);
            colorWarning.Name="ColorWarning";
            colorWarning.Visible=false;
            // Draw in the reserved margin. WinForms Label positions an
            // assigned Image inside the same padded rectangle as its text.
            colorWarning.Padding=new Padding(27,4,7,4);
            colorWarning.Paint+=delegate(object sender,PaintEventArgs e) {
                e.Graphics.DrawImageUnscaled(Glyph("review",Amber,17),5,(colorWarning.Height-17)/2);
            };
            colorWarning.BackColor=Color.FromArgb(255,247,226);
            tips.SetToolTip(colorWarning,"This run allows uncolored drills. Tracing and clearance checks start from colored passages only.");
            layout.Controls.Add(Strip(3,Picture(images["product"]),title,version,new Label { AutoSize=true },
                restore,guide,manual),0,0);

            load=ActionButton("LoadParts","Load active file","load","Refresh after switching documents or changing visibility, placements or circuit colors.");
            run=ActionButton("Check","Run checks","scan","Check the selected parts. Run again after changing the assembly options or maximum air sensing diameter.",true);
            cancel=ActionButton("Cancel","Cancel","stop","Stop the scan after the current Solid Edge call.");
            tips.SetToolTip(parts,"Choose parts at any assembly level. Search by part or subassembly and hover over a row for the full path.");
            fileName=Caption("",false,Muted);
            fileName.Name="ActiveFile";
            fileName.AutoEllipsis=true;
            fileName.AutoSize=false;
            fileName.TextAlign=ContentAlignment.MiddleLeft;
            fileName.Dock=DockStyle.Fill;
            var file=Strip(1,load,fileName);
            var source=new TableLayoutPanel { Name="FileBar",Dock=DockStyle.Top,AutoSize=true,RowCount=1,ColumnCount=4,
                Margin=new Padding(3,5,3,7),Padding=new Padding(6,4,4,4),BackColor=Color.FromArgb(255,248,209) };
            source.Paint+=delegate(object sender,PaintEventArgs e) {
                using(var edge=new Pen(Color.FromArgb(227,195,83)))
                    e.Graphics.DrawRectangle(edge,0,0,source.Width-1,source.Height-1);
            };
            source.SizeChanged+=delegate { source.Invalidate(); };
            source.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,52));
            source.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,48));
            source.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            source.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            source.Controls.Add(file,0,0);
            source.Controls.Add(parts,1,0);
            source.Controls.Add(run,2,0);
            source.Controls.Add(cancel,3,0);
            run.Padding=new Padding(16,4,16,4);
            layout.Controls.Add(source,0,1);
            layout.Controls.Add(BuildOptions(),0,2);

            layout.Controls.Add(BuildResultsFrame(),0,3);

            var message=Stack(2,1);
            status=Caption("",true);
            status.Name="Status";
            status.AutoSize=false;
            status.Dock=DockStyle.Fill;
            status.Height=Font.Height+4;
            status.AutoEllipsis=true;
            detail=Caption("",false,Muted);
            detail.Name="Detail";
            detail.AutoSize=false;
            detail.Dock=DockStyle.Fill;
            detail.AutoEllipsis=true;
            detail.Margin=new Padding(4,0,4,2);
            message.RowStyles[0]=new RowStyle(SizeType.Absolute,Font.Height+8);
            message.Controls.Add(status,0,0);
            message.Controls.Add(detail,0,1);
            signal=Picture(Glyph("info",Teal,26));
            var bar=Strip(1,signal,message);
            bar.Name="MessageBar";
            bar.BackColor=Pale;
            bar.AutoSize=false;
            bar.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            bar.Height=3*Font.Height+9;
            bar.Padding=new Padding(6,3,4,3);
            bar.Margin=new Padding(0,7,0,2);
            layout.Controls.Add(bar,0,4);
            var readOnly=Caption("No model saves   /   Rerun after edits",false,Muted,9);
            readOnly.Anchor=AnchorStyles.Right;
            tips.SetToolTip(readOnly,"The checker does not save or change model geometry. Run again after editing the model.");
            tips.SetToolTip(scanLabel,"Scope and run number of the completed scan. Switches in Options apply to the next run.");
            layout.Controls.Add(Strip(4,Legend("Passage",Color.FromArgb(0,202,218)),
                Legend("Other feature",Color.FromArgb(210,37,185)),Legend("Circuit trace",Color.FromArgb(247,206,30)),colorWarning,scanLabel,readOnly),0,5);

            guidePage=BuildGuide();
            basicPage=BuildBasic();
        }

        Control BuildResultsFrame()
        {
            // Keep the tabs and their shared page in one coordinate system.
            // The list can scroll or shrink for a message without moving the tabs.
            var frame=new TableLayoutPanel { Name="ResultsFrame",RowCount=2,ColumnCount=2,
                Dock=DockStyle.Fill,Margin=new Padding(3,0,3,9) };
            frame.RowStyles.Add(new RowStyle(SizeType.Absolute,Font.Height*3+9));
            frame.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            var tabFont=new Font("Segoe UI",12.5f,FontStyle.Bold);
            frame.Disposed+=delegate { tabFont.Dispose(); };
            for(int i=0;i<2;i++)
            {
                int n=i;
                frame.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
                var tab=new ResultTab(i==0?"CircuitTab":"HardwareTab",
                    i==0?"Circuit Clearance & Connections":"Sealing & Plugging",tabFont);
                sectionButtons[i]=tab;
                tab.Click+=delegate { ChangeSection(n); };
                tips.SetToolTip(tab,i==0?"Review gap distances, possible cross-feeds and unverified paths.":
                    "Review plugs, O-rings, fittings and mating faces. Include seals and plugs to check these on the next run.");
                frame.Controls.Add(tab,i,0);
            }
            body.Margin=new Padding(8,0,8,8);
            frame.Controls.Add(body,0,1);
            frame.SetColumnSpan(body,2);
            frame.Paint+=PaintResultsFrame;
            frame.SizeChanged+=delegate { frame.Invalidate(); };
            return frame;
        }

        void PaintResultsFrame(object sender,PaintEventArgs e)
        {
            // Follow the actual button edges, including at odd window widths.
            // The two-pixel stroke sits in the margins, clear of the pointer
            // below the active tab and the scrollbar inside the page.
            var size=((Control)sender).ClientSize;
            var active=sectionButtons[section];
            int seam=sectionButtons[1-section].Bottom+1;
            int left=1, right=size.Width-1, bottom=size.Height-1;
            if(right<=left || bottom<=seam) return;
            int step=section==0 ? active.Right+1 : active.Left-1;
            int topLeft=section==0 ? 1 : seam, topRight=section==0 ? seam : 1;
            using(var edge=new Pen(Color.FromArgb(0,128,94),2))
                e.Graphics.DrawPolygon(edge,new[] {
                    new Point(left,topLeft),new Point(step,topLeft),new Point(step,topRight),
                    new Point(right,topRight),new Point(right,bottom),new Point(left,bottom) });
        }

        Control Legend(string text, Color color)
        {
            var label=Caption(text,false,Muted,9);
            label.Padding=new Padding(19,0,8,0);
            tips.SetToolTip(label,text=="Passage"?"Cyan marks the selected passage.":text=="Other feature"?
                "Magenta marks the second feature or all holes highlighted by the slider.":"Yellow follows the connected route.");
            label.Paint+=delegate(object sender,PaintEventArgs e) {
                using(var brush=new SolidBrush(color)) e.Graphics.FillRectangle(brush,1,(label.Height-10)/2,12,10);
                e.Graphics.DrawRectangle(Pens.DarkSlateGray,1,(label.Height-10)/2,12,10);
            };
            return label;
        }

        Control BuildGuide()
        {
            var guidePanel=Stack(4,1);
            guidePanel.AutoScroll=true;
            guidePrompt=Caption("",true,Ink,12);
            guidePrompt.Margin=new Padding(4,8,4,11);
            guidePanel.Controls.Add(guidePrompt,0,0);
            var cards=new TableLayoutPanel { ColumnCount=4,RowCount=1,Dock=DockStyle.Fill,Margin=Padding.Empty,MinimumSize=new Size(0,242) };
            string[] keys={"gap","trace","plug","seal"};
            string[] titles={"Measure gaps","Follow a circuit","Check plugs","Find missing seals"};
            string[] copy={
                "Start at .250 in. Drag the slider to highlight close pairs without changing the two minimums in Options.",
                "Color each circuit drill. Custom colors are detected automatically. Counterbores, countersinks and spotfaces can stay plain.",
                "In a full check, inspect each plug against its seat. Size, position and direction must match the opening.",
                "A full check verifies O-rings and mating surfaces separately. Inspect a finding to see its location." };
            for (int i=0;i<4;i++)
            {
                cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,25));
                var card=Stack(3,2);
                card.BackColor=Color.FromArgb(245,249,250);
                card.Margin=new Padding(4,3,4,5);
                card.Padding=new Padding(10,7,10,8);
                var image=GraphicsKit.Sketch(keys[i],410,192);
                images.Add("guide-"+keys[i],image);
                var picture=new PictureBox { Image=image,SizeMode=PictureBoxSizeMode.Zoom,Dock=DockStyle.Top,Height=107,
                    AccessibleName=titles[i] };
                tips.SetToolTip(picture,copy[i]);
                var headline=Caption(titles[i],true,Teal,11);
                var note=Caption(copy[i],false,Ink);
                note.AutoSize=false;
                note.Dock=DockStyle.Fill;
                card.Controls.Add(picture,0,0);
                card.Controls.Add(headline,0,1);
                card.Controls.Add(note,0,2);
                cards.Controls.Add(card,i,0);
            }
            guidePanel.Controls.Add(cards,0,1);
            var key=Strip(6,Picture(Glyph("error",Danger)),Caption("Fix",true,Danger),
                Picture(Glyph("review",Amber)),Caption("Review",true,Amber),
                Picture(Glyph("ok",Good)),Caption("Matched",true,Good),
                Caption("Expand an issue to see its locations. Click a row to zoom in and highlight the features.",false,Muted));
            key.Margin=new Padding(4,7,4,4);
            guidePanel.Controls.Add(key,0,2);
            guidePanel.Controls.Add(Caption("All Visible Parts includes visible parts inside subassemblies. Show the required hardware before running a full check.",false,Muted),0,3);
            return guidePanel;
        }
    }
}
