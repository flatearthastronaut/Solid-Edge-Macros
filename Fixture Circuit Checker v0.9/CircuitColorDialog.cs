using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using Hammill.Automation;

namespace FixtureChecker
{
    // This dialog is owned by the checker. Its rows contain only values from
    // the paused check. A row acquires fresh, verified CAD references on the
    // UI thread and releases them before another row uses the same occurrence.
    internal sealed class CircuitColorDialog : Form
    {
        static readonly Color Ink=Color.FromArgb(28,53,66), Teal=Color.FromArgb(0,100,104),
            Danger=Color.FromArgb(174,43,44), Line=Color.FromArgb(207,222,227),
            Pale=Color.FromArgb(237,244,246);
        internal readonly CircuitColorException Error;
        readonly DataGridView grid=new DataGridView();
        readonly Label status=new Label {Name="ColorStatus", AutoSize=true, ForeColor=Teal, UseMnemonic=false,
            Anchor=AnchorStyles.Left|AnchorStyles.Right, Margin=new Padding(3,5,8,5)};
        readonly Button restore,close,allow;
        readonly Font titleFont,bodyFont;
        readonly List<Bitmap> icons=new List<Bitmap>();
        SolidEdgeSource.Preview preview;
        bool showing;

        public CircuitColorDialog(CircuitColorException error)
        {
            if (error==null) throw new ArgumentNullException("error");
            Error=error;
            var missing=error.Missing ?? new Surface[0];
            bool list=missing.Length>0;
            Name="CircuitColorDialog";
            Text="Circuit colors";
            ShowInTaskbar=false;
            StartPosition=FormStartPosition.CenterParent;
            MinimizeBox=false;
            MaximizeBox=list;
            AutoScaleMode=AutoScaleMode.Font;
            Font=bodyFont=new Font("Segoe UI Semibold",10.5f);
            titleFont=new Font("Segoe UI",13,FontStyle.Bold);
            ForeColor=Ink;
            BackColor=Color.White;
            ClientSize=new Size(list?870:800,list?350+Math.Min(missing.Length,8)*34:274);
            MinimumSize=new Size(735,list?400:290);

            var layout=new TableLayoutPanel {Dock=DockStyle.Fill,ColumnCount=1,RowCount=5,Padding=new Padding(15,12,15,10)};
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            for(int i=0;i<5;i++) layout.RowStyles.Add(i==3 ? new RowStyle(SizeType.Percent,100) : new RowStyle(SizeType.AutoSize));
            Controls.Add(layout);
            var title=new Label {Name="Required",Text=CircuitColorException.Required,AutoSize=true,UseMnemonic=false,
                Font=titleFont,ForeColor=Danger,Anchor=AnchorStyles.Left|AnchorStyles.Right};
            var icon=new PictureBox {Image=Glyph("error",Danger,30),SizeMode=PictureBoxSizeMode.AutoSize,Anchor=AnchorStyles.Left};
            layout.Controls.Add(Strip(1,icon,title),0,0);
            layout.Controls.Add(new Label {Name="ColorDetail",Text=error.Message,UseMnemonic=false,
                AutoSize=true,Anchor=AnchorStyles.Left|AnchorStyles.Right,Margin=new Padding(4,4,4,9)},0,1);

            var sketch=new Panel {Size=new Size(178,76),Anchor=AnchorStyles.Left,AccessibleName="Color the drilled wall below the plain recess"};
            sketch.Paint+=DrawSection;
            var instruction=new Label {AutoSize=true,Anchor=AnchorStyles.Left|AnchorStyles.Right,Margin=new Padding(12,5,8,5),
                Text="Apply the matching circuit color to each drilled passage in Solid Edge. Counterbores, countersinks and spotfaces can stay uncolored."+
                    Environment.NewLine+"If you continue, checks start from colored passages only. Reload after edits."};
            var guide=Strip(1,sketch,instruction);
            guide.BackColor=Pale;
            guide.Margin=new Padding(3,0,3,8);
            layout.Controls.Add(guide,0,2);
            BuildGrid(missing);
            grid.Visible=list;
            layout.Controls.Add(grid,0,3);

            restore=ButtonFor("RestoreColors","Reset view","restore",false);
            restore.Enabled=false;
            restore.Visible=list;
            restore.Click+=delegate { Restore(); };
            allow=ButtonFor("AllowUncolored","Allow Un-colored Holes","review",false);
            allow.Text=allow.AccessibleName;
            allow.BackColor=Color.FromArgb(255,247,226);
            allow.ForeColor=Color.FromArgb(124,74,0);
            allow.FlatAppearance.BorderColor=Color.FromArgb(219,174,88);
            allow.Click+=delegate {
                if (!showing && ConfirmOverride()) DialogResult=DialogResult.Yes;
            };
            close=ButtonFor("CloseColors","Close","ok",true);
            close.DialogResult=DialogResult.Cancel;
            CancelButton=AcceptButton=close;
            status.Text=list ? "Click a row to zoom to the drill in yellow." :
                "No colored passages means no traces or passage clearances.";
            layout.Controls.Add(Strip(0,status,restore,allow,close),0,4);
        }

