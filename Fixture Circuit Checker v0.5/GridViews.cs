using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace FixtureChecker
{
    internal sealed partial class CheckerWindow
    {
        static Color CircuitColor(string text)
        {
            switch (text)
            {
                case "Green": return Color.FromArgb(22,148,88);
                case "Red": return Color.FromArgb(216,60,57);
                case "Blue": return Color.FromArgb(47,102,210);
                case "Violet": return Color.FromArgb(145,70,191);
                default: return Color.FromArgb(126,143,151);
            }
        }

        void DrawFilter(object sender,DrawItemEventArgs e)
        {
            e.DrawBackground();
            if (e.Index<0) return;
            var bounds=e.Bounds;
            string name=circuits.Items[e.Index].ToString();
            Dot(e.Graphics,name,bounds);
            bounds.X+=24;
            bounds.Width-=24;
            TextRenderer.DrawText(e.Graphics,name,Font,bounds,e.ForeColor,TextFormatFlags.Left|TextFormatFlags.VerticalCenter);
            e.DrawFocusRectangle();
        }

        static void Dot(Graphics g,string name,Rectangle bounds)
        {
            var saved=g.Save();
            g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            int x=bounds.Left+6, y=bounds.Top+(bounds.Height-12)/2;
            if(name=="All circuits")
            {
                int i=0;
                foreach(var key in new[] {"Green","Red","Blue","Violet"})
                    using(var brush=new SolidBrush(CircuitColor(key))) g.FillPie(brush,x,y,13,13,90*i++,90);
            }
            else using(var brush=new SolidBrush(CircuitColor(name))) g.FillEllipse(brush,x,y,12,12);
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
                bool flexible=key=="Detail" || key.EndsWith(" face") && key!="Plate face" || name=="OverviewGrid";
                bool symbol=key=="Status" || key=="Circuit" || key=="Against" || key=="Path" || key=="Check" || key=="Action";
                var column=new DataGridViewTextBoxColumn {
                    Name=key, HeaderText=key, SortMode=DataGridViewColumnSortMode.Automatic,
                    MinimumWidth=key=="Detail" ? 224 : (key=="Action"||key=="Path"?112:82),
                    AutoSizeMode=flexible?DataGridViewAutoSizeColumnMode.Fill:DataGridViewAutoSizeColumnMode.AllCells };
                column.DefaultCellStyle.Padding=new Padding(symbol?26:5,2,4,2);
                if (key.EndsWith("(in)"))
                {
                    column.ValueType=typeof(double);
                    column.DefaultCellStyle.Format=key=="Gap (in)"?"0.0000####":"0.000#####";
                    column.DefaultCellStyle.Alignment=DataGridViewContentAlignment.MiddleRight;
                }
                if (key=="Detail") column.DefaultCellStyle.WrapMode=DataGridViewTriState.True;
                if (key=="Action") column.DefaultCellStyle.ForeColor=Teal;
                if (key=="Plugs matched") column.FillWeight=123;
                grid.Columns.Add(column);
            }
            grid.AutoSizeRowsMode=DataGridViewAutoSizeRowsMode.AllCellsExceptHeaders;
            grid.CellPainting+=PaintResult;
            grid.CellMouseClick+=delegate(object sender,DataGridViewCellMouseEventArgs e) {
                if (e.Button==MouseButtons.Left && e.RowIndex>=0) ShowHit(grid.Rows[e.RowIndex].Tag);
            };
            grid.KeyUp+=delegate(object sender,KeyEventArgs e) {
                if ((e.KeyCode==Keys.Up || e.KeyCode==Keys.Down || e.KeyCode==Keys.Space) && grid.CurrentRow!=null)
                    ShowHit(grid.CurrentRow.Tag);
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
            if(key=="Check") icon=text.Contains("plug")?"plug":text=="O-ring"?"seal":text=="Trace"?"trace":
                text.Contains("inlet")?"inlet":text=="Transfer"?"integrity":"part";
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
                var row=Row(gaps,f,f.Status,f.Gap,f.Target,f.Circuit,f.First.Caption,f.Other,f.Second.Caption);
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
            switch(type.SelectedIndex)
            {
                case 1: rows=rows.Where(CombinedScan.IsPlug); break;
                case 2: rows=rows.Where(x=>x.Check=="O-ring"); break;
                case 3: rows=rows.Where(x=>x.Check=="Trace"); break;
                case 4: rows=rows.Where(x=>x.Check=="Transfer"); break;
                case 5: rows=rows.Where(x=>x.Check.Contains("inlet")); break;
                case 6: rows=rows.Where(x=>x.Status=="Error"); break;
                case 7: rows=rows.Where(x=>x.Status=="Review"); break;
                case 8: rows=rows.Where(x=>CombinedScan.IsPlug(x) && x.Status=="Matched"); break;
            }
            Populate(checks,rows.Select(x=>{
                var row=Row(checks,x,x.Status,x.Circuit,x.Check,x.First==null?"":x.First.Caption,x.Detail);
                row.Cells[4].ToolTipText=x.Detail;
                return row;
            }));
            checkTitle.Text=String.Format("{0} of {1} results    /    {2} errors     {3} review",checks.RowCount,
                all.Count,all.Count(x=>x.Status=="Error"),all.Count(x=>x.Status=="Review"));
        }
    }
}
