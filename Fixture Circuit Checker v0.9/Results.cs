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

        const string ResetHint="Clear highlights and restore the camera and both clearance limits.";

        // A successful selection already has a highlighted row and CAD preview.
        // Keep additional measurement and trace information on the control
        // that clears the preview, without changing the list's height.
        void PreviewHint(string text)
        {
            tips.SetToolTip(restore,String.IsNullOrEmpty(text) ? ResetHint : ResetHint+Environment.NewLine+text);
            Notice("info","","");
            KeepSelectedRowVisible();
        }

        void Notice(string icon,string heading,string text)
        {
            var ink=icon=="error"?Danger:icon=="review"?Amber:Teal;
            bool opening=heading.Length>0 && !signal.Parent.Visible;
            signal.Parent.Visible=heading.Length>0;
            if(opening) KeepSelectedRowVisible();
            status.Text=heading;
            tips.SetToolTip(status,heading);
            tips.SetToolTip(signal,heading);
            status.ForeColor=ink;
            detail.Text=text;
            tips.SetToolTip(detail,text);
            signal.Image=Glyph(icon,ink,26);
        }

        void SetCutoffLabel()
        {
            cutoff.Text=(slider.Value/1000.0).ToString("0.000")+" in";
        }

        void SetDefaults()
        {
            updating=true;
            passages.Text=holes.Text=Targets.DefaultInches.ToString("0.000");
            sensing.Text=TraceEngine.DefaultSensingDiameter.ToString("0.0000");
            excludeCounterbores.Checked=true;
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
                sensingHint.Visible=pending;
                sensingHint.Text=pending ? "Run again" : "Next run";
                sensingHint.ForeColor=pending ? Amber : Muted;
                if (edited) Notice("info","Air sensing diameter",
                    pending ? "Click Run checks to apply this limit. The current results use "+snapshot.MaxSensingDiameter+" in." :
                    "The maximum applies to the open end of a straight or stepped sensing passage.");
            }
            catch (ArgumentException ex)
            {
                sensing.BackColor=Color.MistyRose;
                sensingHint.Visible=true;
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

        IntegrityFinding TraceFor(object item)
        {
            if(snapshot==null || item==null) return null;
            var selected=item as IntegrityFinding;
            if (selected!=null && selected.Check=="Trace") return selected;
            var matches=snapshot.Integrity.Where(x=>x.Check=="Trace");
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

        // The slider is a temporary filter over the measured envelope. Reuse
        // the same objects for both the CAD highlights and grouped findings.
        // Do not add a message strip when the user moves the slider.
        void RefreshResults(List<Finding> below=null)
        {
            if(busy || updating) return;
            if(cache!=null && below==null) below=cache.Below(slider.Value);
            var hits=cache==null ? new List<Finding>() : temporary ? below : cache.Configured();
            updating=true;
            try
            {
                groups=Advice.Groups(snapshot==null ? new List<IntegrityFinding>() : snapshot.Integrity,hits);
                if(highlights!=null)
                    foreach(var group in groups.Where(g=>g.Items.FirstOrDefault() is Finding))
                        expanded[0].Add(group.Key);
                int count=below==null?0:below.Count(r=>r.Gap.HasValue);
                pairCount.Text=below==null?"":count+(count==1?" pair":" pairs")+(highlights!=null?" highlighted":" below");
                SetHighlightButton();
                ShowBasic();
                Display();
            }
            finally { updating=false; }
            if(snapshot==null) Notice("info",parts.SelectedNames.Length==0?"Load an active part or assembly":ReadyTitle(),
                standalone ? "Open an assembly to check external lines, seals and plugs." :
                "Choose the parts, set the options above the tabs and click Run checks.");
            else if(guideOpen) Notice("info","Quick guide","Click Back to return to your results. Expand an issue and select a row to see its location.");
            else if(snapshot.AllowedUncoloredDrills.HasValue && snapshot.Circuits.Count==0)
                Notice("review","No colored passages to check","No circuit traces or passage clearances were calculated. Color the passage walls and run again.");
            else if(section==0 && cache==null) Notice("review","Clearance check incomplete","Check the limits in Options and run the checks again.");
            else if(snapshot.AllowedUncoloredDrills.HasValue) Notice("review","Uncolored holes allowed","Review untraced branches and unmeasured passages manually.");
            else if(snapshot.HardwareChecked!=includeHardware.Checked || snapshot.ExternalChecked!=includeExternal.Checked)
                StageChanged(this,EventArgs.Empty);
            else Notice("info","","");
        }

        void SetHighlightButton()
        {
            bool bulk=highlights!=null;
            highlight.Text=bulk?" Clear highlights":" Highlight all";
            highlight.AccessibleName=highlight.Text.Trim();
            highlight.Image=Glyph(bulk?"restore":"highlight",Teal);
            tips.SetToolTip(highlight,bulk?"Clear all highlighted pairs and return to the two typed limits.":
                "Highlight both holes of every measured pair below the slider value in magenta.");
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
            if(restore!=null)
            {
                restore.Enabled=false;
                tips.SetToolTip(restore,ResetHint);
            }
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
                    if(highlights!=null)
                    {
                        highlights.Dispose();
                        highlights=null;
                        SetHighlightButton();
                        pairCount.Text=pairCount.Text.Replace(" highlighted"," below");
                        issueList.Invalidate();
                    }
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
                    PreviewHint(heading+Environment.NewLine+
                        "Cyan   "+pair.First.Selection+"   "+pair.First.Caption+"     /     Magenta   "+
                        pair.Second.Selection+"   "+pair.Second.Caption+"     "+pair.Reason);
                }
                else if(hit.Check=="Trace")
                {
                    var names=Components(hit.Members);
                    PreviewHint(hit.Circuit+" trace in yellow    /    "+names.Length+
                        (names.Length==1?" part":" parts")+Environment.NewLine+
                        String.Join(Environment.NewLine,names)+Environment.NewLine+hit.Detail);
                }
                else PreviewHint(null);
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
            if(busy || closing || cache==null) return;
            guideOpen=false;
            section=0;
            var rows=cache.Below(slider.Value);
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
                selected[0]=null;
                RefreshResults(rows);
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
