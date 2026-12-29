using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace FixtureChecker
{
    internal sealed partial class CheckerWindow
    {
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

        static DataGridViewRow Row(DataGridView grid,object hit,params object[] cells)
        {
            var row=(DataGridViewRow)grid.RowTemplate.Clone();
            row.CreateCells(grid,cells);
            row.Tag=hit;
            return row;
        }

        static void Populate(DataGridView grid, IEnumerable<DataGridViewRow> rows)
        {
            // Batch the groups and their children. The order is set by Advice
            // so a sort must never move an item away from its group heading.
            grid.Rows.Clear();
            var data=rows.ToArray();
            if (data.Length>0) grid.Rows.AddRange(data);
            grid.ClearSelection();
        }
    }
}
