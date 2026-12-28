using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Hammill.Automation;

[assembly: System.Reflection.AssemblyFileVersion("0.8.0.0")]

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
        enum Page { Overview, Clearances, Integrity }
        Page current;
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
        readonly ComboBox partFilter = new ComboBox { Name="PartFilter", DropDownStyle=ComboBoxStyle.DropDownList,
            Anchor=AnchorStyles.Left|AnchorStyles.Right, DropDownWidth=510, Width=185,
            AccessibleName="Filter both checks by selected part" };
        readonly ComboBox circuits = new ComboBox { Name="Circuit", Width=150, DropDownStyle=ComboBoxStyle.DropDownList,
            Anchor=AnchorStyles.Right, DrawMode=DrawMode.OwnerDrawFixed, AccessibleName="Filter both checks by circuit" };
        readonly TextBox passages = new TextBox {Name="Passages",Width=76,AccessibleName="Minimum between circuits in inches"};
        readonly TextBox holes = new TextBox {Name="Holes",Width=76,AccessibleName="Minimum to another hole in inches"};
        readonly TextBox sensing = new TextBox {Name="MaxSensingDiameter",Width=76,
            AccessibleName="Maximum air sensing hole diameter in inches"};
        Label sensingHint;
        readonly CheckBox issues = new CheckBox {Name="IssuesOnly", Text="Issues only", AutoSize=true, Anchor=AnchorStyles.Left};
        readonly ComboBox type = new ComboBox {Name="CheckType",Width=158,DropDownStyle=ComboBoxStyle.DropDownList,Anchor=AnchorStyles.Left};
        readonly TrackBar slider = new TrackBar {Name="Cutoff", Minimum=0, Maximum=ClearanceResults.Maximum,
            Value=ClearanceResults.Initial, SmallChange=1, LargeChange=25, TickFrequency=25, BackColor=Color.White,
            AccessibleName="Temporary clearance cutoff in thousandths of an inch", Dock=DockStyle.Fill};
        readonly Button[] tabs = new Button[3], tiles = new Button[4];
        readonly Control[] pages = new Control[3];
        readonly Panel body = new Panel {Dock=DockStyle.Fill, Margin=Padding.Empty};
        Button load, run, cancel, restore, guide, trace, reset, highlight;
        Label status, detail, cutoff, gapTitle, checkTitle, routeTitle, guidePrompt, colorWarning;
        PictureBox signal;
        Control guidePage;
        DataGridView gaps, checks, routes;

        internal CheckerWindow(bool autoScan = false, bool withHardware = false, bool withExternal = false)
        {
            Text = Title;
            using (var file = typeof(CheckerWindow).Assembly.GetManifestResourceStream("FixtureChecker.Icon"))
                Icon = new Icon(file);
            Font = new Font("Segoe UI",10);
            ForeColor = Ink;
            BackColor = Color.White;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.Font;
            ClientSize = new Size(1220,720);
            MinimumSize = new Size(1050,650);
            SuspendLayout();
            BuildWindow();
            includeHardware.Checked=withHardware;
            includeExternal.Checked=withExternal;
            foreach (var page in pages) body.Controls.Add(page);
            body.Controls.Add(basicPage);
            body.Controls.Add(guidePage);
            body.Controls.Add(timeline);
            circuits.Items.Add("All circuits");
            circuits.SelectedIndex = 0;
            partFilter.Items.Add("All selected parts");
            partFilter.SelectedIndex=0;
            SetCheckOptions();
            SetDefaults();
            BindActions();
            ShowPage(Page.Overview);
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
            trace.Click += delegate { ShowHit(SelectedRoute()); };
            circuits.SelectedIndexChanged += delegate { if (!updating) { ClearPreview(false); RefreshResults(); } };
            partFilter.SelectedIndexChanged += delegate { if (!updating) { ClearPreview(false); RefreshResults(); } };
            type.SelectedIndexChanged += delegate {
                if (updating) return;
                updating=true;
                if (!CanFilterIssues) issues.Checked=false;
                updating=false;
                ClearPreview(false);
                RefreshResults();
            };
            issues.CheckedChanged += delegate { if (!updating) { ClearPreview(false); RefreshResults(); } };
            passages.TextChanged += delegate { if (!updating) ApplyLimits(); };
            holes.TextChanged += delegate { if (!updating) ApplyLimits(); };
            sensing.TextChanged += delegate { if (!updating) UpdateSensingHint(true); };
            reset.Click += delegate { SetDefaults(); ApplyLimits(); };
            highlight.Click += delegate { HighlightBelow(); };
            slider.ValueChanged += delegate {
                SetCutoffLabel();
                if (!updating && cache != null && !busy) debounce.Start();
            };
            debounce.Tick += delegate { HighlightBelow(); };
            checks.SelectionChanged += delegate { if (!updating) trace.Enabled = SelectedRoute()!=null; };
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

        void ShowPage(Page page)
        {
            if(page!=current) hardwareInAllChecks=false;
            if (section!=0) section=0;
            current = page;
            guideOpen = false;
            ClearPreview(false);
            RefreshResults();
        }

        void Display()
        {
            bool ready = snapshot != null && !busy;
            colorWarning.Visible = ready && snapshot.AllowedUncoloredDrills.HasValue;
            bool showGuide = guideOpen || (snapshot == null && section==0 && !detailed);
            bool useBasic = !detailed || PendingHardware;
            bool showDetails = !busy && !showGuide && !useBasic;
            UpdateNavigation(showDetails);
            for (int i=0; i<tabs.Length; ++i)
            {
                bool here = i==(int)current && !guideOpen;
                tabs[i].BackColor = here ? Teal : Pale;
                tabs[i].FlatAppearance.MouseOverBackColor=here?Color.FromArgb(0,123,127):Line;
                tabs[i].ForeColor = here ? Color.White : Ink;
                tabs[i].Image = Glyph(new[] {"overview","clearance","integrity"}[i],tabs[i].ForeColor);
                tabs[i].Enabled = !busy;
                pages[i].Visible = showDetails && current==(Page)i;
            }
            guidePage.Visible = !busy && showGuide;
            basicPage.Visible = !busy && !showGuide && useBasic;
            guide.Text = guideOpen ? " Back" : " Quick guide";
            guide.Visible = guideOpen || !showGuide;
            guide.Enabled = !busy;
            if (busy) timeline.BringToFront();
            else if (showGuide) guidePage.BringToFront();
            else if (useBasic) basicPage.BringToFront();
            else pages[(int)current].BringToFront();
            parts.Enabled = load.Enabled = !busy;
            run.Enabled = !busy && parts.SelectedNames.Length>0;
            cancel.Visible = busy;
            cancel.Enabled = busy && !cancelled;
            restore.Enabled = preview!=null || highlights!=null || temporary;
            circuits.Enabled = ready && !showGuide;
            partFilter.Enabled=ready && !showGuide && partFilter.Items.Count>2;
            passages.Enabled = holes.Enabled = sensing.Enabled = reset.Enabled = !busy;
            if (!busy) UpdateSensingHint(false);
            slider.Enabled = highlight.Enabled = ready && cache!=null;
            type.Enabled = ready;
            issues.Enabled = ready && CanFilterIssues;
            trace.Enabled = ready && showDetails && current==Page.Integrity && SelectedRoute()!=null;
            guidePrompt.Text = snapshot == null ? "Check the passages first. Add external lines and sealing hardware as the design progresses." :
                "Click a result to zoom in. Reset view returns to your starting camera.";
        }

        void ResetData()
        {
            ClearPreview(false);
            snapshot = null;
            cache = null;
            ResetSelection();
            updating = true;
            circuits.Items.Clear();
            circuits.Items.Add("All circuits");
            circuits.SelectedIndex = 0;
            partFilter.Items.Clear();
            partFilter.Items.Add("All selected parts");
            partFilter.SelectedIndex=0;
            type.SelectedIndex = 0;
            issues.Checked = false;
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
            current = Page.Overview;
            Run(null, () => SolidEdgeSource.Discover(() => cancelled, timeline.Report), choices => {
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
                detailed=true;
                ShowPage(Page.Clearances);
                sensing.Focus();
                sensing.SelectAll();
                Notice("error","Check the air sensing diameter",ex.Message);
                return;
            }
            Targets limits;
            try { limits = Targets.Parse(passages.Text,holes.Text); }
            catch (ArgumentException ex)
            {
                detailed=true;
                ShowPage(Page.Clearances);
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
                ++scanNumber;
                if (data.AllowedUncoloredDrills.HasValue)
                    colorWarning.Text=data.Circuits.Count==0 ? "No colored passages" :
                        "Uncolored drills allowed   /   "+data.AllowedUncoloredDrills.Value;
                cache = snapshot.At(limits,excludeCounterbores.Checked);
                updating = true;
                if (allVisible) parts.LoadChoices(snapshot.VisibleChoices);
                foreach (string part in snapshot.Locations.Keys) partFilter.Items.Add(part);
                if (snapshot.ExternalChecked)
                    foreach (string part in snapshot.Integrity.Where(r=>r.Check=="Trace").SelectMany(r=>r.Members)
                        .Select(f=>f.Selection).Distinct().Where(n=>!snapshot.Locations.ContainsKey(n)))
                        partFilter.Items.Add(part);
                foreach (string name in snapshot.Circuits) circuits.Items.Add(name);
                updating = false;
                RefreshResults();
            });
        }
    }
}
