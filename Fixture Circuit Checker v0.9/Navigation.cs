using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace FixtureChecker
{
    internal sealed partial class CheckerWindow
    {
        bool standalone;
        int section, scanNumber;
        readonly ResultTab[] sectionButtons=new ResultTab[2];
        readonly CheckBox includeExternal=new CheckBox {Name="IncludeExternal",Text="Include external lines",
            AccessibleName="Include external lines", AutoSize=true,Anchor=AnchorStyles.Left,Margin=new Padding(0,3,12,3)};
        readonly CheckBox includeHardware=new CheckBox {Name="IncludeHardware",Text="Include seals and plugs",
            AutoSize=true,Anchor=AnchorStyles.Left,Margin=new Padding(0,3,12,3)};
        readonly Label scanLabel=new Label {Name="ScanLabel",AutoSize=true,Anchor=AnchorStyles.Right,ForeColor=Teal};
        Control basicPage;
        bool PendingHardware { get { return section==1 && (snapshot==null || !snapshot.HardwareChecked); } }

        // Each section remembers its own inspection position. The checkboxes
        // describe only the next scan. Only the snapshot can mark work done.
        readonly object[] selected=new object[2];
        List<Advice> groups=new List<Advice>();

        void ResetSelection()
        {
            Array.Clear(selected,0,2);
            foreach(var keys in expanded) keys.Clear();
            listSection=-1;
            issueList.Rows.Clear();
            groups.Clear();
        }

        static string ScanScope(bool external,bool hardware)
        {
            if(external) return hardware ? "Circuits, lines, seals and plugs" : "Circuits and external lines";
            return hardware ? "Circuits, seals and plugs" : "Circuits only";
        }

        string ReadyTitle()
        {
            if(includeExternal.Checked) return "Ready to check "+ScanScope(true,includeHardware.Checked).ToLowerInvariant();
            return includeHardware.Checked ? "Ready for a full check" : "Ready to check circuits";
        }

        void StageChanged(object sender,EventArgs e)
        {
            if(busy || updating) return;
            if(snapshot==null)
            {
                if(status!=null && !standalone && parts.SelectedNames.Length>0)
                    Notice("info",ReadyTitle(),
                        "Choose parts, set the options above the tabs and click Run checks.");
                return;
            }
            if(snapshot.HardwareChecked==includeHardware.Checked && snapshot.ExternalChecked==includeExternal.Checked)
            {
                RefreshResults();
                return;
            }
            Notice("info","Next run   /   "+ScanScope(includeExternal.Checked,includeHardware.Checked),
                "Click Run checks to start a new scan. The results shown are from the last completed run.");
        }

        // Keep native button keyboard/accessibility handling while giving each
        // tab a separate count badge and a pointer under the current section.
        sealed class ResultTab : Button
        {
            public string Heading, Badge;
            public bool Active;
            public int PointerHeight { get { return Math.Max(6,Font.Height/3); } }
            bool hover;

            public ResultTab(string name,string heading,Font font)
            {
                Name=name;
                Font=font;
                Heading=heading;
                AccessibleRole=AccessibleRole.PageTab;
                Dock=DockStyle.Fill;
                Cursor=Cursors.Hand;
                FlatStyle=FlatStyle.Flat;
                FlatAppearance.BorderSize=0;
                UseVisualStyleBackColor=false;
                SetStyle(ControlStyles.OptimizedDoubleBuffer|ControlStyles.UserPaint,true);
            }

            protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover=true; Invalidate(); }
            protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover=false; Invalidate(); }
            protected override void OnPaint(PaintEventArgs e)
            {
                var g=e.Graphics;
                g.Clear(Color.White);
                int point=PointerHeight, h=Height-point, mid=h/2;
                Color fill=Active?Teal:Color.FromArgb(230,245,245);
                if(hover && Enabled) fill=Active?Color.FromArgb(0,120,123):Color.FromArgb(208,236,236);
                using(var b=new SolidBrush(fill))
                {
                    g.FillRectangle(b,0,0,Width,h);
                    if(Active)
                        g.FillPolygon(b,new[]{new Point(Width/2-point,h),new Point(Width/2+point,h),new Point(Width/2,h+point)});
                    else using(var p=new Pen(Color.FromArgb(131,185,187))) g.DrawRectangle(p,0,0,Width-1,h-1);
                }
                var flags=TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix|
                    TextFormatFlags.NoPadding|TextFormatFlags.EndEllipsis;
                int pad=Font.Height/2, icon=Font.Height+2;
                var small=Parent.Font;
                int badge=String.IsNullOrEmpty(Badge)?0:TextRenderer.MeasureText(g,Badge,small).Width+pad;
                int room=Width-4*pad-icon-badge;
                // Measure the literal ampersand using the same flags as the paint call.
                int measured=TextRenderer.MeasureText(g,Heading,Font,new Size(Int32.MaxValue,h),
                    TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding).Width;
                int caption=Math.Min(Math.Max(1,room),measured+pad);
                int x=(Width-caption-icon-pad-(badge>0?badge+pad:0))/2;
                if(Image!=null) g.DrawImage(Image,x,mid-icon/2,icon,icon);
                x+=icon+pad;
                TextRenderer.DrawText(g,Heading,Font,new Rectangle(x,0,caption,h),ForeColor,flags);
                if(badge>0)
                {
                    x+=caption+pad;
                    int d=Math.Min(badge,small.Height+5);
                    g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    g.FillEllipse(Brushes.White,x,mid-d/2,d,d);
                    g.FillEllipse(Brushes.White,x+badge-d,mid-d/2,d,d);
                    g.FillRectangle(Brushes.White,x+d/2,mid-d/2,badge-d+1,d);
                    TextRenderer.DrawText(g,Badge,small,new Rectangle(x,0,badge,h),Teal,flags|TextFormatFlags.HorizontalCenter);
                }
                if(Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g,new Rectangle(4,4,Width-8,h-8),ForeColor,fill);
            }
        }

        void UpdateNavigation()
        {
            includeExternal.Enabled=includeHardware.Enabled=!busy && !standalone;
            // A fresh file or circuits-only run can also reset the selected tab.
            bool moved=!sectionButtons[section].Active;
            for(int i=0;i<2;i++)
            {
                var button=sectionButtons[i];
                int count=groups.Where(g=>g.Tab==i).Sum(g=>g.Items.Length);
                string suffix=i==1 && (snapshot==null || !snapshot.HardwareChecked) ? "Not checked" :
                    snapshot==null ? "" : (i==0 && cache==null) || snapshot.Circuits.Count==0 ? "Incomplete" :
                    count+" "+(count==1?"finding":"findings");
                // Leave space under the inactive button for the frame line.
                // Only the active tab extends into the page with its pointer.
                button.Active=section==i;
                button.Margin=new Padding(i==0?2:5,2,i==0?5:2,button.Active?0:button.PointerHeight+1);
                button.Enabled=!busy;
                button.Badge=suffix.EndsWith("finding") || suffix.EndsWith("findings")?count.ToString():suffix;
                button.Text=button.Heading+(suffix==""?"":"   /   "+suffix);
                button.AccessibleName=button.Text+(button.Active?" (selected)":"");
                button.ForeColor=button.Active?Color.White:Teal;
                button.Image=Glyph(i==0?"integrity":"seal",button.ForeColor,26);
                button.Invalidate();
            }
            if(moved) sectionButtons[section].Parent.Invalidate();
            scanLabel.Text=snapshot==null?"":"Run "+scanNumber+"   /   "+
                (snapshot.ExternalChecked ? snapshot.TubeCount+(snapshot.TubeCount==1?" external line":" external lines")+
                    (snapshot.HardwareChecked?" + hardware":"") : ScanScope(false,snapshot.HardwareChecked));
        }

        void ChangeSection(int target)
        {
            if(busy) return;
            guideOpen=false;
            if(section!=target)
            {
                ClearPreview(false);
                section=target;
            }
            RefreshResults();
        }

        // ClearanceResults sets a fresh target on a shallow copy. Face
        // references still identify one exact pair, even on repeated parts.
        internal static bool SameFinding(object a,object b)
        {
            if(Object.ReferenceEquals(a,b)) return true;
            var first=a as Finding;
            var second=b as Finding;
            return first!=null && second!=null && first.First==second.First && first.Second==second.Second;
        }

    }
}
