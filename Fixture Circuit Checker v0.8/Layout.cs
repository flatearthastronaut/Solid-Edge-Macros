using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace FixtureChecker
{
    internal sealed partial class CheckerWindow
    {
        static readonly Color Ink=Color.FromArgb(28,53,66), Teal=Color.FromArgb(0,100,104),
            Muted=Color.FromArgb(75,99,113), Pale=Color.FromArgb(237,244,246),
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

        Label Caption(string text, bool bold=false, Color? color=null, float size=10)
        {
            return new Label { Text=text, AutoSize=true, UseMnemonic=false, ForeColor=color??Ink,
                Anchor=AnchorStyles.Left, Margin=new Padding(4,3,5,3),
                Font=new Font(Font.FontFamily,size,bold?FontStyle.Bold:FontStyle.Regular) };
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
            var layout=Stack(7,4);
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
            var title=Caption(Title,true,Ink,14);
            var version=Caption(" v0.8 ",true,Teal,9);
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
                BuildViewToggle(),guide,manual),0,0);

            load=ActionButton("LoadParts","Load active file","load","Refresh after switching documents or changing visibility, placements or circuit colors.");
            run=ActionButton("Check","Run checks","scan","Check the selected parts. Run again after changing the assembly options or maximum air sensing diameter.",true);
            cancel=ActionButton("Cancel","Cancel","stop","Stop the scan after the current Solid Edge call.");
            tips.SetToolTip(parts,"Choose parts at any assembly level. Search by part or subassembly and hover over a row for the full path.");
            includeExternal.AccessibleDescription="Add visible color-coded tubes and adjoining fittings to the selected parts on the next scan. Seals and plugs are optional.";
            tips.SetToolTip(includeExternal,includeExternal.AccessibleDescription);
            tips.SetToolTip(includeHardware,"For the next scan, also check installed plugs, seals and mating components. Leave clear during circuit design.");
            includeExternal.CheckedChanged+=StageChanged;
            includeHardware.CheckedChanged+=StageChanged;
            var source=Strip(1,load,parts,Picture(Glyph("external",Teal)),includeExternal,
                Picture(Glyph("seal",Teal)),includeHardware,run,cancel);
            source.Margin=new Padding(0,6,0,7);
            layout.Controls.Add(source,0,1);

            tabs[0]=ActionButton("OverviewTab","Overview","overview","See totals by circuit. Click a circuit to highlight its route.");
            tabs[1]=ActionButton("ClearancesTab","Clearances","clearance","Adjust gap limits and the maximum air sensing diameter. Inspect individual pairs or highlight a group.");
            tabs[2]=ActionButton("IntegrityTab","All checks","integrity","Show the complete integrity table with filters for each kind of check.");
            for(int i=0;i<tabs.Length;i++)
            {
                int n=i;
                tabs[i].Click+=delegate { ShowPage((Page)n); };
                tabs[i].FlatAppearance.BorderSize=0;
                tabs[i].FlatAppearance.MouseOverBackColor=Color.Empty;
                tabs[i].Padding=new Padding(6,2,6,2);
            }
            restore=ActionButton("RestoreView","Reset view","restore","Remove checker highlights and return to the original zoom and typed limits.");
            circuits.DrawItem += DrawFilter;
            circuits.ItemHeight=Font.Height+5;
            tips.SetToolTip(circuits,"Filter by circuit. A clearance pair belongs to both of its circuit colors.");
            var filter=Picture(Glyph("filter",Muted));
            partFilter.DrawMode=DrawMode.OwnerDrawFixed;
            partFilter.ItemHeight=Font.Height+5;
            partFilter.DrawItem+=DrawPartFilter;
            partFilter.SelectedIndexChanged+=delegate {
                tips.SetToolTip(partFilter,partFilter.SelectedIndex>0 ? (string)partFilter.SelectedItem :
                    "Show checks involving this part. Traces still show every connected part in the path.");
            };
            sectionButtons[0]=ActionButton("CircuitTab","Circuit Clearance && Connections","trace","Check drill clearances and trace paths through the selected parts.");
            sectionButtons[1]=ActionButton("HardwareTab","Sealing && Plugging","seal","Inspect plugs, O-rings, seal seats and mating surfaces.");
            var categories=new TableLayoutPanel {AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,
                RowCount=1,ColumnCount=2,Dock=DockStyle.Top,Margin=Padding.Empty};
            categories.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            for(int i=0;i<2;i++)
            {
                int n=i;
                categories.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,i==0?54:46));
                var tab=sectionButtons[i];
                tab.Click+=delegate { ChangeSection(n); };
                tab.Dock=DockStyle.Fill;
                tab.Font=new Font(Font.FontFamily,11,FontStyle.Bold);
                tab.Padding=new Padding(6,7,6,7);
                tab.FlatAppearance.BorderSize=0;
                categories.Controls.Add(tab,i,0);
            }
            var navigation=Strip(0,categories,restore);
            navigation.Margin=new Padding(0,1,0,5);
            layout.Controls.Add(navigation,0,2);
            detailBar=Strip(4,tabs[0],tabs[1],tabs[2],filter,partFilter,circuits);
            detailBar.Margin=new Padding(0,1,0,4);
            layout.Controls.Add(detailBar,0,3);
            layout.Controls.Add(body,0,4);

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
            bar.BackColor=Pale;
            bar.AutoSize=false;
            bar.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            bar.Height=3*Font.Height+9;
            bar.Padding=new Padding(6,3,4,3);
            bar.Margin=new Padding(0,7,0,2);
            layout.Controls.Add(bar,0,5);
            var readOnly=Caption("No model saves   /   Run again after edits",false,Muted,9);
            readOnly.Anchor=AnchorStyles.Right;
            layout.Controls.Add(Strip(4,Legend("Passage",Color.FromArgb(0,202,218)),
                Legend("Other feature",Color.FromArgb(210,37,185)),Legend("Circuit trace",Color.FromArgb(247,206,30)),colorWarning,scanLabel,readOnly),0,6);

            pages[0]=OverviewPage();
            pages[1]=ClearancePage();
            pages[2]=IntegrityPage();
            guidePage=BuildGuide();
            basicPage=BuildBasic();
        }

        Control Legend(string text, Color color)
        {
            var label=Caption(text,false,Muted,9);
            label.Padding=new Padding(19,0,8,0);
            label.Paint+=delegate(object sender,PaintEventArgs e) {
                using(var brush=new SolidBrush(color)) e.Graphics.FillRectangle(brush,1,(label.Height-10)/2,12,10);
                e.Graphics.DrawRectangle(Pens.DarkSlateGray,1,(label.Height-10)/2,12,10);
            };
            return label;
        }

        Control OverviewPage()
        {
            var panel=Stack(4,2);
            var cards=new TableLayoutPanel { ColumnCount=4,RowCount=1,Dock=DockStyle.Top,Height=90,Margin=Padding.Empty };
            string[] icons={"error","review","clearance","plug"};
            string[] labels={"Integrity errors","Integrity reviews","Clearance pairs","Plugs matched"};
            for (int i=0;i<4;i++)
            {
                int n=i;
                cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,25));
                var b=new MetricButton { Name="Metric"+i, Margin=new Padding(3), Cursor=Cursors.Hand,
                    FlatStyle=FlatStyle.Flat, Next=Glyph("arrow",Muted,18), TabStop=true };
                tips.SetToolTip(b,"Open "+labels[i].ToLowerInvariant()+".");
                b.Dock=DockStyle.Fill;
                b.AutoSize=false;
                b.Font=new Font(Font.FontFamily,11,FontStyle.Bold);
                b.TextAlign=ContentAlignment.MiddleLeft;
                b.ImageAlign=ContentAlignment.MiddleLeft;
                b.Click+=delegate { OpenMetric(n); };
                cards.Controls.Add(b,i,0);
                tiles[i]=b;
            }
            panel.Controls.Add(cards,0,0);
            routeTitle=Caption("Circuit paths",true,Ink,11);
            routeTitle.Margin=new Padding(3,13,0,8);
            panel.Controls.Add(routeTitle,0,1);
            routes=MakeGrid("OverviewGrid","Circuit","Path","Parts","Faces","Plugs matched","Errors","Review","Gap pairs","Action");
            routes.RowTemplate.MinimumHeight=43;
            panel.Controls.Add(routes,0,2);
            panel.Controls.Add(Caption("Each row is one connected path. Hover over Parts to see the component list. A shared gap counts once in the total.",false,Muted,9),0,3);
            return panel;
        }

        // These remain ordinary keyboard-accessible buttons. Drawing the count
        // separately keeps it legible beside its label and the navigation arrow.
        sealed class MetricButton : Button
        {
            public Image Next;
            public string Count, Description;
            bool hover;
            protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover=true; Invalidate(); }
            protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover=false; Invalidate(); }
            protected override void OnPaint(PaintEventArgs e)
            {
                var g=e.Graphics;
                g.Clear(BackColor);
                if(Count==null) return;
                int pad=Font.Height*2/3;
                int x=pad*2+Image.Width;
                int width=Width-x-Next.Width-pad;
                g.DrawImageUnscaled(Image,pad,(Height-Image.Height)/2);
                g.DrawImageUnscaled(Next,Width-pad-Next.Width,(Height-Next.Height)/2);
                var flags=TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|
                    TextFormatFlags.EndEllipsis|TextFormatFlags.NoPadding;
                using(var number=new Font(Font.FontFamily,Count.Length<5?19:10,FontStyle.Bold))
                using(var caption=new Font(Font.FontFamily,10,FontStyle.Bold))
                {
                    int top=(Height-number.Height-caption.Height)/2;
                    TextRenderer.DrawText(g,Count,number,new Rectangle(x,top,width,number.Height),ForeColor,flags);
                    TextRenderer.DrawText(g,Description,caption,new Rectangle(x,top+number.Height,width,caption.Height),ForeColor,flags);
                }
                if(hover || (Focused && ShowFocusCues))
                    using(var p=new Pen(ForeColor,2)) g.DrawRectangle(p,1,1,Width-2,Height-2);
            }
        }

        readonly CheckBox basicExclusion=new CheckBox {Name="BasicExcludeCounterbores"};
        readonly CheckBox excludeCounterbores=new CheckBox {Name="ExcludeCounterbores"};

        Control CounterboreOption(CheckBox box)
        {
            box.Text="Exclude face-seal and SAE port counterbores";
            box.AutoSize=true;
            box.Anchor=AnchorStyles.Left;
            box.ForeColor=Teal;
            box.Margin=new Padding(2,2,10,2);
            var symbol=Picture(Glyph("seal",Teal));
            string help="Skip recognized face-seal recesses and SAE entrances on either side of a gap. "+
                "Keep the drilled passages and taps. Clear to include the recesses. No rescan needed.";
            tips.SetToolTip(box,help);
            tips.SetToolTip(symbol,help);
            box.CheckedChanged+=delegate {
                if(updating || busy) return;
                updating=true;
                basicExclusion.Checked=excludeCounterbores.Checked=box.Checked;
                updating=false;
                bool previewCutoff=temporary || debounce.Enabled;
                // Select the cached minima for these surfaces, including any
                // deeper drill previously hidden behind a closer recess.
                if(selected[0] is Finding) { selected[0]=null; inspecting[0]=false; }
                ApplyLimits();
                if(previewCutoff && cache!=null) HighlightBelow();
            };
            var row=Strip(-1,symbol,box);
            row.Dock=DockStyle.None;
            row.Anchor=AnchorStyles.Right;
            return row;
        }

        Control ClearancePage()
        {
            var panel=Stack(4,3);
            reset=ActionButton("Reset","Restore defaults","reset","Reset minimum gaps and the slider to .250 in, air sensing to .0625 in and exclude face-seal and SAE port counterbores.");
            var first=Caption("Between circuits (in)");
            var second=Caption("To other holes (in)");
            passages.Anchor=holes.Anchor=sensing.Anchor=AnchorStyles.Left;
            tips.SetToolTip(passages,"Minimum wall between two different circuits. Same-color pairs are excluded.");
            tips.SetToolTip(holes,"Minimum wall from a passage to an unclassified bore, pilot, counterbore or screw hole.");
            // Reverse a private copy of the inlet symbol to show air escaping
            // through the tip. Keep the shared glyph intact for the other views.
            var outlet=new Bitmap(Glyph("inlet",Teal));
            outlet.RotateFlip(RotateFlipType.Rotate180FlipNone);
            images.Add("sensingOutlet",outlet);
            var symbol=Picture(outlet);
            symbol.Margin=new Padding(15,4,0,4);
            var diameter=Caption("Max air sensing \u00D8 (in)");
            sensingHint=Caption("Next run",false,Muted,9);
            sensingHint.Name="SensingHint";
            sensing.AccessibleDescription="Maximum outlet diameter for a straight or stepped air sensing passage with a fixture-side face seal. Run checks to apply.";
            foreach (Control field in new Control[]{symbol,diameter,sensing,sensingHint})
                tips.SetToolTip(field,sensing.AccessibleDescription);
            panel.Controls.Add(Strip(9,Picture(Glyph("clearance",Teal)),first,passages,
                second,holes,symbol,diameter,sensing,sensingHint,new Label {AutoSize=true},reset),0,0);
            highlight=ActionButton("HighlightAll","Highlight all","highlight","Highlight both holes of every measured pair below the slider value in magenta.");
            cutoff=Caption("",true,Color.FromArgb(147,24,119));
            cutoff.Name="CutoffLabel";
            tips.SetToolTip(slider,"Drag to use one temporary limit. Left and right arrows change it by .001 inch. Reset view returns to your typed limits.");
            slider.Height=42;
            var bar=Strip(3,highlight,cutoff,Caption("0.000"),slider,Caption("0.500"));
            bar.Margin=new Padding(0,4,0,0);
            panel.Controls.Add(bar,0,1);
            gapTitle=Caption("",true,Teal);
            gapTitle.Margin=new Padding(3,4,3,8);
            panel.Controls.Add(Strip(0,gapTitle,CounterboreOption(excludeCounterbores)),0,2);
            gaps=MakeGrid("ClearancesGrid","Status","Gap (in)","Target (in)","Component","Circuit","Passage face","Against","Other face");
            panel.Controls.Add(gaps,0,3);
            return panel;
        }

        Control IntegrityPage()
        {
            var panel=Stack(2,1);
            trace=ActionButton("Trace","Trace circuit","trace","Choose one circuit or select a result to trace that connected group in yellow.");
            checkTitle=Caption("",true,Teal);
            checkTitle.Anchor=AnchorStyles.Right;
            issues.Margin=new Padding(11,3,13,3);
            tips.SetToolTip(issues,"Keep only errors and items requiring review.");
            var row=Strip(4,Picture(Glyph("filter",Muted)),type,issues,trace,checkTitle);
            row.Margin=new Padding(0,2,0,7);
            panel.Controls.Add(row,0,0);
            checks=MakeGrid("IntegrityGrid","Status","Circuit","Check","Component","Faces","Detail");
            panel.Controls.Add(checks,0,1);
            return panel;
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
                "Start at .250 in. In Detailed View, drag the slider to highlight every measured pair below one limit.",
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
            var key=Strip(6,Picture(Glyph("error",Danger)),Caption("Error",true,Danger),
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
