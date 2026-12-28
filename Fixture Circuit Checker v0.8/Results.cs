using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Hammill.Automation;

namespace FixtureChecker
{
    internal sealed partial class CheckerWindow
    {
        string Filter { get { return circuits.SelectedIndex>0 ? circuits.SelectedItem as string : null; } }
        string PartFilter { get { return partFilter.SelectedIndex>0 ? partFilter.SelectedItem as string : null; } }

        // Each occurrence owns its own face IDs. Compare the shared Surface
        // objects from this scan, including the opposite side of a connection
        // and each fragment of a stepped bore, never bare IDs or paint alone.
        static IEnumerable<Surface> Referenced(IntegrityFinding hit)
        {
            if (hit.First!=null) yield return hit.First;
            if (hit.Against!=null) yield return hit.Against;
            if (hit.Members!=null)
                foreach (var face in hit.Members) if (face!=null) yield return face;
        }

        static IEnumerable<Surface> Referenced(Finding hit)
        {
            if (hit.First!=null) yield return hit.First;
            if (hit.Second!=null) yield return hit.Second;
            if (hit.FirstFaces!=null) foreach (var f in hit.FirstFaces) if (f!=null) yield return f;
            if (hit.SecondFaces!=null) foreach (var f in hit.SecondFaces) if (f!=null) yield return f;
        }

        static string[] Components(IEnumerable<Surface> faces)
        {
            return faces.Select(x=>x.Selection).Where(x=>!String.IsNullOrWhiteSpace(x))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        }

        bool IncludeGap(Finding pair)
        {
            return CombinedScan.Includes(pair,Filter) &&
                (PartFilter==null || Referenced(pair).Any(x=>x.Selection==PartFilter));
        }

        // The feature name can stay the same after excluding a recess.
        // Describe the two faces used for the minimum distance, independently
        // of the other faces highlighted with them on the same drill.
        internal static string GapSurface(Surface face)
        {
            if (face.Kind==Surface.Cylinder) return "\u00d8"+(2*face.Radius).ToString("0.000##")+" in";
            if (face.Kind==Surface.Plane) return "flat face";
            if (face.Kind==Surface.Cone) return "conical face";
            return "curved face";
        }

        void Notice(string icon,string heading,string text)
        {
            var ink=icon=="error"?Danger:icon=="review"?Amber:Teal;
            status.Text=heading;
            status.ForeColor=ink;
            detail.Text=text;
            tips.SetToolTip(detail,text);
            signal.Image=Glyph(icon,ink,26);
        }

        void SetCutoffLabel()
        {
            cutoff.Text="Below "+(slider.Value/1000.0).ToString("0.000")+" in";
        }

        void SetDefaults()
        {
            updating=true;
            passages.Text=holes.Text=Targets.DefaultInches.ToString("0.000");
            sensing.Text=TraceEngine.DefaultSensingDiameter.ToString("0.0000");
            basicExclusion.Checked=excludeCounterbores.Checked=true;
            slider.Value=ClearanceResults.Initial;
            SetCutoffLabel();
            updating=false;
        }

        double ReadSensingDiameter()
        {
            return Targets.Inches(sensing.Text,"the maximum air sensing diameter",".0625");
        }

        // Unlike the live gap filters, sensing changes which ends the trace
        // counts as deliveries. Keep the previous results until the next run.
        void UpdateSensingHint(bool edited)
        {
            try
            {
                double diameter=ReadSensingDiameter();
                bool pending=snapshot!=null && snapshot.MaxSensingDiameter!=diameter;
                sensing.BackColor=pending ? Color.FromArgb(255,247,226) : Color.White;
                sensingHint.Text=pending ? "Run again" : "Next run";
                sensingHint.ForeColor=pending ? Amber : Muted;
                if (edited) Notice("info","Air sensing diameter",
                    pending ? "Click Run checks to apply this limit. The current results use "+snapshot.MaxSensingDiameter+" in." :
                    "The maximum applies to the open end of a straight or stepped sensing passage.");
            }
            catch (ArgumentException ex)
            {
                sensing.BackColor=Color.MistyRose;
                sensingHint.Text="Check size";
                sensingHint.ForeColor=Danger;
                if (edited) Notice("review","Check the air sensing diameter",ex.Message);
            }
        }

