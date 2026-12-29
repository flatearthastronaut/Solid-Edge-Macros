using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Hammill.Automation;

[assembly: System.Reflection.AssemblyFileVersion("0.9.0.0")]

namespace FixtureChecker
{
    internal static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            SingleInstanceWindow.Run(@"Local\Hammill.FixtureCircuitChecker", CheckerWindow.Title, delegate {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                using (var window = new CheckerWindow(args.Contains("-inspect",StringComparer.OrdinalIgnoreCase),
                    args.Contains("-hardware",StringComparer.OrdinalIgnoreCase),
                    args.Contains("-external",StringComparer.OrdinalIgnoreCase)))
                    Application.Run(window);
            });
        }
    }

    internal sealed partial class CheckerWindow : Form
    {
        internal const string Title = "Fixture Circuit Checker";
        bool busy, closing, updating, guideOpen, temporary;
        volatile bool cancelled;
        CombinedScan snapshot;
        ClearanceResults cache;
        SolidEdgeSource.Preview preview;
        SolidEdgeSource.AllHighlights highlights;
        readonly System.Windows.Forms.Timer debounce = new System.Windows.Forms.Timer { Interval = 85 };
        readonly ReadingTimeline timeline = new ReadingTimeline();
        readonly ToolTip tips = new ToolTip { InitialDelay=350, ReshowDelay=100, AutoPopDelay=12000, ShowAlways=true };
        readonly Dictionary<string,Image> images = new Dictionary<string,Image>();
        readonly PartPicker parts = new PartPicker();
        readonly TextBox passages = new TextBox {Name="Passages",Width=76,AccessibleName="Minimum between circuits in inches"};
        readonly TextBox holes = new TextBox {Name="Holes",Width=76,AccessibleName="Minimum to another hole in inches"};
        readonly TextBox sensing = new TextBox {Name="MaxSensingDiameter",Width=76,
            AccessibleName="Maximum air sensing hole diameter in inches"};
        Label sensingHint;
        readonly TrackBar slider = new TrackBar {Name="Cutoff", Minimum=0, Maximum=ClearanceResults.Maximum,
            Value=ClearanceResults.Initial, SmallChange=1, LargeChange=25, TickFrequency=25, BackColor=Color.White,
            AccessibleName="Temporary clearance cutoff in thousandths of an inch", Dock=DockStyle.Fill};
        readonly Panel body = new Panel {Dock=DockStyle.Fill, Margin=Padding.Empty};
        Button load, run, cancel, restore, guide, reset, highlight;
        Label status, detail, cutoff, pairCount, fileName, guidePrompt, colorWarning;
        PictureBox signal;
        Control guidePage;

        internal CheckerWindow(bool autoScan = false, bool withHardware = false, bool withExternal = false)
        {
            Text = Title;
            using (var file = typeof(CheckerWindow).Assembly.GetManifestResourceStream("FixtureChecker.Icon"))
                Icon = new Icon(file);
            // Use the actual semibold face for the smaller Segoe text. GDI's
            // regular weight loses thin strokes on some shop-floor displays.
            Font = new Font("Segoe UI Semibold",11);
            ForeColor = Ink;
            BackColor = Color.White;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.Font;
            // The extra 20% gives the permanent options and the findings separate space.
            var area=Screen.FromPoint(Cursor.Position).WorkingArea;
            ClientSize = new Size(Math.Min(1220,area.Width-20),Math.Min(864,area.Height-44));
            MinimumSize = new Size(1050,650);
            SuspendLayout();
            BuildWindow();
            includeHardware.Checked=withHardware;
            includeExternal.Checked=withExternal;
            body.Controls.Add(basicPage);
            body.Controls.Add(guidePage);
            body.Controls.Add(timeline);
            SetDefaults();
            BindActions();
            RefreshResults();
            ResumeLayout(true);
            Shown += delegate { LoadParts(autoScan); };
        }

        void BindActions()
        {
            load.Click += delegate { LoadParts(false); };
            parts.SelectionChanged += delegate { if (!updating) { ResetData(); RefreshResults(); } };
            run.Click += delegate { ScanPart(); };
            cancel.Click += delegate { CancelScan(); };
            guide.Click += delegate { guideOpen = !guideOpen; RefreshResults(); };
            restore.Click += delegate { ClearPreview(true); RefreshResults(); };
            passages.TextChanged += delegate { if (!updating) ApplyLimits(); };
            holes.TextChanged += delegate { if (!updating) ApplyLimits(); };
            sensing.TextChanged += delegate { if (!updating) UpdateSensingHint(true); };
            reset.Click += delegate { SetDefaults(); ApplyLimits(); };
            highlight.Click += delegate {
                if (highlights!=null) { ClearPreview(false); RefreshResults(); }
                else HighlightBelow();
            };
            slider.ValueChanged += delegate {
                SetCutoffLabel();
                if (!updating && cache != null && !busy) debounce.Start();
            };
            debounce.Tick += delegate { HighlightBelow(); };
            FormClosing += delegate(object s, FormClosingEventArgs e) {
                if (!busy) return;
                e.Cancel = true;
                closing = true;
                CancelScan();
            };
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !IsDisposed)
            {
                ClearPreview(false);
                debounce.Dispose();
                tips.Dispose();
                foreach (var image in images.Values) image.Dispose();
                images.Clear();
                if (Icon!=null) Icon.Dispose();
            }
            base.Dispose(disposing);
        }

        void Display()
        {
            bool ready = snapshot != null && !busy;
            colorWarning.Visible = ready && snapshot.AllowedUncoloredDrills.HasValue;
            bool showGuide = guideOpen || (snapshot == null && section==0);
            UpdateNavigation();
            guidePage.Visible = !busy && showGuide;
            basicPage.Visible = !busy && !showGuide;
            guide.Text = guideOpen ? " Back" : " Quick guide";
            guide.Image = Glyph(guideOpen?"back":"overview",Teal);
            guide.AccessibleName=guide.Text.Trim();
            tips.SetToolTip(guide,guideOpen?"Return to the same findings and expanded groups.":"See all four checks at a glance.");
            guide.Enabled = !busy && (!showGuide || guideOpen);
            if (busy) timeline.BringToFront();
            else if (showGuide) guidePage.BringToFront();
            else basicPage.BringToFront();
            parts.Enabled = load.Enabled = !busy;
            run.Enabled = !busy && parts.SelectedNames.Length>0;
            cancel.Visible = busy;
            cancel.Enabled = busy && !cancelled;
            restore.Enabled = preview!=null || highlights!=null || temporary;
            passages.Enabled = holes.Enabled = sensing.Enabled = excludeCounterbores.Enabled = reset.Enabled = !busy;
            if (!busy) UpdateSensingHint(false);
            slider.Enabled = highlight.Enabled = ready && cache!=null;
            SetCutoffLabel();
            guidePrompt.Text = snapshot == null ? "Check the passages first. Add external lines and sealing hardware as the design progresses." :
                "Click a result to zoom in. Reset view returns to your starting camera.";
        }

        void ResetData()
        {
            ClearPreview(false);
            snapshot = null;
            tips.SetToolTip(fileName,fileName.Text);
            cache = null;
            ResetSelection();
            updating = true;
            passages.BackColor=holes.BackColor=Color.White;
            slider.Value = ClearanceResults.Initial;
            updating = false;
        }

        // One worker STA owns the complete scan and releases all COM references
        // before the form displays a result. Cancel never publishes a partial set.
        void Run<T>(string selection, Func<T> work, Action<T> complete)
        {
            if (busy || closing) return;
            ResetData();
            guideOpen = false;
            cancelled = false;
            busy = true;
            Notice("info",selection==null ? "Reading active document" :
                includeExternal.Checked ? "Checking "+ScanScope(true,includeHardware.Checked).ToLowerInvariant() :
                includeHardware.Checked ? "Checking circuits, seals and plugs" : "Checking circuit clearance and connections",
                "You can cancel after the current Solid Edge operation.");
            timeline.IncludeHardware=includeHardware.Checked;
            timeline.Start(selection);
            Display();
            var worker = new Thread(new ThreadStart(delegate {
                string failure = null;
                CircuitColorException colors = null;
                T result = default(T);
                try { using (new OleMessageFilter()) result = work(); }
                catch (OperationCanceledException) { failure = "Cancelled."; }
                catch (CircuitColorException ex) { colors=ex; failure=ex.Message; }
                catch (Exception ex) { failure = ex.Message; }
                BeginInvoke((Action)delegate {
                    timeline.Finish();
                    busy = false;
                    if (closing) { Close(); return; }
                    if (!cancelled && failure == null) complete(result);
                    else
                    {
                        RefreshResults();
                        if (cancelled) Notice("info","Cancelled","No partial results displayed.");
                        else if (colors!=null)
                        {
                            if (colors.VisibleChoices!=null)
                            {
                                updating=true;
                                parts.LoadChoices(colors.VisibleChoices);
                                updating=false;
                            }
                            Notice("error","Circuit colors required",CircuitColorException.Required);
                        }
                        else Notice("error","Could not finish",failure);
                    }
                });
            }));
            worker.SetApartmentState(ApartmentState.STA);
            worker.IsBackground = true;
            worker.Start();
        }

        void CancelScan()
        {
            cancelled = true;
            cancel.Enabled = false;
            timeline.Cancelling();
            Notice("info","Cancelling","Waiting for the current Solid Edge operation to finish.");
        }

        void LoadParts(bool autoScan)
        {
            standalone=false;
            parts.LoadChoices(null);
            section=0;
            fileName.Text="";
            string document="";
            // Transfer just the document name back from the discovery STA.
            Run(null, () => SolidEdgeSource.Discover(() => cancelled, timeline.Report,name=>document=name), choices => {
                fileName.Text=document;
                tips.SetToolTip(fileName,document+"   /   Reload the active file after editing or switching documents.");
                standalone=choices.Count==1 && choices[0].Standalone;
                if(standalone) includeExternal.Checked=includeHardware.Checked=false;
                parts.LoadChoices(choices);
                RefreshResults();
                if (parts.SelectedNames.Length==0) Notice("review","No eligible visible parts",
                    "Show the components to check in Solid Edge or choose a part manually.");
                else if (autoScan) ScanPart();
            });
        }

        // The STA worker owns only detached model data while waiting. Marshal
        // the prompt to the window thread so its previews and child dialogs
        // use the checker's normal ownership and cleanup rules.
        bool AskAboutColors(CircuitColorException error)
        {
            return (bool)Invoke(new Func<bool>(delegate {
                if (closing || cancelled) return false;
                using (var dialog = new CircuitColorDialog(error))
                {
                    dialog.Icon=Icon;
                    return dialog.ShowDialog(this)==DialogResult.Yes;
                }
            }));
        }

        void ScanPart()
        {
            string[] selection=parts.SelectedNames;
            if (selection.Length==0) return;
            // Capture the full-precision threshold before entering the scan
            // worker. A cached gap change cannot reclassify a traced outlet.
            double maxSensingDiameter;
            try { maxSensingDiameter=ReadSensingDiameter(); }
            catch (ArgumentException ex)
            {
                sensing.Focus();
                sensing.SelectAll();
                Notice("error","Check the air sensing diameter",ex.Message);
                return;
            }
            Targets limits;
            try { limits = Targets.Parse(passages.Text,holes.Text); }
            catch (ArgumentException ex)
            {
                Notice("error","Check the clearance limits",ex.Message);
                return;
            }
            string label=selection.Length==1 ? selection[0] : selection.Length+" selected parts";
            bool allVisible=parts.AllVisibleSelected;
            // Capture the design stage on the UI thread. A presentation
            // change must never re-enter Solid Edge or launch this worker.
            bool hardware=includeHardware.Checked, external=includeExternal.Checked;
            if (!hardware) section=0;
            Run(allVisible ? "All Visible Parts" : label, () => CombinedScan.Read(selection,limits,
                ()=>cancelled,timeline.Report,allVisible,AskAboutColors,hardware,external,maxSensingDiameter), data => {
                snapshot = data;
                // All Visible Parts refreshes the inventory at scan time. Use
                // the file associated with those faces for the finished run.
                var location=data.Locations.Values.FirstOrDefault();
                if(location!=null && !String.IsNullOrEmpty(location.Document))
                    fileName.Text=System.IO.Path.GetFileName(location.Document);
                // Attach the completed scope to the file. Pending Options edits
                // must never change the scope or line count of this scan.
                ++scanNumber;
                string scope=data.ExternalChecked ? data.TubeCount+(data.TubeCount==1?" external line":" external lines")+
                    (data.HardwareChecked?" + hardware":"") : ScanScope(false,data.HardwareChecked);
                tips.SetToolTip(fileName,(location==null ? fileName.Text : location.Document)+Environment.NewLine+
                    "Run "+scanNumber+"   /   "+scope+Environment.NewLine+"Run checks again after editing the model.");
                if (data.AllowedUncoloredDrills.HasValue)
                    colorWarning.Text=data.Circuits.Count==0 ? "No colored passages" :
                        "Uncolored drills allowed   /   "+data.AllowedUncoloredDrills.Value;
                cache = snapshot.At(limits,excludeCounterbores.Checked);
                updating = true;
                if (allVisible) parts.LoadChoices(snapshot.VisibleChoices);
                updating = false;
                RefreshResults();
            });
        }
    }
}