        // Keep the underlying drill selection and preview intact on No, Esc
        // or window close. Only an explicit Yes resumes this one scan.
        bool ConfirmOverride()
        {
            using (var prompt=new Form {
                Name="ConfirmUncolored", Text="Allow Un-colored Holes", Icon=Icon,
                FormBorderStyle=FormBorderStyle.FixedDialog, StartPosition=FormStartPosition.CenterParent,
                ShowInTaskbar=false, MinimizeBox=false, MaximizeBox=false,
                AutoScaleMode=AutoScaleMode.Font, Font=bodyFont, BackColor=Color.White, ForeColor=Ink,
                AutoSize=true, AutoSizeMode=AutoSizeMode.GrowAndShrink, Padding=new Padding(15,14,15,12)
            })
            using (var triangle=GraphicsKit.Icon("review",34,Color.FromArgb(152,91,0)))
            {
                var message=new Label {Name="WarningText",Text="Are you sure?  You really should color code all of your circuits.",
                    AutoSize=true,MaximumSize=new Size(13*bodyFont.Height,0),Anchor=AnchorStyles.Left,UseMnemonic=false,
                    Margin=new Padding(10,4,5,4)};
                var icon=new PictureBox {Image=triangle,SizeMode=PictureBoxSizeMode.AutoSize,Anchor=AnchorStyles.Left};
                var yes=Choice("Yes",DialogResult.Yes,false);
                var no=Choice("No",DialogResult.No,true);
                var content=new TableLayoutPanel { AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,
                    ColumnCount=2,RowCount=2,Margin=Padding.Empty,Dock=DockStyle.Fill };
                content.Controls.Add(icon,0,0);
                content.Controls.Add(message,1,0);
                var actions=Strip(0,new Label {AutoSize=true},yes,no);
                actions.Margin=new Padding(0,12,0,0);
                content.Controls.Add(actions,0,1);
                content.SetColumnSpan(actions,2);
                prompt.Controls.Add(content);
                prompt.AcceptButton=prompt.CancelButton=no;
                prompt.ActiveControl=no;
                return prompt.ShowDialog(this)==DialogResult.Yes;
            }
        }

        static Button Choice(string text,DialogResult result,bool primary)
        {
            var button=new Button { Name=text,Text=text,DialogResult=result,AutoSize=true,
                MinimumSize=new Size(86,34),FlatStyle=FlatStyle.Flat,Cursor=Cursors.Hand,
                BackColor=primary?Teal:Color.White,ForeColor=primary?Color.White:Ink };
            button.FlatAppearance.BorderColor=primary?Teal:Line;
            return button;
        }

        Bitmap Glyph(string key,Color color,int size)
        {
            var image=GraphicsKit.Icon(key,size,color);
            icons.Add(image);
            return image;
        }

        Button ButtonFor(string name,string text,string key,bool primary)
        {
            var button=new Button {Name=name,Text=" "+text,AccessibleName=text,AutoSize=true,Anchor=AnchorStyles.Right,
                BackColor=primary?Teal:Color.White,ForeColor=primary?Color.White:Ink,FlatStyle=FlatStyle.Flat,
                UseVisualStyleBackColor=false,Cursor=Cursors.Hand,Padding=new Padding(9,4,9,4),
                Image=Glyph(key,primary?Color.White:key=="review"?Color.FromArgb(152,91,0):Teal,18),
                TextImageRelation=TextImageRelation.ImageBeforeText};
            button.FlatAppearance.BorderColor=primary?Teal:Line;
            return button;
        }

