using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace FixtureChecker
{
    internal sealed partial class CheckerWindow
    {
        bool detailed,standalone,hardwareInAllChecks;
        int section, scanNumber;
        readonly CheckBox viewToggle=new CheckBox { Name="ViewToggle", AccessibleName="Detailed View",
            AccessibleDescription="Turn on for detailed tables. Turn off for Basic View.",
            Appearance=Appearance.Button, FlatStyle=FlatStyle.Flat, UseVisualStyleBackColor=false,
            BackColor=Color.White, Cursor=Cursors.Hand, Anchor=AnchorStyles.Left,
            Margin=Padding.Empty, Size=new Size(56,36) };
        Label basicLabel,detailLabel;
        readonly Button[] sectionButtons=new Button[2];
        readonly CheckBox includeExternal=new CheckBox {Name="IncludeExternal",Text="Include external lines",
            AccessibleName="Include external lines", AutoSize=true,Anchor=AnchorStyles.Left,Margin=new Padding(0,3,12,3)};
        readonly CheckBox includeHardware=new CheckBox {Name="IncludeHardware",Text="Include seals and plugs",
            AutoSize=true,Anchor=AnchorStyles.Left,Margin=new Padding(0,3,12,3)};
        readonly Label scanLabel=new Label {Name="ScanLabel",AutoSize=true,Anchor=AnchorStyles.Right,ForeColor=Teal};
        Control detailBar,basicPage;
        bool PendingHardware { get { return section==1 && (snapshot==null || !snapshot.HardwareChecked); } }
        bool Filtered { get { return Filter!=null || PartFilter!=null; } }

        // Each section remembers its own inspection position. The checkboxes
        // describe only the next scan. Only the snapshot can mark work done.
        readonly object[] selected=new object[2];
        readonly bool[] inspecting=new bool[2];
        List<Advice> groups=new List<Advice>();

        // Preserve the original All checks list after a full scan. Elsewhere
        // only offer categories evaluated for this section and design stage.
        static readonly string[] checkTypes={ "All checks", "Plugs", "O-rings", "Trace", "Transfers", "Inlets",
            "Errors", "For review", "Matched plugs", "Connections", "Color conflicts", "Fittings",
            "Dead ends", "Missing mates", "Circuit checks", "External lines" };
        int optionScope=-1;
        int CheckFilter { get { return Array.IndexOf(checkTypes,type.SelectedItem as string); } }
        bool CanFilterIssues { get { int f=CheckFilter; return f!=6 && f!=7 && f!=8 && f!=10 && f!=12 && f!=13; } }

        void SetCheckOptions()
        {
            int scope=section==1 ? 1 : snapshot!=null && snapshot.HardwareChecked ? 2 : 0;
            bool lines=snapshot!=null && snapshot.ExternalChecked;
            int key=scope+(lines?3:0);
            if(key==optionScope) return;
            optionScope=key;
            type.Items.Clear();
            if(scope==2) type.Items.AddRange(checkTypes.Take(15).ToArray());
            else
            {
                type.Items.Add(scope==0?"All circuit checks":"All hardware");
                int[] options=scope==0 ? new[]{3,6,7,9,10,12} : new[]{1,2,4,6,7,8,9,13};
                foreach(int i in options) type.Items.Add(checkTypes[i]);
                if(scope==1 && lines) type.Items.Add(checkTypes[11]);
            }
            if(lines && scope!=1) type.Items.Add(checkTypes[15]);
            type.SelectedIndex=0;
        }

        void ResetSelection()
        {
            Array.Clear(selected,0,2);
            Array.Clear(inspecting,0,2);
            hardwareInAllChecks=false;
            foreach(var keys in expanded) keys.Clear();
            revealBasic=false;
            listSection=-1;
            issueList.Rows.Clear();
            groups.Clear();
            foreach(var grid in new[]{gaps,checks,routes}) grid.Rows.Clear();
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
                        "Choose the parts and click Run checks. The clearance limits are in Detailed View.");
                return;
            }
            Notice("info","Next run   /   "+ScanScope(includeExternal.Checked,includeHardware.Checked),
                "Click Run checks to start a new scan. The results shown are from the last completed run.");
        }

        void Mark(Button button,string icon,bool active)
        {
            button.Enabled=!busy;
            button.BackColor=active?Teal:Pale;
            button.ForeColor=active?Color.White:Ink;
            button.FlatAppearance.BorderColor=active?Teal:Line;
            button.FlatAppearance.MouseOverBackColor=active?Color.FromArgb(0,123,127):Line;
            button.Image=Glyph(icon,button.ForeColor);
        }

        // One native two-state control provides keyboard focus, Space and
        // the accessible checked state. The labels are larger mouse targets.
        Control BuildViewToggle()
        {
            images["basicSwitch"]=GraphicsKit.ViewSwitch(false);
            images["detailSwitch"]=GraphicsKit.ViewSwitch(true);
            basicLabel=ViewLabel(false,"Basic View","overview","Group the issues that need attention.");
            detailLabel=ViewLabel(true,"Detailed View","table","See tables, face IDs, measured gaps and paths from this scan.");
            viewToggle.FlatAppearance.BorderSize=0;
            viewToggle.FlatAppearance.CheckedBackColor=Color.White;
            viewToggle.FlatAppearance.MouseOverBackColor=Pale;
            viewToggle.FlatAppearance.MouseDownBackColor=Line;
            tips.SetToolTip(viewToggle,"Click or press Space to switch views without rerunning checks.");
            viewToggle.CheckedChanged+=delegate {
                // Clearance settings and validation can also open Detailed
                // View. Synchronizing the switch must not reenter navigation.
                if(viewToggle.Checked!=detailed) ChangeView(viewToggle.Checked);
            };
            var strip=Strip(-1,basicLabel,viewToggle,detailLabel);
            strip.Dock=DockStyle.None;
            strip.Anchor=AnchorStyles.Left;
            strip.AutoSizeMode=AutoSizeMode.GrowAndShrink;
            strip.Margin=new Padding(0,0,12,0);
            return strip;
        }

        Label ViewLabel(bool full,string text,string icon,string hint)
        {
            var label=Caption(text,true);
            label.Name=full?"DetailedLabel":"BasicLabel";
            label.Padding=new Padding(24,7,0,7);
            label.Cursor=Cursors.Hand;
            label.Paint+=delegate(object sender,PaintEventArgs e) {
                e.Graphics.DrawImageUnscaled(Glyph(icon,label.Enabled?label.ForeColor:Muted,18),2,(label.Height-18)/2);
            };
            label.Click+=delegate { ChangeView(full); };
            tips.SetToolTip(label,hint);
            return label;
        }

        void UpdateNavigation(bool showDetails)
        {
            includeExternal.Enabled=includeHardware.Enabled=!busy && !standalone;
            basicLabel.Enabled=detailLabel.Enabled=viewToggle.Enabled=!busy;
            viewToggle.Checked=detailed;
            viewToggle.Image=images[detailed?"detailSwitch":"basicSwitch"];
            basicLabel.ForeColor=detailed?Muted:Teal;
            detailLabel.ForeColor=detailed?Teal:Muted;
            for(int i=0;i<2;i++)
            {
                var button=sectionButtons[i];
                string title=i==0?"Circuit Clearance && Connections":"Sealing && Plugging";
                int count=groups.Where(g=>g.Tab==i).Sum(g=>g.Items.Length);
                string suffix=i==1 && (snapshot==null || !snapshot.HardwareChecked) ? "Not checked" :
                    snapshot==null ? "" : (i==0 && cache==null) || snapshot.Circuits.Count==0 ? "Incomplete" :
                    count+" "+(count==1?"finding":"findings");
                button.Text=" "+title+(suffix==""?"":"     /     "+suffix);
                button.AccessibleName=button.Text.Replace("&&","&").Trim();
                Mark(button,i==0?"trace":"seal",section==i);
            }
            scanLabel.Text=snapshot==null?"":"Run "+scanNumber+"   /   "+
                (snapshot.ExternalChecked ? snapshot.TubeCount+(snapshot.TubeCount==1?" external line":" external lines")+
                    (snapshot.HardwareChecked?" + hardware":"") : ScanScope(false,snapshot.HardwareChecked));
            // Never conceal a scope filter when returning to the short list.
            detailBar.Visible=showDetails || (!busy && !guideOpen && !PendingHardware && Filtered);
            foreach(var tab in tabs) tab.Visible=showDetails && section==0;
        }

        void ChangeSection(int target)
        {
            if (busy) return;
            guideOpen=false;
            if(section!=target)
            {
                ClearPreview(false);
                hardwareInAllChecks=false;
                section=target;
                current=target==1?Page.Integrity:Page.Overview;
                RevealSelection();
            }
            RefreshResults();
        }

        void ChangeView(bool full)
        {
            if(busy) return;
            guideOpen=false;
            if(detailed!=full)
            {
                // Slider values are previews, not new clearance limits.
                if(temporary) ClearPreview(false);
                else debounce.Stop();
                detailed=full;
                revealBasic=!full;
                if(!full && hardwareInAllChecks)
                {
                    section=1;
                    hardwareInAllChecks=false;
                }
                if(full && inspecting[section]) RevealSelection();
            }
            RefreshResults();
        }

        void RevealSelection()
        {
            updating=true;
            try
            {
                type.SelectedIndex=0;
                issues.Checked=false;
                if(inspecting[section])
                    current=selected[section] is Finding ? Page.Clearances : Page.Integrity;
            }
            finally { updating=false; }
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

        void SelectDetailed(object row)
        {
            var hit=row as IntegrityFinding;
            int owner=hit==null?0:Advice.TabFor(hit);
            selected[owner]=row;
            inspecting[owner]=groups.Any(g=>g.Tab==owner && g.Items.Any(x=>SameFinding(x,row)));
            // The complete table can also expose a hardware issue. On return
            // to Basic, take the user directly to its own guided inspection.
            hardwareInAllChecks=owner!=section && inspecting[owner];
            ShowHit(row);
        }

        void RestoreGridSelection()
        {
            var grid=current==Page.Overview?routes:current==Page.Clearances?gaps:checks;
            object item=selected[hardwareInAllChecks?1:section];
            if(item==null || !grid.Visible) return;
            foreach(DataGridViewRow row in grid.Rows)
            {
                if(!SameFinding(row.Tag,item)) continue;
                grid.CurrentCell=row.Cells[0];
                row.Selected=true;
                if(grid==checks) trace.Enabled=SelectedRoute()!=null;
                break;
            }
        }
    }
}
