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
            slider.Value=ClearanceResults.Initial;
            SetCutoffLabel();
            updating=false;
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
                    cache=snapshot.At(limits);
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
                snapshot.Integrity.Where(x=>CombinedScan.Includes(x,Filter)).ToList();
        }

        IntegrityFinding SelectedRoute()
        {
            if (busy || snapshot==null || checks==null) return null;
            var selected=checks.SelectedRows.Count==0 ? null : checks.SelectedRows[0].Tag as IntegrityFinding;
            return CombinedScan.TraceFor(FilteredChecks(),selected);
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
            Metric(3,snapshot!=null && !snapshot.Assembly?"Part only":plugs.ToString(),
                "Plugs matched","plug",Teal,Color.FromArgb(225,246,242));
            tiles[3].Enabled=snapshot!=null && snapshot.Assembly;
            routeTitle.Text=String.Format("Circuit paths   {0}     /     Click a row to highlight the trace",traces.Count);
            Populate(routes,traces.Select(t=>{
                // Every integrity row maps to its particular component of the
                // graph. Two disconnected traces can have the same paint color.
                var branch=all.Where(r=>r.First!=null && t.Members.Contains(r.First)).ToList();
                int total=hits.Count(r=>t.Members.Contains(r.First) || t.Members.Contains(r.Second) ||
                    (traces.Count(a=>a.Circuit==t.Circuit)==1 && CombinedScan.Includes(r,t.Circuit)));
                int n=branch.Count(r=>r.Status=="Error"), m=branch.Count(r=>r.Status=="Review");
                var row=Row(routes,t,t.Circuit,t.Status,t.Members.Length,
                    branch.Count(r=>CombinedScan.IsPlug(r) && r.Status=="Matched"),n,m,
                    cache==null?(object)"—":total,"Trace");
                if(n>0) row.Cells[4].Style.ForeColor=Danger;
                if(m>0) row.Cells[5].Style.ForeColor=Amber;
                row.Cells[1].ToolTipText=t.Detail;
                return row;
            }));
        }

        void RefreshResults()
        {
            if(busy || updating) return;
            var all=FilteredChecks();
            var hits=cache==null?new List<Finding>():cache.Configured().Where(x=>CombinedScan.Includes(x,Filter)).ToList();
            int errors=all.Count(x=>x.Status=="Error"), reviews=all.Count(x=>x.Status=="Review");
            int contacts=hits.Count(x=>x.Status=="Contact"), plugs=all.Count(x=>CombinedScan.IsPlug(x)&&x.Status=="Matched");
            updating=true;
            try
            {
                tabs[0].Text=" Overview";
                tabs[1].Text=" Clearances"+(snapshot==null?"":cache==null?"  !":"  ("+hits.Count+")");
                tabs[2].Text=" Circuit integrity"+(snapshot==null?"":"  ("+(errors+reviews)+")");
                ShowSummary(all,hits);
                ShowGaps(hits);
                ShowChecks(all);
            }
            finally { updating=false; }
            Display();
            if (snapshot==null) Notice("info",parts.SelectedIndex<0?"Load an active part or assembly":"Ready to run both checks",
                "The default minimum is .250 in. You can change both limits on the Clearances tab.");
            else if(guideOpen) Notice("info","Quick guide","Click Back to return to your results. Filter by color to narrow both checks.");
            else if(current==Page.Clearances)
                Notice(cache==null?"review":"zoom",cache==null?"Run checks to update the limits":hits.Count+" clearance pairs",
                    "Click a row to zoom to the closest points. Drag the slider for a temporary cutoff. Restore view returns to the two typed limits.");
            else if(current==Page.Integrity)
                Notice("zoom",checks.RowCount==0?"No rows match these filters":"Select a result to inspect it in Solid Edge",
                    "Click an O-ring error to see its opening and recess. Choose a circuit or a result, then use Trace circuit to see its full path.");
            else
                Notice(errors>0?"error":reviews>0?"review":"ok",
                    String.Format("{0} errors    /    {1} for review    /    {2}    /    {3}",errors,reviews,
                        snapshot.Assembly ? plugs+" plugs matched" : "Part only",
                        cache!=null ? contacts+" contacts" : "Run checks to update clearances"),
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
                    preview=pair!=null?new SolidEdgeSource.Preview(snapshot.Location,pair,camera):
                        new SolidEdgeSource.Preview(snapshot.Location,hit,camera);
                    if(previous!=null) previous.Close(false);
                }
                restore.Enabled=true;
                if(pair!=null)
                    Notice("zoom",pair.Gap.HasValue?"Gap   "+pair.Gap.Value.ToString("0.0000####")+" in":"Unmeasured   /   Face extents only",
                        "Cyan   "+pair.First.Caption+"       /       Magenta   "+pair.Second.Caption+"     "+pair.Reason);
                else Notice(hit.Check=="Trace"?"trace":"zoom",hit.Circuit+"   /   "+hit.Check,hit.Detail);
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
            if(busy || closing || cache==null || current!=Page.Clearances || guideOpen) return;
            var rows=cache.Below(slider.Value).Where(r=>CombinedScan.Includes(r,Filter)).ToList();
            try
            {
                if(preview!=null) ClearPreview(false);
                using(new OleMessageFilter())
                {
                    if(highlights==null) highlights=new SolidEdgeSource.AllHighlights(snapshot.Location);
                    highlights.Show(ClearanceResults.Members(rows));
                }
                temporary=true;
                restore.Enabled=true;
                tabs[1].Text=" Clearances  ("+rows.Count+")";
                ShowGaps(rows);
                Notice("highlight",rows.Count(r=>r.Gap.HasValue)+" measured pairs highlighted in magenta",
                    "Both sides of each measured pair are highlighted. Restore view returns to the configured limits.");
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