        static TableLayoutPanel Strip(int stretch,params Control[] items)
        {
            var row=new TableLayoutPanel {ColumnCount=items.Length,RowCount=1,AutoSize=true,Dock=DockStyle.Top,Margin=Padding.Empty};
            for(int i=0;i<items.Length;i++)
            {
                row.ColumnStyles.Add(i==stretch?new ColumnStyle(SizeType.Percent,100):new ColumnStyle(SizeType.AutoSize));
                row.Controls.Add(items[i],i,0);
            }
            return row;
        }

        static void DrawSection(object sender,PaintEventArgs e)
        {
            var panel=(Control)sender;
            var g=e.Graphics;
            var saved=g.Save();
            g.ScaleTransform(panel.Width/178f,panel.Height/76f);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            using(var steel=new SolidBrush(Color.FromArgb(198,218,228)))
            using(var accent=new SolidBrush(Teal))
            using(var ink=new SolidBrush(Ink))
            using(var label=new Font("Segoe UI",12,FontStyle.Bold,GraphicsUnit.Pixel))
            {
                g.FillRectangle(steel,7,8,76,60);
                g.DrawRectangle(Pens.SlateGray,7,8,76,60);
                g.FillRectangle(Brushes.White,23,7,44,23);
                g.DrawLines(Pens.SlateGray,new[]{new Point(23,8),new Point(23,30),new Point(67,30),new Point(67,8)});
                g.FillRectangle(accent,35,30,20,38);
                g.FillRectangle(Brushes.White,40,30,10,39);
                g.DrawLine(Pens.SlateGray,67,19,94,19);
                g.DrawLine(Pens.SlateGray,55,50,94,50);
                g.DrawString("Plain recess",label,ink,96,10);
                g.DrawString("Color drill",label,accent,96,41);
            }
            g.Restore(saved);
        }

        void BuildGrid(Surface[] faces)
        {
            grid.Name="MissingDrills";
            grid.AccessibleName="Drills missing a circuit color";
            grid.Dock=DockStyle.Fill;
            grid.ReadOnly=true;
            grid.MultiSelect=false;
            grid.AllowUserToAddRows=grid.AllowUserToDeleteRows=grid.AllowUserToResizeRows=false;
            grid.RowHeadersVisible=false;
            grid.StandardTab=true;
            grid.BackgroundColor=Color.White;
            grid.BorderStyle=BorderStyle.None;
            grid.CellBorderStyle=DataGridViewCellBorderStyle.SingleHorizontal;
            grid.GridColor=Line;
            grid.SelectionMode=DataGridViewSelectionMode.FullRowSelect;
            grid.ColumnHeadersHeightSizeMode=DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            grid.ColumnHeadersHeight=Font.Height+16;
            grid.RowTemplate.MinimumHeight=Font.Height+14;
            grid.EnableHeadersVisualStyles=false;
            grid.ColumnHeadersDefaultCellStyle.BackColor=Ink;
            grid.ColumnHeadersDefaultCellStyle.ForeColor=Color.White;
            grid.DefaultCellStyle.SelectionBackColor=Color.FromArgb(255,243,178);
            grid.DefaultCellStyle.SelectionForeColor=Ink;
            grid.AlternatingRowsDefaultCellStyle.BackColor=Color.FromArgb(245,249,250);
            grid.ClipboardCopyMode=DataGridViewClipboardCopyMode.EnableAlwaysIncludeHeaderText;
            foreach(string key in new[]{"Part","Feature","Face ID","Diameter (in)"})
            {
                bool number=key=="Face ID" || key=="Diameter (in)";
                var column=new DataGridViewTextBoxColumn {Name=key,HeaderText=key,FillWeight=key=="Part"?64:36,
                    AutoSizeMode=number?DataGridViewAutoSizeColumnMode.AllCells:DataGridViewAutoSizeColumnMode.Fill,
                    SortMode=DataGridViewColumnSortMode.Automatic,MinimumWidth=80};
                column.DefaultCellStyle.Padding=new Padding(5,2,5,2);
                if(number)
                {
                    column.ValueType=key=="Face ID"?typeof(int):typeof(double);
                    column.DefaultCellStyle.Alignment=DataGridViewContentAlignment.MiddleRight;
                    if(key=="Diameter (in)") column.DefaultCellStyle.Format="0.000#####";
                }
                else column.DefaultCellStyle.WrapMode=DataGridViewTriState.True;
                grid.Columns.Add(column);
            }
            var rows=new List<DataGridViewRow>();
            foreach(var face in faces)
            {
                var row=(DataGridViewRow)grid.RowTemplate.Clone();
                row.CreateCells(grid,face.Selection,face.Feature,face.Id,2*face.Radius);
                row.Cells[0].ToolTipText=face.Selection;
                row.Tag=face;
                rows.Add(row);
            }
            if(rows.Count>0) grid.Rows.AddRange(rows.ToArray());
            grid.AutoSizeRowsMode=DataGridViewAutoSizeRowsMode.AllCellsExceptHeaders;
            Shown+=delegate { grid.ClearSelection(); };
            grid.CellMouseEnter+=delegate(object s,DataGridViewCellEventArgs a) { grid.Cursor=a.RowIndex<0?Cursors.Default:Cursors.Hand; };
            grid.CellMouseClick+=delegate(object s,DataGridViewCellMouseEventArgs a) {
                if(a.Button==MouseButtons.Left && a.RowIndex>=0) ShowDrill((Surface)grid.Rows[a.RowIndex].Tag);
            };
            grid.KeyUp+=delegate(object s,KeyEventArgs a) {
                if(grid.CurrentRow!=null && (a.KeyCode==Keys.Up || a.KeyCode==Keys.Down || a.KeyCode==Keys.Space))
                    ShowDrill((Surface)grid.CurrentRow.Tag);
            };
        }

