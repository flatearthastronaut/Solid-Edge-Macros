using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using System.Windows.Forms.VisualStyles;
using ContentAlignment = System.Drawing.ContentAlignment;

namespace FixtureChecker
{
    // The picker contains detached occurrence names and detection results only.
    // Opening, filtering or cancelling a selection never touches Solid Edge.
    internal sealed class PartPicker : UserControl
    {
        static readonly Color Ink = Color.FromArgb(28,53,66), Teal = Color.FromArgb(0,100,104),
            Muted = Color.FromArgb(75,99,113), Pale = Color.FromArgb(237,244,246),
            Line = Color.FromArgb(207,222,227), Amber = Color.FromArgb(142,82,0);
        static readonly StringComparer Names = StringComparer.OrdinalIgnoreCase;
        readonly Button open = new Button { Name="ChooseParts", Dock=DockStyle.Fill, AutoEllipsis=true,
            TextAlign=ContentAlignment.MiddleLeft, ImageAlign=ContentAlignment.MiddleLeft,
            TextImageRelation=TextImageRelation.ImageBeforeText, FlatStyle=FlatStyle.Flat,
            Cursor=Cursors.Hand, UseMnemonic=false, UseVisualStyleBackColor=false, BackColor=Color.White };
        readonly ToolTip tips = new ToolTip { InitialDelay=350, ReshowDelay=100, AutoPopDelay=15000 };
        readonly Dictionary<string,Bitmap> images = new Dictionary<string,Bitmap>();
        PartChoice[] choices = new PartChoice[0];
        string[] selected = new string[0], dots = new string[0];

        public event EventHandler SelectionChanged;
        public string[] SelectedNames { get { return (string[])selected.Clone(); } }
        // Choosing all visible occurrences is a scan policy, not a comparison
        // of counts. A manual selection can produce the same list today.
        public bool AllVisibleSelected { get; private set; }

        public PartPicker()
        {
            Name="Part";
            AccessibleName="Parts to check";
            Anchor=AnchorStyles.Left|AnchorStyles.Right;
            Margin=new Padding(7,2,12,2);
            Size=new Size(260,36);
            ForeColor=Ink;
            TabStop=false;
            open.FlatAppearance.BorderColor=Line;
            open.FlatAppearance.MouseOverBackColor=Pale;
            open.Click+=delegate { Choose(); };
            open.Paint+=PaintSummary;
            Controls.Add(open);
            SetSelection(new HashSet<string>(Names),false);
        }

        static bool Detected(PartChoice p) { return p.ClampPorts || (p.Colors!=null && p.Colors.Length>0); }

        // Display the actual part and feature before long parent names in
        // narrow controls. Keep the complete assembly path as the occurrence
        // key for search, selection, filtering, copying and CAD previews.
        internal static string PartFirst(string path,string feature=null)
        {
            string suffix=String.IsNullOrEmpty(feature) ? "" : "    /    "+feature;
            string leaf=SolidEdgeSource.LeafName(path);
            if (leaf==path) return path+suffix;
            return leaf+suffix+"   in   "+path.Substring(0,path.Length-leaf.Length-SolidEdgeSource.PathSeparator.Length);
        }

        public void LoadChoices(List<PartChoice> items)
        {
            LoadChoices(items,false);
        }

        public void LoadVisible(List<PartChoice> items)
        {
            // Publish the new occurrence snapshot and visible selection in one
            // step. A temporary default selection would discard scan results.
            LoadChoices(items,true);
        }

        void LoadChoices(List<PartChoice> items,bool allVisible)
        {
            choices=(items ?? new List<PartChoice>()).Where(p => p!=null && !String.IsNullOrWhiteSpace(p.Name))
                .GroupBy(p => p.Name,Names).Select(group => group.First()).ToArray();
            var available=choices.Where(p => p.Available && p.Visible).ToArray();
            var defaults=new HashSet<string>(available.Where(p=>allVisible || Detected(p)).Select(p => p.Name),Names);
            if (defaults.Count==0 && available.Length>0) defaults.Add(available[0].Name);
            SetSelection(defaults,false,allVisible);
        }

        public void SelectNames(params string[] names)
        {
            SetSelection(new HashSet<string>(names ?? new string[0],Names),true);
        }

