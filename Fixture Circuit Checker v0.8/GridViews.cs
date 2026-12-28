using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace FixtureChecker
{
    internal sealed partial class CheckerWindow
    {
        // Owner drawing keeps SelectedItem and FindStringExact bound to the
        // full path, even when the closed control can show only the leaf.
        void DrawPartFilter(object sender,DrawItemEventArgs e)
        {
            e.DrawBackground();
            if(e.Index<0 || e.Index>=partFilter.Items.Count) return;
            var name=(string)partFilter.Items[e.Index];
            TextRenderer.DrawText(e.Graphics,PartPicker.PartFirst(name),partFilter.Font,e.Bounds,e.ForeColor,
                TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|
                TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis);
            e.DrawFocusRectangle();
        }

        void DrawFilter(object sender,DrawItemEventArgs e)
        {
            e.DrawBackground();
            if (e.Index<0) return;
            var bounds=e.Bounds;
            string name=circuits.Items[e.Index].ToString();
            Dot(e.Graphics,name,bounds,e.Index==0 ? circuits.Items.Cast<string>().Skip(1).ToArray() : null);
            bounds.X+=24;
            bounds.Width-=24;
            TextRenderer.DrawText(e.Graphics,name,Font,bounds,e.ForeColor,TextFormatFlags.Left|TextFormatFlags.VerticalCenter);
            e.DrawFocusRectangle();
        }

        static void Dot(Graphics g,string name,Rectangle bounds,string[] palette=null)
        {
            var saved=g.Save();
            g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            int x=bounds.Left+6, y=bounds.Top+(bounds.Height-12)/2;
            if((palette!=null && palette.Length>0) || name.Contains(" + "))
            {
                string[] colors=palette ?? name.Split(new[]{" + "},StringSplitOptions.None);
                float arc=360f/colors.Length;
                for(int i=0;i<colors.Length;i++)
                    using(var brush=new SolidBrush(CircuitPalette.Ink(colors[i].Trim()))) g.FillPie(brush,x,y,13,13,arc*i,arc);
            }
            else using(var brush=new SolidBrush(CircuitPalette.Ink(name))) g.FillEllipse(brush,x,y,12,12);
            g.DrawEllipse(Pens.SlateGray,x,y,12,12);
            g.Restore(saved);
        }

        sealed class ResultsGrid : DataGridView
        {
            public ResultsGrid() { DoubleBuffered=true; }
        }

        DataGridView MakeGrid(string name,params string[] headers)
        {
            var grid=new ResultsGrid {
                Name=name, Dock=DockStyle.Fill, ReadOnly=true, MultiSelect=name=="ClearancesGrid",
                AllowUserToAddRows=false, AllowUserToDeleteRows=false, AllowUserToResizeRows=false,
                RowHeadersVisible=false, BackgroundColor=Color.White, BorderStyle=BorderStyle.None,
                CellBorderStyle=DataGridViewCellBorderStyle.SingleHorizontal, GridColor=Line,
                SelectionMode=DataGridViewSelectionMode.FullRowSelect, EnableHeadersVisualStyles=false,
                ColumnHeadersHeightSizeMode=DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
                ColumnHeadersHeight=36, ClipboardCopyMode=DataGridViewClipboardCopyMode.EnableAlwaysIncludeHeaderText
            };
            grid.RowTemplate.MinimumHeight=33;
            grid.ColumnHeadersDefaultCellStyle.BackColor=Ink;
            grid.ColumnHeadersDefaultCellStyle.ForeColor=Color.White;
            grid.ColumnHeadersDefaultCellStyle.Padding=new Padding(4,0,0,0);
            grid.DefaultCellStyle.SelectionBackColor=Color.FromArgb(205,235,238);
            grid.DefaultCellStyle.SelectionForeColor=Ink;
            grid.AlternatingRowsDefaultCellStyle.BackColor=Color.FromArgb(246,250,251);
            foreach (string key in headers)
            {
                bool flexible=key=="Detail" || key=="Component" || key=="Faces" || key.EndsWith(" face") || name=="OverviewGrid";
                bool symbol=key=="Status" || key=="Circuit" || key=="Against" || key=="Path" || key=="Check" || key=="Action";
                var column=new DataGridViewTextBoxColumn {
                    Name=key, HeaderText=key, SortMode=DataGridViewColumnSortMode.Automatic,
                    MinimumWidth=key=="Detail" ? 224 : key=="Component" ? 166 : (key=="Action"||key=="Path"?112:76),
                    AutoSizeMode=flexible?DataGridViewAutoSizeColumnMode.Fill:DataGridViewAutoSizeColumnMode.AllCells };
                column.DefaultCellStyle.Padding=new Padding(symbol?26:5,2,4,2);
                if (key.EndsWith("(in)"))
                {
                    column.ValueType=typeof(double);
                    column.DefaultCellStyle.Format=key=="Gap (in)"?Advice.GapFormat:"0.000#####";
                    column.DefaultCellStyle.Alignment=DataGridViewContentAlignment.MiddleRight;
                }
                if (flexible && name!="OverviewGrid") column.DefaultCellStyle.WrapMode=DataGridViewTriState.True;
                if (key=="Component") column.FillWeight=165;
                if (key=="Detail") column.FillWeight=262;
                if (key=="Faces" && name=="IntegrityGrid") column.FillWeight=108;
                if (name=="OverviewGrid" && (key=="Parts" || key=="Faces")) column.FillWeight=69;
                if (name=="OverviewGrid" && key=="Circuit") column.FillWeight=125;
                if (key=="Action") column.DefaultCellStyle.ForeColor=Teal;
                if (key=="Plugs matched") column.FillWeight=123;
                grid.Columns.Add(column);
            }
            grid.AutoSizeRowsMode=DataGridViewAutoSizeRowsMode.AllCellsExceptHeaders;
            grid.CellPainting+=PaintResult;
            grid.CellMouseClick+=delegate(object sender,DataGridViewCellMouseEventArgs e) {
                if (e.Button==MouseButtons.Left && e.RowIndex>=0) SelectDetailed(grid.Rows[e.RowIndex].Tag);
            };
            grid.KeyUp+=delegate(object sender,KeyEventArgs e) {
                if ((e.KeyCode==Keys.Up || e.KeyCode==Keys.Down || e.KeyCode==Keys.Space) && grid.CurrentRow!=null)
                    SelectDetailed(grid.CurrentRow.Tag);
            };
            grid.CellMouseEnter+=delegate(object sender,DataGridViewCellEventArgs e) {
                grid.Cursor=e.RowIndex>=0 ? Cursors.Hand : Cursors.Default;
            };
            return grid;
        }

        // Keep the original text and numeric values for sorting, accessibility
        // and Ctrl+C. The pictogram uses reserved padding, never a cell value.
        void PaintResult(object sender, DataGridViewCellPaintingEventArgs e)
        {
            if(e.RowIndex<0 || e.ColumnIndex<0) return;
            var grid=(DataGridView)sender;
            string key=grid.Columns[e.ColumnIndex].Name;
            string text=Convert.ToString(e.Value);
            string icon=null;
            Color color=Teal;
            bool dot=key=="Circuit" || key=="Against";
            if (key=="Status" || key=="Path")
            {
                switch(text)
                {
                    case "Error": icon="error"; color=Danger; break;
                    case "Contact": icon="contact"; color=Danger; break;
                    case "Review": case "Unmeasured": icon="review"; color=Amber; break;
                    case "Traced": icon="trace"; break;
                    default: icon="ok"; color=Good; break;
                }
            }
            if(key=="Check") icon=text.Contains("plug")?"plug":text=="O-ring" || text=="Piston O-ring"?"seal":text=="Trace"?"trace":
                text=="Color"?"review":text.Contains("inlet") || text=="Fitting" || text==TraceEngine.SensingCheck?"inlet":
                text=="Transfer" || text=="Connection" || text=="Piston chamber"?"integrity":text=="Block-off"?"plug":"part";
            if(key=="Action") icon="trace";
            if(icon==null && !dot) return;
            e.Paint(e.ClipBounds,DataGridViewPaintParts.All);
            var saved=e.Graphics.Save();
            e.Graphics.SetClip(Rectangle.Intersect(e.CellBounds,e.ClipBounds),System.Drawing.Drawing2D.CombineMode.Intersect);
            if(dot) Dot(e.Graphics,text,e.CellBounds);
            else e.Graphics.DrawImageUnscaled(Glyph(icon,color,17),e.CellBounds.Left+5,e.CellBounds.Top+(e.CellBounds.Height-17)/2);
            e.Graphics.Restore(saved);
            e.Handled=true;
        }

        static DataGridViewRow Row(DataGridView grid,object hit,params object[] cells)
        {
            var row=(DataGridViewRow)grid.RowTemplate.Clone();
            row.CreateCells(grid,cells);
            row.Tag=hit;
            if(grid.Columns[0].Name=="Status")
            {
                string status=(string)cells[0];
                Color ink=status=="Error" || status=="Contact"?Danger:
                    status=="Review" || status=="Unmeasured"?Amber:Good;
                row.Cells[0].Style.ForeColor=row.Cells[0].Style.SelectionForeColor=ink;
                if(status=="Error" || status=="Contact") row.DefaultCellStyle.BackColor=Color.FromArgb(255,243,240);
            }
            return row;
        }

        static void Populate(DataGridView grid, IEnumerable<DataGridViewRow> rows)
        {
            // Preserve the sort during slider and filter changes and avoid a
            // complete layout for every appended result.
            var column=grid.SortedColumn;
            var direction=grid.SortOrder==SortOrder.Descending?System.ComponentModel.ListSortDirection.Descending:
                System.ComponentModel.ListSortDirection.Ascending;
            grid.SuspendLayout();
            try
            {
                grid.Rows.Clear();
                var data=rows.ToArray();
                if (data.Length>0) grid.Rows.AddRange(data);
                if (column!=null) grid.Sort(column,direction);
                grid.ClearSelection();
            }
            finally { grid.ResumeLayout(); }
        }

        void ShowGaps(List<Finding> hits)
        {
            Populate(gaps,hits.Select(f=>{
                string component=String.Join(Environment.NewLine,Components(Referenced(f)));
                var row=Row(gaps,f,f.Status,f.Gap,f.Target,component,f.Circuit,f.First.Caption,f.Other,f.Second.Caption);
                row.Cells[3].ToolTipText=component;
                row.Cells[5].ToolTipText=f.First.Selection+"   /   "+f.First.Caption;
                row.Cells[7].ToolTipText=f.Second.Selection+"   /   "+f.Second.Caption;
                row.Cells[0].ToolTipText=f.Reason??(f.Status=="Contact"?"Check whether this intersection is intentional.":
                    "Below the selected clearance. Review the exception.");
                return row;
            }));
            gapTitle.Text=cache==null?"Enter both minimums and run checks.":
                String.Format("{0}    /    {1} contacts     {2} below target     {3} unmeasured",
                    temporary?"Slider preview":"Configured limits",hits.Count(x=>x.Status=="Contact"),
                    hits.Count(x=>x.Status=="Review"),hits.Count(x=>!x.Gap.HasValue));
        }

        void ShowChecks(List<IntegrityFinding> all)
        {
            var rows=all.Where(x=>!issues.Checked || CombinedScan.Issue(x));
            switch(CheckFilter)
            {
                case 1: rows=rows.Where(CombinedScan.IsPlug); break;
                case 2: rows=rows.Where(x=>x.Check=="O-ring" || x.Check=="Piston O-ring"); break;
                case 3: rows=rows.Where(x=>x.Check=="Trace"); break;
                case 4: rows=rows.Where(x=>x.Check=="Transfer"); break;
                case 5: rows=rows.Where(x=>x.Check.Contains("inlet")); break;
                case 6: rows=rows.Where(x=>x.Status=="Error"); break;
                case 7: rows=rows.Where(x=>x.Status=="Review"); break;
                case 8: rows=rows.Where(x=>CombinedScan.IsPlug(x) && x.Status=="Matched"); break;
                case 9: rows=rows.Where(x=>x.Check=="Connection" || x.Check==TraceEngine.SensingCheck || x.Check=="Piston chamber" || x.Check=="Block-off" || x.MissingMate ||
                    (x.Check=="O-ring" && x.Against!=null)); break;
                case 10: rows=rows.Where(x=>x.Check=="Color" ||
                    (x.Check=="Trace" && x.Circuit.Contains(" + "))); break;
                case 11: rows=rows.Where(x=>x.Check=="Fitting"); break;
                case 12: rows=rows.Where(x=>x.DeadEnd); break;
                case 13: rows=rows.Where(x=>x.MissingMate); break;
                case 14: rows=rows.Where(x=>Advice.TabFor(x)==0); break;
                case 15: rows=rows.Where(x=>x.External); break;
            }
            Populate(checks,rows.Select(x=>{
                var names=Components(Referenced(x));
                string component=String.Join(Environment.NewLine,names);
                string faces=x.First==null?"":x.First.Caption;
                if(x.Against!=null) faces+=Environment.NewLine+x.Against.Caption;
                if(x.Check=="Trace")
                {
                    if(names.Length>1) component=names[0]+"  + "+(names.Length-1)+" more";
                    // Equal-color blind drills can share the same face count.
                    // Keep the starting feature visible to distinguish them.
                    faces=(x.DeadEnd && x.First!=null ? x.First.Caption+Environment.NewLine : "")+
                        x.Members.Length+(x.Members.Length==1 ? " face" : " faces");
                }
                var row=Row(checks,x,x.Status,x.Circuit,x.Check,component,faces,x.Detail);
                row.Cells[3].ToolTipText=String.Join(Environment.NewLine,names);
                row.Cells[4].ToolTipText=x.Check=="Trace" ? "Click to trace the connected path." :
                    (x.First==null ? "" : x.First.Selection+"   /   "+x.First.Caption)+
                    (x.Against==null ? "" : Environment.NewLine+x.Against.Selection+"   /   "+x.Against.Caption);
                row.Cells[5].ToolTipText=x.Detail;
                return row;
            }));
            checkTitle.Text=String.Format("{0} of {1} results    /    {2} errors     {3} review",checks.RowCount,
                all.Count,all.Count(x=>x.Status=="Error"),all.Count(x=>x.Status=="Review"));
        }
    }
}