        void ApplyLimits()
        {
            ClearPreview(false);
            cache=null;
            string message=null;
            passages.BackColor=holes.BackColor=Color.White;
            try
            {
                var limits=Targets.Parse(passages.Text,holes.Text);
                if(snapshot!=null)
                {
                    cache=snapshot.At(limits,excludeCounterbores.Checked);
                    if(cache==null) message="The new limit exceeds the measured range. Run checks again to measure farther.";
                }
            }
            catch(ArgumentException ex)
            {
                message=ex.Message;
                try { Targets.Parse(passages.Text,".25"); }
                catch(ArgumentException) { passages.BackColor=Color.MistyRose; }
                try { Targets.Parse(".25",holes.Text); }
                catch(ArgumentException) { holes.BackColor=Color.MistyRose; }
            }
            RefreshResults();
            if(message!=null) Notice("review","Clearance limits need attention",message);
        }

        List<IntegrityFinding> FilteredChecks()
        {
            return snapshot==null ? new List<IntegrityFinding>() :
                snapshot.Integrity.Where(x=>CombinedScan.Includes(x,Filter) &&
                    (PartFilter==null || Referenced(x).Any(f=>f.Selection==PartFilter))).ToList();
        }

        IntegrityFinding SelectedRoute()
        {
            if (busy || snapshot==null || checks==null) return null;
            return TraceFor(checks.SelectedRows.Count==0 ? null : checks.SelectedRows[0].Tag);
        }

        IntegrityFinding TraceFor(object item)
        {
            var selected=item as IntegrityFinding;
            if (selected!=null && selected.Check=="Trace") return selected;
            var matches=FilteredChecks().Where(x=>x.Check=="Trace");
            if (item!=null)
            {
                var selectedFaces=new HashSet<Surface>(selected!=null?Referenced(selected):Referenced((Finding)item));
                matches=matches.Where(t=>t.Members.Any(selectedFaces.Contains));
            }
            // A disconnected same-color path or an ambiguous join needs an
            // explicit trace selection. Do not jump to the first color match.
            var choices=matches.Take(2).ToArray();
            return choices.Length==1 ? choices[0] : null;
        }

        void Metric(int index,string value,string label,string key,Color ink,Color paper)
        {
            var b=(MetricButton)tiles[index];
            b.Count=value;
            b.Description=label;
            b.ForeColor=ink;
            b.Image=Glyph(key,ink,30);
            b.BackColor=paper;
            b.FlatAppearance.BorderColor=paper;
            b.AccessibleName=label+" "+value;
            b.Invalidate();
        }

        void OpenMetric(int index)
        {
            updating=true;
            issues.Checked=false;
            type.SelectedIndex=new[] {6,7,0,8}[index];
            updating=false;
            ShowPage(index==2?Page.Clearances:Page.Integrity);
        }

        void ShowSummary(List<IntegrityFinding> all,List<Finding> hits)
        {
            int errors=all.Count(x=>x.Status=="Error"), reviews=all.Count(x=>x.Status=="Review");
            int plugs=all.Count(x=>CombinedScan.IsPlug(x) && x.Status=="Matched");
            var traces=all.Where(x=>x.Check=="Trace").ToList();
            Metric(0,errors.ToString(),"Integrity errors",errors==0?"ok":"error",errors==0?Good:Danger,
                errors==0?Color.Honeydew:Color.FromArgb(255,239,237));
            Metric(1,reviews.ToString(),"Integrity reviews","review",Amber,Color.FromArgb(255,247,226));
            Metric(2,cache==null?"Run checks":hits.Count.ToString(),"Clearance pairs","clearance",
                Color.FromArgb(31,90,144),Color.FromArgb(234,244,254));
            bool checkedPlugs=snapshot!=null && snapshot.HardwareChecked;
            Metric(3,checkedPlugs?plugs.ToString():"Not checked",
                "Plugs matched","plug",Teal,Color.FromArgb(225,246,242));
            tiles[3].Enabled=checkedPlugs;
            routeTitle.Text=String.Format("Connected paths   {0}     /     Click a row to trace all participating parts",traces.Count);
            Populate(routes,traces.Select(t=>{
                var members=new HashSet<Surface>(t.Members);
                var names=Components(t.Members);
                var branch=all.Where(r=>Referenced(r).Any(members.Contains)).ToList();
                int total=hits.Count(r=>Referenced(r).Any(members.Contains));
                int n=branch.Count(r=>r.Status=="Error"), m=branch.Count(r=>r.Status=="Review");
                var row=Row(routes,t,t.Circuit,t.Status,names.Length,t.Members.Length,
                    checkedPlugs?(object)branch.Count(r=>CombinedScan.IsPlug(r) && r.Status=="Matched"):"—",n,m,
                    cache==null?(object)"—":total,"Trace");
                if(n>0) row.Cells[5].Style.ForeColor=Danger;
                if(m>0) row.Cells[6].Style.ForeColor=Amber;
                row.Cells[1].ToolTipText=t.Detail;
                row.Cells[2].ToolTipText=String.Join(Environment.NewLine,names);
                row.Cells[8].ToolTipText="Trace through "+String.Join(", ",names);
                return row;
            }));
        }