        void SetSelection(HashSet<string> wanted,bool notify,bool allVisible=false)
        {
            // Keep occurrence order stable across searches and edits. Unavailable
            // components cannot be selected even by a programmatic request.
            var picked=choices.Where(p => p.Available && wanted.Contains(p.Name)).ToArray();
            var next=picked.Select(p => p.Name).ToArray();
            bool changed=AllVisibleSelected!=allVisible || (notify && !next.SequenceEqual(selected,Names));
            AllVisibleSelected=allVisible;
            selected=next;
            dots=picked.Where(Detected).SelectMany(p => p.Colors).Distinct(Names).Take(5).ToArray();
            int activation=picked.Count(p=>p.NeedsActivation);
            int hidden=picked.Count(p=>!p.Visible);
            string summary=choices.Length==0 ? "Load an active file to choose parts" :
                selected.Length==0 ? "No parts selected" : allVisible ? "All Visible Parts   /   "+selected.Length+" selected" :
                selected.Length==1 ? PartFirst(selected[0]) : selected.Length+" parts selected";
            if (hidden>0) summary+="   /   "+hidden+" hidden";
            if (activation>0) summary+="   /   "+activation+" to activate";
            Text=summary;
            open.Text="  "+summary;
            open.AccessibleName="Choose parts. "+summary;
            open.Enabled=choices.Length>0;
            open.Image=Glyph(selected.Length>1 ? "assembly" : "part",Teal);
            open.Padding=new Padding(8,0,34+16*dots.Length,0);
            tips.SetToolTip(open,"Press F4 to choose parts at any assembly level. Run checks activates selected inactive parts as needed."+
                (selected.Length>0 ? Environment.NewLine+String.Join(Environment.NewLine,selected.Take(10)) : "")+
                (selected.Length>10 ? Environment.NewLine+"And "+(selected.Length-10)+" more" : ""));
            open.Invalidate();
            if (changed && SelectionChanged!=null) SelectionChanged(this,EventArgs.Empty);
        }

        Bitmap Glyph(string key,Color color)
        {
            string id=key+color.ToArgb();
            Bitmap bitmap;
            if (!images.TryGetValue(id,out bitmap)) images[id]=bitmap=GraphicsKit.Icon(key,18,color);
            return bitmap;
        }

        static void Dot(Graphics g,string color,int x,int y,int size)
        {
            Color ink=CircuitPalette.Ink(color);
            using (var brush=new SolidBrush(ink)) g.FillEllipse(brush,x,y-size/2,size,size);
            // A very pale custom face style can disappear on a white row.
            if (ink.GetBrightness()>.75f) g.DrawEllipse(Pens.SlateGray,x,y-size/2,size,size);
        }

        void PaintSummary(object sender,PaintEventArgs e)
        {
            var saved=e.Graphics.Save();
            e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            int x=open.Width-18, y=open.Height/2;
            using (var pen=new Pen(open.Enabled?Teal:SystemColors.GrayText,2))
                e.Graphics.DrawLines(pen,new[] {new Point(x-5,y-2),new Point(x,y+3),new Point(x+5,y-2)});
            if (open.Enabled)
                for (int i=0;i<dots.Length;i++) Dot(e.Graphics,dots[i],x-14-16*(dots.Length-i),y,11);
            e.Graphics.Restore(saved);
        }

        protected override bool ProcessCmdKey(ref Message msg,Keys keyData)
        {
            if (keyData!=Keys.F4 && keyData!=(Keys.Alt|Keys.Down)) return base.ProcessCmdKey(ref msg,keyData);
            open.PerformClick();
            return true;
        }

        void Choose()
        {
            using (var dialog=new Checklist(this))
                if (dialog.ShowDialog(FindForm())==DialogResult.OK) SetSelection(dialog.Pending,true,dialog.AllVisible);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !IsDisposed)
            {
                tips.Dispose();
                foreach (var image in images.Values) image.Dispose();
                images.Clear();
            }
            base.Dispose(disposing);
        }