        protected override bool ProcessCmdKey(ref Message msg,Keys keyData)
        {
            if (keyData==Keys.Enter && allow.Focused) { allow.PerformClick(); return true; }
            if(keyData!=Keys.Enter && keyData!=Keys.Escape) return base.ProcessCmdKey(ref msg,keyData);
            close.PerformClick();
            return true;
        }

        void ShowDrill(Surface face)
        {
            if(showing || IsDisposed) return;
            showing=true;
            try
            {
                // Release the old activation lease before reopening this bore.
                // Passing the first camera forward keeps Reset view independent of
                // how many rows the operator has inspected or how they sorted.
                var original=preview==null?null:preview.StartingView;
                ReleasePreview();
                if(Error.Locations==null || Error.Locations.Count==0)
                    throw new InvalidOperationException("Reload the active file to locate this drill.");
                var target=new IntegrityFinding {Check="Trace",First=face,Members=new[] {face}};
                using(new OleMessageFilter()) preview=new SolidEdgeSource.Preview(Error.Locations,target,original);
                restore.Enabled=true;
                status.ForeColor=Teal;
                status.Text="Yellow    /    "+face.Selection+"    /    "+face.Caption;
            }
            catch(Exception ex)
            {
                try { ReleasePreview(); }
                catch(Exception cleanup) { status.ForeColor=Danger; status.Text=cleanup.Message; return; }
                status.ForeColor=Danger;
                status.Text=ex.Message;
            }
            finally { showing=false; }
        }

        void ReleasePreview()
        {
            var old=preview;
            if(old==null) return;
            preview=null;
            restore.Enabled=false;
            // Close(true) also disposes the preview's COM references. Dispose
            // is idempotent and provides a fallback if filter setup fails.
            try { using(new OleMessageFilter()) old.Close(true); }
            finally { old.Dispose(); }
        }

        void Restore()
        {
            try
            {
                ReleasePreview();
                status.ForeColor=Teal;
                status.Text="View reset. Click a row to inspect another drill.";
            }
            catch(Exception ex) { status.ForeColor=Danger; status.Text=ex.Message; }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if(showing) e.Cancel=true;
            else if(preview!=null) Restore();
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing)
        {
            if(disposing && !IsDisposed)
            {
                if(preview!=null) Restore();
                foreach(var image in icons) image.Dispose();
                icons.Clear();
                titleFont.Dispose();
                bodyFont.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