        void RefreshResults()
        {
            if(busy || updating) return;
            var all=FilteredChecks();
            var hits=cache==null?new List<Finding>():cache.Configured().Where(IncludeGap).ToList();
            int errors=all.Count(x=>x.Status=="Error"), reviews=all.Count(x=>x.Status=="Review");
            int contacts=hits.Count(x=>x.Status=="Contact"), plugs=all.Count(x=>CombinedScan.IsPlug(x)&&x.Status=="Matched");
            updating=true;
            try
            {
                SetCheckOptions();
                tabs[0].Text=" Overview";
                tabs[1].Text=" Clearances"+(snapshot==null?"":cache==null?"  !":"  ("+hits.Count+")");
                tabs[2].Text=" All checks"+(snapshot==null?"":"  ("+(errors+reviews)+")");
                groups=Advice.Groups(all,hits);
                if(!detailed || PendingHardware) ShowBasic();
                else if(current==Page.Overview) ShowSummary(all,hits);
                else if(current==Page.Clearances) ShowGaps(hits);
                else ShowChecks(section==0 ? all : all.Where(x=>Advice.TabFor(x)==1).ToList());
                Display();
                if(detailed && !guideOpen && !PendingHardware) RestoreGridSelection();
            }
            finally { updating=false; }
            if (snapshot==null) Notice("info",parts.SelectedNames.Length==0?"Load an active part or assembly":ReadyTitle(),
                standalone ? "Open an assembly to check external lines, seals and plugs. Use Detailed View for clearance settings." :
                "Leave Include seals and plugs clear until the hardware is installed. Adjust the .250 in defaults in Detailed View.");
            else if(guideOpen) Notice("info","Quick guide","Click Back to return to your results. Filter by part or circuit to narrow both checks.");
            else if (snapshot.AllowedUncoloredDrills.HasValue && snapshot.Circuits.Count==0)
                Notice("review","No colored passages to check","No circuit traces or passage clearances were calculated. Color the passage walls and run again.");
            else if (PartFilter!=null && snapshot.ClampPorts.Contains(PartFilter))
                Notice("info","Clamp ports only","Traces stop at the clamp inlets. Check internal seals separately. Clamp internals and mounting holes are excluded from local gap checks.");
            else if (PartFilter!=null && snapshot.Uncolored.Contains(PartFilter))
                Notice("info","No colored bores in this part","Included in the assembly check. Local clearances require a colored passage.");
            else if(PendingHardware)
                Notice("info","Circuit results are available","The full check reads the assembly again so it includes any newly installed hardware.");
            else if(!detailed)
            {
                if(section==0 && cache==null) Notice("review","Clearance check incomplete","Open Detailed View to correct the clearance limits or run checks again.");
                else if(snapshot.AllowedUncoloredDrills.HasValue) Notice("review","Uncolored holes allowed","Review untraced branches and unmeasured passages manually.");
                else Notice("info",section==0?"Circuit clearance and connections":"Sealing and plugging",
                    groups.Any(g=>g.Tab==section) ? "Click an issue to expand or collapse it. Click a location to zoom in. Detailed View opens the same finding." :
                    "Detailed View shows the individual checks from this run.");
            }
            else if(current==Page.Clearances)
                Notice(cache==null?"review":"zoom",cache==null?"Run checks to update the limits":hits.Count+" clearance pairs",
                    "Click a row to zoom to the closest points. Drag the slider for a temporary cutoff. Reset view returns to the two typed limits.");
            else if(current==Page.Integrity && CheckFilter==15)
                Notice("external","External lines   /   "+snapshot.TubeCount+" tubes",
                    "Click a connection to see both sides. Click a trace to follow the path. Clear Issues only to see matched ends.");
            else if(current==Page.Integrity)
                Notice("zoom",checks.RowCount==0?"No rows match these filters":"Select a result to inspect it in Solid Edge",
                    "Choose Connections to review mating ports and block-offs. Select a result and use Trace circuit to see the connected path.");
            else
                Notice(errors>0?"error":reviews>0?"review":"ok",
                    String.Format("{0} errors    /    {1} for review    /    {2}    /    {3}",errors,reviews,
                        snapshot.HardwareChecked ? plugs+" plugs matched" : "Seals and plugs not checked",
                        cache!=null ? contacts+" contacts" : "Run checks to update clearances"),
                    snapshot.AllowedUncoloredDrills.HasValue ? "Uncolored holes allowed for this run. Check any untraced branches and unmeasured passages manually." :
                    snapshot.Uncolored.Count+snapshot.ClampPorts.Count>0 ? String.Format("{0} parts scanned. {1} checked for clearances. {2} included for connections or hardware only.",
                        snapshot.Locations.Count,snapshot.Locations.Count-snapshot.Uncolored.Count-snapshot.ClampPorts.Count,snapshot.Uncolored.Count+snapshot.ClampPorts.Count) :
                    snapshot.Assembly?"Select a total to open its results. Contact can indicate an intentional connection. Check each one against the design.":
                    "Part only. Open the fixture assembly to check plugs, transfers and seals.");
        }