        sealed class Checklist : Form
        {
            readonly PartPicker owner;
            readonly PartChoice[] ordered;
            readonly ToolTip hints=new ToolTip { InitialDelay=300, AutoPopDelay=12000 };
            readonly TextBox search=new TextBox {Name="SearchParts",AccessibleName="Filter by part, subassembly, color or status",
                Anchor=AnchorStyles.Left|AnchorStyles.Right, Margin=new Padding(3,3,12,3)};
            readonly Label count=new Label {Name="SelectionCount",AutoSize=true,Anchor=AnchorStyles.Left,ForeColor=Teal};
            readonly int visible;
            readonly DataGridView grid=new DataGridView {Name="PartChoices",AccessibleName="Part checklist",
                Dock=DockStyle.Fill,BackgroundColor=Color.White,BorderStyle=BorderStyle.None,RowHeadersVisible=false,
                AllowUserToAddRows=false,AllowUserToDeleteRows=false,AllowUserToResizeRows=false,
                MultiSelect=false,SelectionMode=DataGridViewSelectionMode.FullRowSelect,StandardTab=true,
                CellBorderStyle=DataGridViewCellBorderStyle.SingleHorizontal,GridColor=Line,
                ColumnHeadersHeightSizeMode=DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
                EnableHeadersVisualStyles=false,EditMode=DataGridViewEditMode.EditOnEnter};
            readonly Button ok,clear,all;
            readonly Font heading;
            bool refreshing;
            internal readonly HashSet<string> Pending;
            internal bool AllVisible;

            internal Checklist(PartPicker picker)
            {
                owner=picker;
                Pending=new HashSet<string>(picker.selected,Names);
                AllVisible=picker.AllVisibleSelected;
                // Visible candidates first, then hidden parts available for
                // manual selection. Unsupported occurrences stay disabled.
                ordered=picker.choices.OrderBy(p => !p.Available ? 3 : !p.Visible ? 2 : Detected(p) ? 0 : 1).ToArray();
                visible=ordered.Count(p => p.Available && p.Visible);
                Name="PartChecklist";
                Text="Choose parts";
                StartPosition=FormStartPosition.CenterParent;
                AutoScaleMode=AutoScaleMode.Font;
                ShowInTaskbar=false;
                MinimizeBox=false;
                var parent=picker.FindForm();
                if (parent!=null) Icon=parent.Icon;
                Font=picker.Font;
                heading=new Font(Font.FontFamily,14,FontStyle.Bold);
                BackColor=Color.White;
                ForeColor=Ink;
                ClientSize=new Size(935,565);
                MinimumSize=new Size(815,405);
                KeyPreview=true;

                var panel=new TableLayoutPanel {Dock=DockStyle.Fill,Padding=new Padding(15,10,15,10),
                    ColumnCount=1,RowCount=5};
                panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
                for (int i=0;i<5;i++) panel.RowStyles.Add(i==3 ?
                    new RowStyle(SizeType.Percent,100) : new RowStyle(SizeType.AutoSize));
                Controls.Add(panel);
                panel.Controls.Add(new Label {Text="Choose parts to check",Font=heading,ForeColor=Teal,AutoSize=true},0,0);
                panel.Controls.Add(new Label {Text="Search by part or subassembly. Hover over a part name to see its full assembly path."+
                    Environment.NewLine+"Both selection buttons respect Solid Edge visibility and ignore the search filter. Select hidden parts manually."+
                    Environment.NewLine+"Dots show the first detected circuit color. Run checks activates selected inactive parts as needed.",
                    AutoSize=true,ForeColor=Muted,Margin=new Padding(3,4,3,8)},0,1);
                var select=ActionButton("SelectCircuits","Select circuit parts","integrity",
                    "Select visible parts with detected circuit colors and supported clamp ports. Use All Visible Parts to include uncolored candidates and inactive parts with unknown colors.");
                select.Enabled=ordered.Any(p => p.Available && p.Visible && Detected(p));
                all=ActionButton("SelectAllVisibleParts","All Visible Parts","assembly",
                    "Check eligible parts visible in Solid Edge, including uncolored parts and rows outside this search. Only visible connection hardware counts in this mode.");
                all.Text="All Visible Parts";
                all.Enabled=visible>0;
                clear=ActionButton("ClearParts","Clear","reset","Clear every checkmark, including parts hidden by the search.");
                var filter=new Label {Text="     Search",Image=owner.Glyph("filter",Muted),ImageAlign=ContentAlignment.MiddleLeft,
                    Anchor=AnchorStyles.Left,AutoSize=true,Padding=new Padding(4,3,3,3)};
                hints.SetToolTip(search,"Search part names, parent assemblies, colors or availability. Filtering keeps all checkmarks. Press Ctrl+F to search.");
                panel.Controls.Add(Row(filter,search,select,all,clear),0,2);
                BuildGrid();
                panel.Controls.Add(grid,0,3);
                ok=ActionButton("ConfirmParts","OK","ok","Use the checked parts for both checks.",true);
                ok.DialogResult=DialogResult.OK;
                var cancel=ActionButton("CancelParts","Cancel","stop","Keep the previous selection.");
                cancel.DialogResult=DialogResult.Cancel;
                AcceptButton=ok;
                CancelButton=cancel;
                panel.Controls.Add(Row(count,new Label {AutoSize=true},ok,cancel),0,4);
                search.TextChanged+=delegate { Populate(); };
                select.Click+=delegate { SelectAvailable(true); };
                all.Click+=delegate { SelectAvailable(false); };
                clear.Click+=delegate { AllVisible=false; Pending.Clear(); Populate(); };
                KeyDown+=delegate(object s,KeyEventArgs e) {
                    if (e.Control && e.KeyCode==Keys.F) { e.SuppressKeyPress=true; search.Focus(); search.SelectAll(); }
                };
                Shown+=delegate { search.Focus(); };
                Populate();
            }

