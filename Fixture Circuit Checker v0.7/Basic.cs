using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace FixtureChecker
{
    internal sealed partial class CheckerWindow
    {
        Control listPanel,inspectPanel,emptyPanel;
        Panel issueList;
        Label listTitle,emptyTitle,emptyNote,groupTitle,position,location,description,nextStep;
        Button fullCheck,previousIssue,nextIssue,zoomIssue,traceIssue,limits;
        PictureBox emptyArt,issueArt;
        Advice opened;
        int itemIndex;

        Control BuildBasic()
        {
            var container=new Panel { Dock=DockStyle.Fill,Margin=Padding.Empty,Name="BasicPage" };
            var list=Stack(2,1);
            listTitle=Caption("",true,Ink,13);
            listTitle.Name="ListTitle";
            limits=ActionButton("EditLimits","Clearance settings","slider","Open Detailed View to adjust both minimums and the temporary slider.");
            limits.Click+=delegate { detailed=true; ShowPage(Page.Clearances); };
            var heading=Strip(0,listTitle,limits);
            heading.Margin=new Padding(0,5,0,8);
            list.Controls.Add(heading,0,0);
            issueList=new Panel {Name="IssueList",AutoScroll=true,Dock=DockStyle.Fill,Margin=Padding.Empty};
            list.Controls.Add(issueList,0,1);
            listPanel=list;

            // Skipped, incomplete and empty are separate states. An empty
            // hardware list must never imply that an unrun check passed.
            emptyTitle=Caption("",true,Ink,15);
            emptyTitle.Name="EmptyTitle";
            emptyNote=Caption("",false,Muted,11);
            emptyNote.MaximumSize=new Size(570,0);
            emptyNote.Margin=new Padding(4,8,4,14);
            fullCheck=ActionButton("RunFull","Run full check","scan","Read the current assembly again and check the circuits, seals and plugs.",true);
            fullCheck.Click+=delegate {
                updating=true;
                includeHardware.Checked=true;
                updating=false;
                ScanPart();
            };
            emptyArt=Picture(Glyph("info",Teal,70));
            var empty=Stack(5,0);
            empty.RowStyles[4]=new RowStyle(SizeType.Percent,100);
            empty.Controls.Add(emptyTitle,0,1);
            empty.Controls.Add(emptyNote,0,2);
            empty.Controls.Add(fullCheck,0,3);
            emptyPanel=SplitIllustration(emptyArt,empty);

            var inspect=Stack(2,1);
            var back=ActionButton("AllIssues","All issues","back","Return to the issue list for this tab.");
            back.Click+=delegate { inspecting[section]=false; RefreshResults(); };
            groupTitle=Caption("",true,Ink,12);
            position=Caption("",true,Teal,11);
            position.Name="Position";
            previousIssue=ActionButton("PreviousIssue","Previous","back","Show the previous location.");
            nextIssue=ActionButton("NextIssue","Next","arrow","Show the next location.",true);
            previousIssue.Click+=delegate { Inspect(opened,itemIndex-1); };
            nextIssue.Click+=delegate { Inspect(opened,itemIndex+1); };
            var pager=Strip(1,back,groupTitle,previousIssue,position,nextIssue);
            pager.Margin=new Padding(0,6,0,8);
            inspect.Controls.Add(pager,0,0);

            issueArt=new PictureBox { Dock=DockStyle.Fill,Margin=new Padding(18,18,24,18) };
            issueArt.Paint+=delegate(object sender,PaintEventArgs e) {
                if(opened!=null) IssueArt.Draw(e.Graphics,issueArt.ClientRectangle,opened.Icon);
            };
            tips.SetToolTip(issueArt,"Illustration of the check. Use Show in Solid Edge to see your model.");
            var text=Stack(6,0);
            text.RowStyles[5]=new RowStyle(SizeType.Percent,100);
            // Wrap the text to its own column. Avoid an unnecessary pair
            // of scrollbars when a wide window is restored to normal size.
            var scroll=new Panel {Dock=DockStyle.Fill,AutoScroll=true,Margin=Padding.Empty};
            text.Dock=DockStyle.Top;
            text.AutoSize=true;
            text.AutoSizeMode=AutoSizeMode.GrowAndShrink;
            scroll.Controls.Add(text);
            location=Caption("",true,Ink,14);
            location.Name="Location";
            description=Caption("",false,Muted,10);
            description.Name="Description";
            nextStep=Caption("",true,Teal,11);
            nextStep.Margin=new Padding(4,12,4,14);
            scroll.SizeChanged+=delegate {
                int w=Math.Max(100,scroll.ClientSize.Width-36);
                text.MinimumSize=new Size(0,Math.Max(0,scroll.ClientSize.Height-4));
                location.MaximumSize=description.MaximumSize=nextStep.MaximumSize=new Size(w,0);
            };
            zoomIssue=ActionButton("ZoomIssue","Show in Solid Edge","zoom","Zoom to the selected location and highlight it.",true);
            zoomIssue.Click+=delegate { ShowHit(selected[section]); };
            traceIssue=ActionButton("TraceIssue","Trace circuit","trace","Show the connected path in yellow.");
            traceIssue.Click+=delegate { ShowHit(TraceFor(selected[section])); };
            text.Controls.Add(location,0,1);
            text.Controls.Add(description,0,2);
            text.Controls.Add(nextStep,0,3);
            text.Controls.Add(Strip(2,zoomIssue,traceIssue,new Label {AutoSize=true}),0,4);
            inspect.Controls.Add(SplitIllustration(issueArt,scroll),0,1);
            inspectPanel=inspect;
            container.Controls.AddRange(new Control[]{listPanel,emptyPanel,inspectPanel});
            return container;
        }

        static Control SplitIllustration(Control picture,Control text)
        {
            var panel=new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,
                BackColor=Color.FromArgb(245,249,250),Padding=new Padding(18,12,18,12),Margin=new Padding(2,6,2,3) };
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,32));
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,68));
            panel.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            if(picture.Dock==DockStyle.None) picture.Anchor=AnchorStyles.None;
            panel.Controls.Add(picture,0,0);
            panel.Controls.Add(text,1,0);
            return panel;
        }

        void Empty(string icon,Color color,string title,string note,bool offerRun=false)
        {
            emptyArt.Image=Glyph(icon,color,70);
            emptyTitle.Text=title;
            emptyTitle.ForeColor=color;
            emptyNote.Text=note;
            fullCheck.Visible=offerRun;
            fullCheck.Enabled=offerRun && parts.SelectedNames.Length>0;
            emptyPanel.Visible=true;
        }

        // The number of buttons scales with distinct problems, never with
        // the number of faces. Reuse controls while paging through a group.
        void FillList(List<Advice> rows)
        {
            int errors=rows.Where(r=>r.Error).Sum(r=>r.Items.Length);
            int review=rows.Sum(r=>r.Items.Length)-errors;
            listTitle.Text=(errors>0?errors+" to fix":"")+(errors>0 && review>0?"     /     ":"")+
                (review>0?review+" to review":"");
            limits.Visible=section==0;
            issueList.SuspendLayout();
            try
            {
                while(issueList.Controls.Count>rows.Count) issueList.Controls[0].Dispose();
                for(int i=0;i<rows.Count;i++)
                {
                    var row=rows[i];
                    Button button;
                    if(i<issueList.Controls.Count) button=(Button)issueList.Controls[issueList.Controls.Count-1-i];
                    else
                    {
                        button=new Button {Dock=DockStyle.Top,Height=Math.Max(82,Font.Height*4+8),
                            BackColor=Color.White,FlatStyle=FlatStyle.Flat,Cursor=Cursors.Hand,
                            UseVisualStyleBackColor=false,TabIndex=i};
                        button.FlatAppearance.BorderSize=0;
                        button.FlatAppearance.MouseOverBackColor=Pale;
                        button.FlatAppearance.MouseDownBackColor=Line;
                        button.Paint+=PaintGroup;
                        button.Click+=delegate(object sender,EventArgs e) {
                            var group=(Advice)((Button)sender).Tag;
                            int at=Array.FindIndex(group.Items,x=>SameFinding(x,selected[section]));
                            Inspect(group,Math.Max(0,at));
                        };
                        issueList.Controls.Add(button);
                        button.BringToFront();
                    }
                    button.Name="Inspect"+i;
                    button.Tag=row;
                    button.AccessibleName=(row.Error?"Fix":"Review")+" "+row.Title+". "+row.Hint+" Inspect";
                    button.Invalidate();
                }
            }
            finally { issueList.ResumeLayout(); }
            listPanel.Visible=true;
        }

        void PaintGroup(object sender,PaintEventArgs e)
        {
            var b=(Button)sender;
            var g=e.Graphics;
            var group=b.Tag as Advice;
            if(group==null) return;
            int unit=Font.Height,h=b.Height,w=b.Width,mid=h/2;
            Color severity=group.Error?Danger:Amber;
            var flags=TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;
            using(var pen=new Pen(Line)) g.DrawLine(pen,0,h-1,w,h-1);
            using(var brush=new SolidBrush(severity)) g.FillRectangle(brush,0,6,4,h-12);
            g.DrawImageUnscaled(Glyph(group.Error?"error":"review",severity,20),unit,mid-10);
            TextRenderer.DrawText(g,group.Error?"Fix":"Review",nextStep.Font,new Rectangle(unit+25,0,5*unit,h),severity,flags);
            IssueArt.Draw(g,new Rectangle(unit*7,6,unit*6,h-12),group.Icon);
            int x=unit*14;
            TextRenderer.DrawText(g,group.Title,groupTitle.Font,new Rectangle(x,mid-groupTitle.Font.Height-2,w-x-unit*8,groupTitle.Font.Height),Ink,flags);
            TextRenderer.DrawText(g,group.Hint,Font,new Rectangle(x,mid+2,w-x-unit*8,Font.Height),Muted,flags);
            TextRenderer.DrawText(g,"Inspect",nextStep.Font,new Rectangle(w-7*unit,0,5*unit,h),Teal,flags);
            g.DrawImageUnscaled(Glyph("arrow",Teal,20),w-unit*2,mid-10);
        }

        void Inspect(Advice group,int index)
        {
            if(group==null || index<0 || index>=group.Items.Length) return;
            selected[section]=group.Items[index];
            inspecting[section]=true;
            ShowBasic();
            ShowHit(selected[section]);
        }

        void ShowBasic()
        {
            listPanel.Visible=inspectPanel.Visible=emptyPanel.Visible=false;
            opened=null;
            if(PendingHardware)
            {
                bool partOnly=standalone || (snapshot!=null && !snapshot.Assembly);
                Empty("seal",Teal,"Seals and plugs have not been checked",partOnly ?
                    "Open the fixture assembly in Solid Edge and load the active file to check installed hardware." :
                    "You can finish routing the circuits first. Once the hardware is in place, run a full check to verify the plugs, O-rings and mating surfaces.",
                    !partOnly && parts.SelectedNames.Length>0);
                return;
            }
            var rows=groups.Where(g=>g.Tab==section).ToList();
            if(rows.Count==0)
            {
                if(snapshot==null) return;
                if(snapshot.Circuits.Count==0) Empty("review",Amber,"No colored passages to check","Color the drilled passage walls and run the checks again.");
                else if(section==0 && cache==null) Empty("review",Amber,"Clearance check incomplete","Check the limits in Detailed View and run the checks again.");
                else if(Filtered) Empty("filter",Teal,"No issues match these filters","Choose all parts and all circuits to review the entire scan.");
                else if(snapshot.AllowedUncoloredDrills.HasValue) Empty("review",Amber,"No issues found on the checked passages","Uncolored holes were allowed. Verify any untraced branches manually.");
                else if(section==1 && !snapshot.Integrity.Any(r=>Advice.TabFor(r)==1))
                    Empty("info",Teal,"No seal or plug checks applied","Check the selected parts and visible hardware if you expected a sealing or plugging location.");
                else Empty("ok",Good,section==0?"No circuit issues found":"No sealing or plugging issues found",
                    section==0?"Use Detailed View to follow the traced paths and review the clearance settings." :
                    "Use Detailed View to see the hardware and mating checks.");
                return;
            }
            if(inspecting[section]) opened=rows.FirstOrDefault(g=>g.Items.Any(x=>SameFinding(x,selected[section])));
            if(opened==null)
            {
                inspecting[section]=false;
                FillList(rows);
                return;
            }
            itemIndex=Array.FindIndex(opened.Items,x=>SameFinding(x,selected[section]));
            object item=selected[section]=opened.Items[itemIndex];
            var hit=item as IntegrityFinding;
            var pair=item as Finding;
            groupTitle.Text=(opened.Error?"Fix":"Review")+"    /    "+opened.Title;
            groupTitle.ForeColor=opened.Error?Danger:Amber;
            position.Text=(itemIndex+1)+" of "+opened.Items.Length;
            previousIssue.Enabled=itemIndex>0;
            nextIssue.Enabled=itemIndex+1<opened.Items.Length;
            string circuit=pair!=null?pair.Circuit:hit.Circuit;
            var first=pair!=null?pair.First:hit.First;
            location.Text=String.Join("    /    ",new[]{circuit,first==null?null:first.Selection,first==null?null:first.Feature}
                .Where(x=>!String.IsNullOrWhiteSpace(x)));
            if(location.Text=="") location.Text=opened.Hint;
            description.Text=pair==null?hit.Detail:
                "Against "+pair.Other+"   /   "+pair.Second.Feature+Environment.NewLine+
                (pair.Gap.HasValue?"Gap "+pair.Gap.Value.ToString("0.0000####")+" in":"Gap unmeasured")+
                "     /     Target "+pair.Target.ToString("0.000#####")+" in";
            nextStep.Text=opened.Action;
            zoomIssue.Enabled=first!=null;
            traceIssue.Visible=(hit==null || hit.Check!="Trace") && TraceFor(item)!=null;
            issueArt.Invalidate();
            inspectPanel.Visible=true;
        }
    }
}
