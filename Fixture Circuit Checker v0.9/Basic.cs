using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace FixtureChecker
{
    internal sealed partial class CheckerWindow
    {
        Control basicBar,emptyPanel;
        Label listTitle,reviewTotal,emptyTitle,emptyNote;
        Button fullCheck,traceIssue,collapseAll;
        PictureBox emptyArt,fixIcon,reviewIcon;
        DataGridView issueList;
        Font rowBold;
        readonly HashSet<string>[] expanded={new HashSet<string>(),new HashSet<string>()};
        int listSection=-1;

        Control BuildBasic()
        {
            var container=Stack(2,1);
            container.Name="BasicPage";
            listTitle=Caption("",true,Ink,12);
            listTitle.Name="ListTitle";
            reviewTotal=Caption("",true,Amber,11);
            reviewTotal.Name="ReviewTotal";
            fixIcon=Picture(Glyph("error",Danger));
            reviewIcon=Picture(Glyph("review",Amber));
            listTitle.ForeColor=Danger;
            listTitle.Margin=new Padding(1,3,13,3);
            reviewTotal.Margin=new Padding(1,3,4,3);
            var totals=Strip(4,fixIcon,listTitle,reviewIcon,reviewTotal,new Label { AutoSize=true });
            totals.Dock=DockStyle.Fill;
            foreach(var c in new Control[]{listTitle,fixIcon}) tips.SetToolTip(c,"Findings requiring a correction or confirmation before release.");
            foreach(var c in new Control[]{reviewTotal,reviewIcon}) tips.SetToolTip(c,"Check these findings against the intended design or clearance.");
            traceIssue=ActionButton("TraceIssue","Trace circuit","trace","Select a row belonging to one circuit to see its path in yellow.");
            traceIssue.Click+=delegate { ShowHit(TraceFor(selected[section])); };
            collapseAll=ActionButton("CollapseAll","Collapse all","collapse","Close the expanded groups on this tab.");
            collapseAll.MinimumSize=new Size(TextRenderer.MeasureText(" Collapse all",Font).Width+54,0);
            collapseAll.Click+=delegate {
                var keys=groups.Where(g=>g.Tab==section).Select(g=>g.Key).ToList();
                if(keys.All(expanded[section].Contains)) expanded[section].Clear();
                else expanded[section].UnionWith(keys);
                DisplayIssues(null);
            };
            basicBar=Strip(0,totals,traceIssue,collapseAll);
            basicBar.Margin=new Padding(0,4,0,6);
            container.Controls.Add(basicBar,0,0);
            var contents=new Panel {Dock=DockStyle.Fill,Margin=Padding.Empty};
            issueList=BuildIssueList();
            container.Controls.Add(contents,0,1);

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

            contents.Controls.AddRange(new Control[]{issueList,emptyPanel});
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

        void ShowBasic()
        {
            var rows=groups.Where(g=>g.Tab==section).ToList();
            bool hasIssues=!PendingHardware && rows.Count>0;
            basicBar.Visible=snapshot!=null && hasIssues;
            traceIssue.Visible=collapseAll.Visible=hasIssues;
            issueList.Visible=hasIssues;
            emptyPanel.Visible=false;
            if(!hasIssues)
            {
                issueList.Rows.Clear();
            }
            if(PendingHardware)
            {
                bool partOnly=standalone || (snapshot!=null && !snapshot.Assembly);
                Empty("seal",Teal,"Seals and plugs have not been checked",partOnly ?
                    "Open the fixture assembly in Solid Edge and load the active file to check installed hardware." :
                    "You can finish routing the circuits first. Once the hardware is in place, run a full check to verify the plugs, O-rings and mating surfaces.",
                    !partOnly && parts.SelectedNames.Length>0);
                return;
            }
            if(rows.Count==0)
            {
                if(snapshot==null) return;
                if(snapshot.Circuits.Count==0) Empty("review",Amber,"No colored passages to check","Color the drilled passage walls and run the checks again.");
                else if(section==0 && cache==null) Empty("review",Amber,"Clearance check incomplete","Check the limits in Options and run the checks again.");
                else if(snapshot.AllowedUncoloredDrills.HasValue) Empty("review",Amber,"No issues found on the checked passages","Uncolored holes were allowed. Verify any untraced branches manually.");
                else if(section==1 && !snapshot.Integrity.Any(r=>Advice.TabFor(r)==1))
                    Empty("info",Teal,"No seal or plug checks applied","Check the selected parts and visible hardware if you expected a sealing or plugging location.");
                else Empty("ok",Good,section==0?"No circuit issues found":"No sealing or plugging issues found",
                    section==0?"Review the selected parts and the clearance limits in Options." :
                    "The hardware check found no items requiring attention in the selected parts.");
                return;
            }
            int errors=rows.Where(r=>r.Error).Sum(r=>r.Items.Length);
            int reviews=rows.Sum(r=>r.Items.Length)-errors;
            // A zero count is useful context, without a false red warning.
            fixIcon.Image=errors==0?Glyph("ok",Good):Glyph("error",Danger);
            reviewIcon.Image=reviews==0?Glyph("ok",Good):Glyph("review",Amber);
            listTitle.ForeColor=errors==0?Good:Danger;
            reviewTotal.ForeColor=reviews==0?Good:Amber;
            listTitle.Text=errors+" to fix";
            reviewTotal.Text=reviews+" to review";

            // The same issue can be a fresh clearance row at a new target.
            // Recover its exact part occurrence through the original surfaces.
            var chosen=selected[section];
            var group=rows.FirstOrDefault(g=>g.Items.Any(x=>SameFinding(x,chosen)));
            if(group!=null)
            {
                selected[section]=group.Items.First(x=>SameFinding(x,chosen));
            }
            else selected[section]=null;
            DisplayIssues(null);
        }

        // One grid owns both group headings and child rows. Paint just the
        // visible rows instead of creating a WinForms control per hole. This
        // also gives large assemblies one scroll bar and one keyboard focus.
        DataGridView BuildIssueList()
        {
            var grid=new ResultsGrid {
                Name="IssueList",AccessibleName="Issues by category. Enter expands a group or shows a location.",
                Dock=DockStyle.Fill,Margin=Padding.Empty,ReadOnly=true,MultiSelect=false,
                RowHeadersVisible=false,ColumnHeadersVisible=false,BackgroundColor=Color.White,
                BorderStyle=BorderStyle.None,CellBorderStyle=DataGridViewCellBorderStyle.None,
                SelectionMode=DataGridViewSelectionMode.FullRowSelect,AllowUserToAddRows=false,
                AllowUserToDeleteRows=false,AllowUserToResizeRows=false,AllowUserToResizeColumns=false,
                ScrollBars=ScrollBars.Vertical,ClipboardCopyMode=DataGridViewClipboardCopyMode.EnableWithoutHeaderText
            };
            grid.Columns.Add(new DataGridViewTextBoxColumn {Name="Issue",AutoSizeMode=DataGridViewAutoSizeColumnMode.Fill,
                SortMode=DataGridViewColumnSortMode.NotSortable});
            // Rows keep their own type scale when the tab labels grow.
            rowBold=new Font("Segoe UI",Font.SizeInPoints,FontStyle.Bold);
            grid.Disposed+=delegate { rowBold.Dispose(); };
            grid.CellPainting+=PaintIssue;
            grid.CellMouseEnter+=delegate(object s,DataGridViewCellEventArgs e) {
                grid.Cursor=e.RowIndex<0?Cursors.Default:Cursors.Hand;
                if(e.RowIndex>=0) grid.InvalidateRow(e.RowIndex);
            };
            grid.CellMouseLeave+=delegate(object s,DataGridViewCellEventArgs e) {
                if(e.RowIndex>=0 && e.RowIndex<grid.RowCount) grid.InvalidateRow(e.RowIndex);
            };
            grid.CellMouseClick+=delegate(object s,DataGridViewCellMouseEventArgs e) {
                if(e.Button==MouseButtons.Left && e.RowIndex>=0) ActivateIssue(grid.Rows[e.RowIndex]);
            };
            grid.KeyDown+=delegate(object s,KeyEventArgs e) {
                if(grid.CurrentRow==null) return;
                var heading=grid.CurrentRow.Tag as Advice;
                if(e.KeyCode==Keys.Enter || e.KeyCode==Keys.Space ||
                    (heading!=null && e.KeyCode==(expanded[section].Contains(heading.Key)?Keys.Left:Keys.Right)))
                {
                    e.Handled=e.SuppressKeyPress=true;
                    ActivateIssue(grid.CurrentRow);
                }
            };
            grid.KeyUp+=delegate(object s,KeyEventArgs e) {
                if((e.KeyCode==Keys.Up || e.KeyCode==Keys.Down) && grid.CurrentRow!=null && !(grid.CurrentRow.Tag is Advice))
                    ActivateIssue(grid.CurrentRow);
            };
            return grid;
        }

        void ActivateIssue(DataGridViewRow row)
        {
            if(busy || updating || snapshot==null) return;
            var group=row.Tag as Advice;
            if(group!=null)
            {
                if(!expanded[section].Add(group.Key)) expanded[section].Remove(group.Key);
                DisplayIssues(group);
                return;
            }
            selected[section]=row.Tag;
            traceIssue.Enabled=TraceFor(row.Tag)!=null;
            ShowHit(row.Tag);
        }

        // Revealing the distance readout takes a little space from the grid.
        // Keep the chosen row fully visible, scrolling only as far as needed.
        void KeepSelectedRowVisible()
        {
            if(!issueList.Visible || issueList.SelectedRows.Count==0) return;
            var row=issueList.SelectedRows[0];
            int top=issueList.FirstDisplayedScrollingRowIndex;
            if(top<0 || row.Index<top || row.Tag is Advice) return;
            int bottom=0;
            for(int i=top;i<=row.Index;i++) bottom+=issueList.Rows[i].Height;
            int next=top;
            while(bottom>issueList.ClientSize.Height && next<row.Index)
                bottom-=issueList.Rows[next++].Height;
            if(next!=top) issueList.FirstDisplayedScrollingRowIndex=next;
        }

        static string IssueText(object item,bool tooltip=false)
        {
            var pair=item as Finding;
            if(pair!=null) return GapRow.Describe(pair,tooltip);
            var hit=(IntegrityFinding)item;
            return hit.Circuit+"   /   "+(hit.First==null?"":hit.First.Selection+"   /   "+hit.First.Caption+"   /   ")+
                (hit.Against==null?"":hit.Against.Selection+"   /   "+hit.Against.Caption+"   /   ")+hit.Detail;
        }

        void DisplayIssues(object focus)
        {
            var grid=issueList;
            int top=listSection==section && grid.RowCount>0 ? grid.FirstDisplayedScrollingRowIndex : 0;
            listSection=section;
            var rows=new List<DataGridViewRow>();
            var keys=expanded[section];
            int selectedIndex=-1,focusIndex=-1;
            foreach(var group in groups.Where(g=>g.Tab==section))
            {
                bool open=keys.Contains(group.Key);
                var heading=Row(grid,group,(open?"Collapse ":"Expand ")+group.Title+"   /   "+group.Hint);
                heading.Cells[0].ToolTipText=group.Action;
                heading.Height=Math.Max(72,Font.Height*4);
                if(group==focus) focusIndex=rows.Count;
                rows.Add(heading);
                if(!open) continue;
                int ordinal=0;
                foreach(object item in group.Items)
                {
                    var child=Row(grid,item,IssueText(item));
                    child.Height=Font.Height*2+12;
                    child.Cells[0].Tag=++ordinal;
                    child.Cells[0].ToolTipText=IssueText(item,true)+Environment.NewLine+group.Action;
                    if(SameFinding(item,selected[section])) selectedIndex=rows.Count;
                    if(item==focus) focusIndex=rows.Count;
                    rows.Add(child);
                }
            }
            traceIssue.Enabled=selectedIndex>=0 && TraceFor(selected[section])!=null;
            bool allOpen=groups.Where(g=>g.Tab==section).All(g=>keys.Contains(g.Key));
            collapseAll.Text=allOpen?" Collapse all":" Expand all";
            collapseAll.AccessibleName=collapseAll.Text.Trim();
            collapseAll.Image=Glyph(allOpen?"collapse":"expand",Teal);
            tips.SetToolTip(collapseAll,allOpen?"Close the expanded groups on this tab.":"Show every issue location on this tab.");
            collapseAll.Enabled=rows.Count>0;
            grid.SuspendLayout();
            try
            {
                Populate(grid,rows);
                int target=focusIndex>=0 ? focusIndex : selectedIndex;
                if(target>=0)
                {
                    grid.CurrentCell=grid.Rows[target].Cells[0];
                    grid.Rows[target].Selected=true;
                }
                if(rows.Count>0)
                {
                    // A heading should stay under the pointer as it opens,
                    // unless the first child would be below the viewport.
                    top=Math.Max(0,Math.Min(top,rows.Count-1));
                    if(focusIndex>=0)
                    {
                        if(focus is Advice)
                        {
                            int bottom=rows.Take(focusIndex+1).Skip(top).Sum(r=>r.Height);
                            if(bottom+Font.Height*2+12>grid.ClientSize.Height) top=focusIndex;
                        }
                        else top=Math.Max(0,focusIndex-1);
                    }
                    grid.FirstDisplayedScrollingRowIndex=top;
                }
            }
            finally { grid.ResumeLayout(); }
        }

        void PaintIssue(object sender,DataGridViewCellPaintingEventArgs e)
        {
            if(e.RowIndex<0 || e.ColumnIndex<0) return;
            var row=issueList.Rows[e.RowIndex];
            var group=row.Tag as Advice;
            var g=e.Graphics;
            var rect=e.CellBounds;
            bool hover=rect.Contains(issueList.PointToClient(Cursor.Position));
            var state=g.Save();
            try
            {
                g.SetClip(rect,System.Drawing.Drawing2D.CombineMode.Intersect);
                g.TranslateTransform(rect.X,rect.Y);
                int w=rect.Width,h=rect.Height,u=Font.Height;
                bool picked=row.Selected && group==null;
                var gap=row.Tag as Finding;
                bool lit=highlights!=null && gap!=null && gap.Gap.HasValue;
                Color fill=picked?Color.FromArgb(205,235,238):hover?Pale:lit?Color.FromArgb(230,246,245):group!=null?Color.White:
                    (int)row.Cells[0].Tag%2==0 ? Color.FromArgb(244,249,250) : Color.FromArgb(250,252,253);
                using(var brush=new SolidBrush(fill)) g.FillRectangle(brush,0,0,w,h);
                using(var pen=new Pen(Line)) g.DrawLine(pen,0,h-1,w,h-1);
                if(group!=null) PaintHeading(g,w,h,u,group);
                else PaintLocation(g,w,h,u,row.Tag,(int)row.Cells[0].Tag,picked);
                if(row.Selected && issueList.Focused && ShowFocusCues)
                    ControlPaint.DrawFocusRectangle(g,new Rectangle(2,1,w-4,h-3));
                e.Handled=true;
            }
            finally { g.Restore(state); }
        }

        static void LineText(Graphics g,string text,Font font,Color ink,int x,int y,int w,int h)
        {
            if(w<=0 || String.IsNullOrWhiteSpace(text)) return;
            TextRenderer.DrawText(g,text,font,new Rectangle(x,y,w,h),ink,
                TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix|
                TextFormatFlags.EndEllipsis|TextFormatFlags.PreserveGraphicsTranslateTransform|TextFormatFlags.PreserveGraphicsClipping);
        }

        void PaintHeading(Graphics g,int w,int h,int u,Advice group)
        {
            int mid=h/2,x=u*12;
            bool open=expanded[section].Contains(group.Key);
            Color severity=group.Error?Danger:Amber;
            using(var brush=new SolidBrush(severity)) g.FillRectangle(brush,0,6,4,h-12);
            g.DrawImageUnscaled(Glyph(group.Error?"error":"review",severity,20),u,mid-10);
            var bold=rowBold;
            LineText(g,group.Error?"Fix":"Review",bold,severity,u+25,0,5*u,h);
            IssueArt.Draw(g,new Rectangle(u*7,6,u*5,h-12),group.Icon);
            LineText(g,group.Title,listTitle.Font,Ink,x,mid-listTitle.Font.Height-2,w-x-u*8,listTitle.Font.Height);
            LineText(g,open?group.Action:group.Hint,Font,Muted,x,mid+2,w-x-u*8,u);
            LineText(g,open?"Collapse":"Expand",bold,Teal,w-7*u,0,5*u,h);
            g.DrawImageUnscaled(Glyph(open?"collapse":"expand",Teal,20),w-u*2,mid-10);
        }

        void PaintGapSide(Graphics g,string component,string feature,int x,int mid,int width,int u)
        {
            // A long file name can push the occurrence number off a narrow
            // column. Preserve the suffix even when the name needs ellipsis.
            int at=component.LastIndexOf(':'),reserve=0,number;
            // Give the job number and occurrence priority over the extension.
            // The tooltip and copied text always retain the complete file name.
            if(TextRenderer.MeasureText(g,component,rowBold).Width>width)
            {
                int end=at>0?at:component.Length;
                if(end>=4 && String.Equals(component.Substring(end-4,4),".par",StringComparison.OrdinalIgnoreCase))
                {
                    component=component.Remove(end-4,4);
                    at-=4;
                }
            }
            if(at>0 && Int32.TryParse(component.Substring(at+1),out number) &&
               TextRenderer.MeasureText(g,component,rowBold).Width>width)
            {
                string suffix=component.Substring(at);
                reserve=Math.Min(width,TextRenderer.MeasureText(g,suffix,rowBold).Width);
                LineText(g,suffix,rowBold,Ink,x+width-reserve,mid-u,reserve,u);
                component=component.Substring(0,at);
            }
            LineText(g,component,rowBold,Ink,x,mid-u,width-reserve,u);
            LineText(g,feature,Font,Muted,x,mid,width,u);
        }

        void PaintLocation(Graphics g,int w,int h,int u,object item,int ordinal,bool picked)
        {
            var pair=item as Finding;
            var hit=item as IntegrityFinding;
            var first=pair!=null?pair.First:hit.First;
            string color=pair!=null?pair.Circuit:hit.Circuit;
            int mid=h/2,x=u*12,end=w-3*u;
            using(var brush=new SolidBrush(picked?Teal:Line)) g.FillRectangle(brush,u,0,picked?4:2,h);
            LineText(g,ordinal.ToString(),Font,Muted,pair==null?u*2:u+6,0,pair==null?3*u:2*u,h);
            // Similar swatches can identify different circuits. Give both
            // names their own line so the distinguishing finish stays visible.
            // Clearance comparisons already carry both circuit names. Never
            // infer a second passage from the name of an uncolored feature.
            var styles=pair==null ? (color ?? "").Split(new[]{" + "},StringSplitOptions.None) :
                pair.Other!="Other" && !String.IsNullOrEmpty(pair.Other) ? new[]{color,pair.Other} : new[]{color};
            // A narrower number gutter leaves more room for both occurrences.
            int styleX=pair==null?u*5:u*3;
            if(pair!=null) x=u*9+u/2;
            if(styles.Length==2)
            {
                if(pair==null) x=u*14;
                for(int i=0;i<2;i++)
                {
                    int y=mid-u+i*u;
                    Dot(g,styles[i],new Rectangle(styleX,y,22,u));
                    LineText(g,styles[i],Font,Ink,styleX+23,y,x-styleX-26,u);
                }
            }
            else
            {
                if(!String.IsNullOrWhiteSpace(color) && color!="Assembly") Dot(g,color,new Rectangle(styleX,0,22,h));
                LineText(g,color,Font,Ink,styleX+23,0,x-styleX-26,h);
            }
            var bold=rowBold;
            if(pair!=null)
            {
                int gapX=end-u*6-u/2,againstX=x+(gapX-x)/2;
                var labels=new GapRow(pair);
                PaintGapSide(g,labels.FirstComponent,labels.FirstFeature,x,mid,againstX-x-5,u);
                PaintGapSide(g,labels.SecondComponent,labels.SecondFeature,againstX,mid,gapX-againstX-5,u);
                LineText(g,labels.Distance,bold,Teal,gapX,mid-bold.Height,end-gapX,bold.Height);
                LineText(g,labels.Target,Font,Muted,gapX,mid,end-gapX,u);
            }
            else
            {
                string name=first==null?hit.Check:PartPicker.PartFirst(first.Selection,first.Caption);
                if(hit.Against!=null) name+="    /    "+PartPicker.PartFirst(hit.Against.Selection,hit.Against.Caption);
                LineText(g,name,Font,Ink,x,mid-u,end-x,u);
                LineText(g,hit.Detail,Font,Muted,x,mid,end-x,u);
            }
            if(first!=null) g.DrawImageUnscaled(Glyph(hit!=null && hit.Check=="Trace"?"trace":"zoom",Teal,19),w-3*u,mid-10);
        }
    }
}