            void SelectAvailable(bool circuitsOnly)
            {
                // Search only filters the UI. Apply both bulk actions to
                // actual visible occurrences across the entire assembly.
                AllVisible=!circuitsOnly;
                Pending.Clear();
                Pending.UnionWith(ordered.Where(p => p.Available && p.Visible && (!circuitsOnly || Detected(p))).Select(p => p.Name));
                Populate();
            }

            Button ActionButton(string name,string text,string key,string hint,bool primary=false)
            {
                var button=new Button {Name=name,Text=" "+text,AccessibleName=text,AutoSize=true,
                    AutoSizeMode=AutoSizeMode.GrowAndShrink,FlatStyle=FlatStyle.Flat,Cursor=Cursors.Hand,
                    Anchor=AnchorStyles.Left,Padding=new Padding(9,4,9,4),Image=owner.Glyph(key,primary?Color.White:Teal),
                    TextImageRelation=TextImageRelation.ImageBeforeText,UseVisualStyleBackColor=false,
                    BackColor=primary?Teal:Color.White,ForeColor=primary?Color.White:Ink};
                button.FlatAppearance.BorderColor=primary?Teal:Line;
                button.FlatAppearance.MouseOverBackColor=primary?Color.FromArgb(0,123,127):Pale;
                hints.SetToolTip(button,hint);
                return button;
            }

            static Control Row(params Control[] controls)
            {
                var row=new TableLayoutPanel {ColumnCount=controls.Length,RowCount=1,Dock=DockStyle.Top,AutoSize=true,Margin=Padding.Empty};
                for (int i=0;i<controls.Length;i++)
                {
                    row.ColumnStyles.Add(i==1 ? new ColumnStyle(SizeType.Percent,100) : new ColumnStyle(SizeType.AutoSize));
                    row.Controls.Add(controls[i],i,0);
                }
                return row;
            }