        void ClearPreview(bool restoreCamera)
        {
            debounce.Stop();
            temporary=false;
            if (preview!=null || highlights!=null)
            using(new OleMessageFilter())
            {
                if(highlights!=null) highlights.Dispose();
                if(preview!=null)
                {
                    if(restoreCamera) preview.Close(true);
                    else preview.Dispose();
                }
            }
            highlights=null;
            preview=null;
            if(restore!=null) restore.Enabled=false;
        }

        void ShowHit(object row)
        {
            if(snapshot==null || row==null || busy || closing) return;
            debounce.Stop();
            var pair=row as Finding;
            var hit=row as IntegrityFinding;
            if(hit!=null && hit.First==null)
            {
                ClearPreview(false);
                Notice("review",hit.Check,hit.Detail);
                return;
            }
            try
            {
                using(new OleMessageFilter())
                {
                    if(highlights!=null) { highlights.Dispose(); highlights=null; }
                    var previous=preview;
                    var camera=previous==null?null:previous.StartingView;
                    preview=pair!=null?new SolidEdgeSource.Preview(snapshot.Locations,pair,camera):
                        new SolidEdgeSource.Preview(snapshot.PreviewLocations ?? snapshot.Locations,hit,camera);
                    if(previous!=null) previous.Close(false);
                }
                restore.Enabled=true;
                if(pair!=null)
                {
                    string heading=pair.Gap.HasValue ? "Gap   "+pair.Gap.Value.ToString(Advice.GapFormat)+" in" :
                        "Unmeasured   /   Face extents only";
                    if (pair.Gap>0)
                        heading+=preview.DistanceLine!=null && !preview.DistanceLine.IsDisposed ?
                            "   /   Gold line joins the closest points" : "   /   Distance line unavailable";
                    if (pair.Gap.HasValue)
                        heading+="   /   Cyan "+GapSurface(pair.First)+"   /   Magenta "+GapSurface(pair.Second);
                    Notice("zoom",heading,
                        "Cyan   "+pair.First.Selection+"   "+pair.First.Caption+"     /     Magenta   "+
                        pair.Second.Selection+"   "+pair.Second.Caption+"     "+pair.Reason);
                }
                else if(hit.Check=="Trace")
                {
                    var names=Components(hit.Members);
                    Notice("trace",hit.Circuit+" trace in yellow    /    "+names.Length+
                        (names.Length==1?" part":" parts")+"    /    Hover below for the full list",String.Join("    /    ",names));
                    tips.SetToolTip(detail,String.Join(Environment.NewLine,names)+Environment.NewLine+hit.Detail);
                }
                else Notice("zoom",hit.Circuit+"   /   "+hit.Check,hit.Detail);
            }
            catch(Exception ex)
            {
                ClearPreview(true);
                RefreshResults();
                Notice("error","Could not show this result",ex.Message);
            }
        }

        void HighlightBelow()
        {
            debounce.Stop();
            if(busy || closing || cache==null || current!=Page.Clearances || guideOpen || !detailed || section!=0) return;
            var rows=cache.Below(slider.Value).Where(IncludeGap).ToList();
            try
            {
                if(preview!=null) ClearPreview(false);
                using(new OleMessageFilter())
                {
                    if(highlights==null) highlights=new SolidEdgeSource.AllHighlights(snapshot.Locations);
                    highlights.Show(ClearanceResults.Members(rows));
                }
                temporary=true;
                restore.Enabled=true;
                tabs[1].Text=" Clearances  ("+rows.Count+")";
                ShowGaps(rows);
                Notice("highlight",rows.Count(r=>r.Gap.HasValue)+" measured pairs highlighted in magenta",
                    "Both sides of each measured pair are highlighted. Reset view returns to the configured limits.");
            }
            catch(Exception ex)
            {
                ClearPreview(true);
                RefreshResults();
                Notice("error","Could not highlight these holes",ex.Message);
            }
        }
    }
}