            void BuildGrid()
            {
                grid.ColumnHeadersHeight=Font.Height+17;
                grid.RowTemplate.Height=Font.Height+17;
                grid.ColumnHeadersDefaultCellStyle.BackColor=Ink;
                grid.ColumnHeadersDefaultCellStyle.ForeColor=Color.White;
                grid.DefaultCellStyle.SelectionBackColor=Color.FromArgb(211,236,238);
                grid.DefaultCellStyle.SelectionForeColor=Ink;
                grid.AlternatingRowsDefaultCellStyle.BackColor=Color.FromArgb(247,250,251);
                grid.Columns.Add(new DataGridViewCheckBoxColumn {Name="Use",HeaderText="Use",Width=46});
                grid.Columns.Add(new DataGridViewTextBoxColumn {Name="Occurrence",HeaderText="Part occurrence",
                    AutoSizeMode=DataGridViewAutoSizeColumnMode.Fill,MinimumWidth=175,FillWeight=66,ReadOnly=true});
                grid.Columns.Add(new DataGridViewTextBoxColumn {Name="Colors",HeaderText="Detected color",ReadOnly=true,
                    Width=ordered.Any(p=>Detected(p) && p.Colors.Length>1) ?
                        Math.Max(278,Font.Height*15) : Math.Max(164,Font.Height*9)});
                grid.Columns.Add(new DataGridViewTextBoxColumn {Name="Availability",HeaderText="Availability",
                    AutoSizeMode=DataGridViewAutoSizeColumnMode.Fill,MinimumWidth=147,FillWeight=34,ReadOnly=true});
                grid.Columns[3].DefaultCellStyle.Padding=new Padding(24,0,0,0);
                foreach (DataGridViewColumn col in grid.Columns) col.SortMode=DataGridViewColumnSortMode.NotSortable;
                grid.CellPainting+=PaintCell;
                grid.CellFormatting+=delegate(object sender,DataGridViewCellFormattingEventArgs e) {
                    if(e.ColumnIndex==1 && e.Value is string) e.Value=PartFirst((string)e.Value);
                };
                // Commit native checkbox edits immediately. Clicking the rest
                // of the row or pressing Space in a text column toggles it too.
                grid.CurrentCellDirtyStateChanged+=delegate {
                    if (!refreshing && grid.IsCurrentCellDirty) grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
                };
                grid.CellValueChanged+=delegate(object sender,DataGridViewCellEventArgs e) {
                    if (refreshing || e.RowIndex<0 || e.ColumnIndex!=0) return;
                    var row=grid.Rows[e.RowIndex];
                    var part=row.Tag as PartChoice;
                    if (part==null || !part.Available) return;
                    AllVisible=false;
                    if (Convert.ToBoolean(row.Cells[0].Value)) Pending.Add(part.Name); else Pending.Remove(part.Name);
                    UpdateSummary();
                };
                grid.CellMouseClick+=delegate(object s,DataGridViewCellMouseEventArgs e) {
                    if (e.Button==MouseButtons.Left && e.RowIndex>=0 && e.ColumnIndex>0) Toggle(grid.Rows[e.RowIndex]);
                };
                grid.KeyDown+=delegate(object s,KeyEventArgs e) {
                    if (e.KeyCode==Keys.Space && grid.CurrentCell!=null && grid.CurrentCell.ColumnIndex!=0)
                    { e.SuppressKeyPress=true; Toggle(grid.CurrentRow); }
                };
            }

            static void Toggle(DataGridViewRow row)
            {
                if (((PartChoice)row.Tag).Available) row.Cells[0].Value=!Convert.ToBoolean(row.Cells[0].Value);
            }

            void Populate()
            {
                string query=search.Text.Trim();
                refreshing=true;
                grid.SuspendLayout();
                try
                {
                    grid.Rows.Clear();
                    var rows=new List<DataGridViewRow>();
                    foreach (var p in ordered)
                    {
                        string colors=p.ClampPorts ? "Clamp ports only" : Detected(p) ? String.Join(", ",p.Colors) : !p.Available ? "Not checked" :
                            p.NeedsActivation ? "Check on activation" : "No colors detected";
                        string state=!p.Available ? (String.IsNullOrWhiteSpace(p.Reason) ? "Unavailable" : p.Reason) :
                            !p.Visible ? (p.NeedsActivation ? "Hidden, will activate" : "Hidden, manual") :
                            p.NeedsActivation ? "Activate on scan" : "Visible";
                        string hint=!p.Available ? "Unavailable. "+state : (p.Visible ? "Visible in Solid Edge." :
                            "Hidden in Solid Edge. Select this part manually and show it to see highlights.")+
                            (p.NeedsActivation ? " Inactive. Run checks will activate this part if selected." : "");
                        if ((p.Name+" "+colors+" "+state+" "+hint).IndexOf(query,StringComparison.OrdinalIgnoreCase)<0) continue;
                        var row=(DataGridViewRow)grid.RowTemplate.Clone();
                        row.CreateCells(grid,Pending.Contains(p.Name),p.Name,colors,state);
                        row.Tag=p;
                        row.Cells[0].ReadOnly=!p.Available;
                        row.Cells[1].ToolTipText=p.Name+Environment.NewLine+hint;
                        row.Cells[2].ToolTipText=p.ClampPorts ?
                            "Trace to the clamp inlets. Skip the clamp's finishes, mounting holes and internal clearances." : colors;
                        if (p.ClampPorts) row.Cells[2].Style.Padding=new Padding(24,0,0,0);
                        row.Cells[3].ToolTipText=hint;
                        if (!p.Available)
                        {
                            row.DefaultCellStyle.ForeColor=Muted;
                            row.DefaultCellStyle.BackColor=Color.FromArgb(240,243,244);
                            row.Cells[3].Style.ForeColor=Amber;
                        }
                        rows.Add(row);
                    }
                    if (rows.Count>0) grid.Rows.AddRange(rows.ToArray());
                    grid.ClearSelection();
                    UpdateSummary();
                }
                finally { grid.ResumeLayout(); refreshing=false; }
            }

            void UpdateSummary()
            {
                ok.Enabled=clear.Enabled=Pending.Count>0;
                all.BackColor=AllVisible ? Color.FromArgb(212,239,237) : Color.White;
                all.FlatAppearance.BorderColor=AllVisible ? Teal : Line;
                int hidden=ordered.Count(p=>!p.Visible && Pending.Contains(p.Name));
                int activation=ordered.Count(p=>p.NeedsActivation && Pending.Contains(p.Name));
                count.Text=Pending.Count+" selected   /   "+(Pending.Count-hidden)+" of "+visible+" visible"+
                    (hidden>0 ? "   /   "+hidden+" hidden" : "")+
                    (activation>0 ? "   /   "+activation+" to activate" : "")+
                    (grid.RowCount==0 ? "   /   No matches" :
                    grid.RowCount<ordered.Length ? "   /   "+grid.RowCount+" rows shown" : "");
            }

            void PaintCell(object sender,DataGridViewCellPaintingEventArgs e)
            {
                if (e.RowIndex<0 || e.ColumnIndex<0) return;
                var part=grid.Rows[e.RowIndex].Tag as PartChoice;
                if (part==null) return;
                Rectangle box=e.CellBounds;
                Graphics g=e.Graphics;
                int mid=box.Top+box.Height/2;
                if (e.ColumnIndex==0 && !part.Available)
                {
                    e.Paint(e.ClipBounds,e.PaintParts & ~DataGridViewPaintParts.ContentForeground);
                    var size=CheckBoxRenderer.GetGlyphSize(g,CheckBoxState.UncheckedDisabled);
                    CheckBoxRenderer.DrawCheckBox(g,new Point(box.X+(box.Width-size.Width)/2,mid-size.Height/2),CheckBoxState.UncheckedDisabled);
                }
                else if (e.ColumnIndex==2 && part.ClampPorts)
                {
                    e.Paint(e.ClipBounds,e.PaintParts);
                    g.DrawImageUnscaled(owner.Glyph("integrity",Teal),box.X+3,mid-9);
                }
                else if (e.ColumnIndex==2 && Detected(part))
                {
                    e.Paint(e.ClipBounds,e.PaintParts & ~DataGridViewPaintParts.ContentForeground);
                    var state=g.Save();
                    g.SetClip(box,CombineMode.Intersect);
                    g.SmoothingMode=SmoothingMode.AntiAlias;
                    int x=box.X+5;
                    const TextFormatFlags flags=TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine|
                        TextFormatFlags.VerticalCenter|TextFormatFlags.PreserveGraphicsClipping;
                    foreach (string color in part.Colors)
                    {
                        Dot(g,color,x,mid,11);
                        int w=TextRenderer.MeasureText(g,color,Font,Size.Empty,flags).Width;
                        TextRenderer.DrawText(g,color,Font,new Rectangle(x+15,box.Top,w+2,box.Height),Ink,flags);
                        x+=w+25;
                    }
                    g.Restore(state);
                }
                else if (e.ColumnIndex==3)
                {
                    e.Paint(e.ClipBounds,e.PaintParts);
                    string icon=!part.Available ? "review" : part.NeedsActivation ? "scan" : part.Visible ? "ok" : "part";
                    g.DrawImageUnscaled(owner.Glyph(icon,!part.Available ? Amber : part.Visible ? Teal : Muted),box.X+3,mid-9);
                }
                else return;
                e.Handled=true;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing && !IsDisposed) { hints.Dispose(); heading.Dispose(); }
                base.Dispose(disposing);
            }
        }
    }
}
