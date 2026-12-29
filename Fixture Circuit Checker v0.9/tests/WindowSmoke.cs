using System;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Hammill.Automation;
using A = SolidEdge.Assembly.Interop;
using F = SolidEdge.Framework.Interop;

namespace FixtureChecker
{
    internal sealed partial class CheckerWindow
    {
        // Only compiled into Tests.exe. The synthetic form is shown at real
        // window sizes, but bypasses the Shown handler that reads Solid Edge.
        readonly bool offlineWindow;

        internal CheckerWindow(CombinedScan sample) : this(false,sample.HardwareChecked,sample.ExternalChecked)
        {
            offlineWindow=true;
            ShowInTaskbar=false;
            Text=Title+" (offline layout test)";
            fileName.Text="Sample fixture.asm";
            parts.LoadChoices(sample.VisibleChoices);
            snapshot=sample;
            cache=sample.At(new Targets());
            RefreshResults();
        }

        protected override void OnShown(EventArgs e)
        {
            if (!offlineWindow) base.OnShown(e);
        }

        internal void TestPreviewHint(string text) { PreviewHint(text); }
        internal void TestWarning() { Notice("review","Clearance check incomplete","Check the limits in Options."); }
        internal string TestScope { get { return tips.GetToolTip(fileName); } }

        internal string TestToolTip(Control field) { return tips.GetToolTip(field); }

        // A matched port is deliberately absent from the issue list. Exercise
        // that CAD preview path directly in tests without exposing a second UI.
        internal void PreviewForTest(IntegrityFinding hit)
        {
            if (snapshot==null || !snapshot.Integrity.Contains(hit))
                throw new InvalidOperationException("A preview must belong to the current scan.");
            ShowHit(hit);
        }
    }

    // Opt-in test against the four circuit parts or all visible parts in 21922.
    // Use the actual form, STA worker, grid events and CAD preview. Never open
    // a different file or clear another tool's highlight sets.
    internal static partial class WindowSmoke
    {
        static void Require(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }

        static T Find<T>(Control form, string name) where T : Control
        {
            return (T)form.Controls.Find(name, true).Single();
        }

        static T[] Findings<T>(DataGridView grid) where T : class
        {
            return grid.Rows.Cast<DataGridViewRow>().Where(r => r.Visible && !r.IsNewRow)
                .Select(r => r.Tag).OfType<T>().ToArray();
        }

        static void Press(Control form, string name)
        {
            var button = Find<Button>(form, name);
            Require(button.Visible && button.Enabled, name + " is unavailable.");
            button.PerformClick();
            Application.DoEvents();
        }

        // The header and location rows share one grid. Compare row identities,
        // not just counts, so a missing occurrence cannot hide behind a duplicate.
        static DataGridView ExpandedList(Form form)
        {
            var list=Find<DataGridView>(form,"IssueList");
            if (!list.Visible) return list;
            var expected=Findings<Advice>(list).SelectMany(g=>g.Items).ToArray();
            if (expected.Length>0 && list.RowCount!=expected.Length+Findings<Advice>(list).Length)
                Press(form,"CollapseAll");
            Require(expected.SequenceEqual(list.Rows.Cast<DataGridViewRow>().Select(r=>r.Tag).Where(t=>!(t is Advice))),
                "Expand all did not show every location in its own group.");
            return list;
        }

        static void CheckIssueTab(Form form,CombinedScan scan,int tab)
        {
            var list=ExpandedList(form);
            var expected=scan.Integrity.Where(x=>CombinedScan.Issue(x) && Advice.TabFor(x)==tab).ToArray();
            var actual=Findings<IntegrityFinding>(list);
            Require(actual.Length==expected.Length && !expected.Except(actual).Any() &&
                Findings<Advice>(list).All(g=>g.Tab==tab) && (tab==0 || !Findings<Finding>(list).Any()),
                "Missing, repeated or misplaced checks on the "+(tab==0?"circuit":"hardware")+" tab.");
        }

        static void Capture(Form form, string name)
        {
            Application.DoEvents();
            using (var image = new Bitmap(form.Width, form.Height))
            {
                form.DrawToBitmap(image, new Rectangle(Point.Empty, form.Size));
                image.Save(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, name + ".png"));
            }
        }

        static readonly string[] Expected = {
            "base plate 21922.par:1", "manifold, front 21922.par:1",
            "manifold, LH 21922.par:1", "manifold, RH 21922.par:1"
        };

        static string Status(Form form)
        {
            return Find<Label>(form,"Status").Text + " / " + Find<Label>(form,"Detail").Text;
        }

        static void WaitForWork(Form form, bool checkStarted=false)
        {
            var reading = Find<ReadingTimeline>(form, "ReadingTimeline");
            var load = Find<Button>(form, "LoadParts");
            var clock = Stopwatch.StartNew();
            // The Check click pumps messages and may already have completed a
            // short run, including opening and closing an error dialog.
            bool sawProgress = checkStarted || reading.Visible;
            do
            {
                Application.DoEvents();
                sawProgress |= reading.Visible;
                if (load.Enabled && !reading.Visible && sawProgress) break;
                if (clock.Elapsed.TotalSeconds > 480)
                    throw new TimeoutException("Timed out reading the assembly. " + Status(form));
                System.Threading.Thread.Sleep(25);
            } while (true);
            Console.WriteLine(Status(form));
        }

        // ShowDialog runs a nested message loop inside DoEvents. Arm the timer
        // before clicking Check so even an immediate validation failure can be
        // inspected and dismissed. Rethrow UI assertions outside the modal loop.
        static Surface[] RunChecks(Form form, string capture, Action<Form,DataGridView> preview=null,
            bool allowUncolored=false,Action<Surface[]> verifyDrills=null)
        {
            Surface[] missing = null;
            Exception failure = null;
            bool handling = false;
            using (var timer = new Timer { Interval=150 })
            {
                timer.Tick += delegate {
                    if (handling) return;
                    var dialog = Application.OpenForms.Cast<Form>()
                        .FirstOrDefault(f=>f.Visible && f.Name=="CircuitColorDialog");
                    if (dialog==null) return;
                    handling = true;
                    try
                    {
                        Require(missing==null, "Repeated color warning from one scan.");
                        Capture(dialog,capture);
                        Require(Find<Label>(dialog,"Required").Text==CircuitColorException.Required,
                            "Missing circuit color instruction.");
                        var grid = Find<DataGridView>(dialog,"MissingDrills");
                        missing = Findings<Surface>(grid);
                        foreach (var f in missing)
                            Console.WriteLine("Uncolored: {0}  {1}  diameter {2:0.0000} in",
                                f.Selection,f.Caption,2*f.Radius);
                        var reported = ((CircuitColorDialog)dialog).Error.Missing;
                        Require(grid.Visible && missing.Length==reported.Length && !reported.Except(missing).Any(),
                            "The dialog omitted one or more uncolored drills.");
                        foreach (DataGridViewRow row in grid.Rows)
                        {
                            var face=(Surface)row.Tag;
                            Require((string)row.Cells["Part"].Value==face.Selection &&
                                Convert.ToInt32(row.Cells["Face ID"].Value)==face.Id &&
                                Math.Abs(Convert.ToDouble(row.Cells["Diameter (in)"].Value)-2*face.Radius)<.000001,
                                "Displayed drill details disagree with the reported face.");
                        }
                        if (preview!=null) preview(dialog,grid);
                        if (allowUncolored)
                        {
                            if (verifyDrills!=null) verifyDrills(missing);
                            else CheckMissingFeeds(missing,false);
                            AnswerWarning(dialog,"No");
                            RequireEmptyGrids(form);
                            AnswerWarning(dialog,"Yes");
                        }
                        else Press(dialog,"CloseColors");
                    }
                    catch (Exception ex) { if (failure==null) failure=ex; }
                    finally
                    {
                        // Never strand the test in ShowDialog if a control
                        // changed, an assertion failed or a capture failed.
                        try
                        {
                            if (!dialog.IsDisposed && dialog.Visible && dialog.DialogResult==DialogResult.None)
                                dialog.Close();
                        }
                        catch (Exception ex)
                        {
                            if (failure==null) failure=ex;
                            if (!dialog.IsDisposed) dialog.DialogResult=DialogResult.Cancel;
                        }
                        handling=false;
                    }
                };
                timer.Start();
                Press(form,"Check");
                WaitForWork(form,true);
            }
            if (failure!=null) throw new InvalidOperationException("Circuit color dialog test failed.",failure);
            return missing;
        }

        static void CheckDrillPreview(Form dialog, DataGridView grid, F.HighlightSets sets, int before,
            Camera start, F.View view)
        {
            var row=grid.Rows.Cast<DataGridViewRow>().FirstOrDefault(r=>{
                var face=(Surface)r.Tag;
                return face.Id==36548 && String.Equals(face.Selection,Expected[0],StringComparison.OrdinalIgnoreCase);
            });
            Require(row!=null,"The dialog has no base plate feed 36548 to preview.");
            var restore=Find<Button>(dialog,"RestoreColors");
            Require(!restore.Enabled && sets.Count==before && start.Matches(new Camera(view)),
                "Opening the warning changed the camera or highlights.");
            Click(grid,row);
            Require(restore.Enabled && sets.Count==before+1 && !start.Matches(new Camera(view)),
                "Missing drill preview failed. "+Find<Label>(dialog,"ColorStatus").Text);
            CheckSet(sets,before+1,1,Color.Yellow);
            Capture(dialog,"missing-drills-preview");
            Press(dialog,"RestoreColors");
            Require(!restore.Enabled && sets.Count==before && start.Matches(new Camera(view)),
                "Reset view in the missing drill dialog left highlights or changed the camera.");
            Console.WriteLine("PASS base plate drill 36548: one yellow face, zoom and restore.");
        }

        static void CheckMissingFeeds(Surface[] missing, bool allParts)
        {
            // IDs belong to one occurrence. A matching ID on a different part
            // cannot stand in for one of the bare base plate feed drillings.
            int[] expectedIds = {36548,36518,28249,28216,17963,17996,17930,17535,17803,17669,34876,34721};
            var feeds = missing.Where(f=>String.Equals(f.Selection,Expected[0],StringComparison.OrdinalIgnoreCase) &&
                expectedIds.Contains(f.Id) && f.Diameter(.3125)).ToArray();
            foreach (var extra in missing.Except(feeds))
                Console.WriteLine("Additional drill: {0}  {1}  diameter {2:0.0000} in",
                    extra.Selection,extra.Caption,2*extra.Radius);
            Require(feeds.Length==expectedIds.Length && !expectedIds.Except(feeds.Select(f=>f.Id)).Any(),
                "The warning did not identify every .3125 base plate feed drill exactly once.");
            Require(allParts || missing.Length==feeds.Length,"Unexpected extra uncolored drill on the four circuit parts.");
            Console.WriteLine("PASS missing circuit colors: 12 known base plate feeds, {0} additional.",
                missing.Length-feeds.Length);
        }

        static void RequireEmptyGrids(Form form)
        {
            Require(Find<DataGridView>(form,"IssueList").RowCount==0 && ((CheckerWindow)form).TestSnapshot==null,
                "The color warning exposed stale or partial results.");
        }

        static void CheckMissing(Form form, Surface[] missing, bool allParts)
        {
            CheckMissingFeeds(missing,allParts);
            RequireEmptyGrids(form);
            Require(!Find<Button>(form,"HighlightAll").Enabled && !Find<Button>(form,"RestoreView").Enabled &&
                !Find<Button>(form,"TraceIssue").CanSelect && Find<Button>(form,"Check").Enabled,
                "A blocked scan left stale actions enabled or prevented another check.");
            Console.WriteLine("PASS blocked check published no partial results.");
        }

        // Only handle a new form. The confirmation runs inside the missing
        // drill dialog's modal loop and must never dismiss its parent.
        static void WithModal(string name, Action open, Action<Form> exercise)
        {
            var existing=Application.OpenForms.Cast<Form>().ToArray();
            Exception failure = null;
            bool visited = false;
            using (var timer = new Timer { Interval = 150 })
            {
                timer.Tick += delegate {
                    var dialog = Application.OpenForms.Cast<Form>()
                        .FirstOrDefault(f=>f.Visible && f.Modal && !existing.Contains(f));
                    if (dialog == null) return;
                    timer.Stop();
                    visited = true;
                    try
                    {
                        Require(dialog.Name==name,"Expected "+name+" but found "+dialog.Name+".");
                        exercise(dialog);
                    }
                    catch (Exception ex) { failure = ex; }
                    finally
                    {
                        if (!dialog.IsDisposed && dialog.Visible && dialog.DialogResult==DialogResult.None)
                            dialog.DialogResult=DialogResult.Cancel;
                    }
                };
                timer.Start();
                open();
            }
            if (failure != null) throw new InvalidOperationException(name+" test failed.", failure);
            Require(visited, name+" did not open.");
        }

        static void WithChecklist(Form form, Action<Form> exercise)
        {
            WithModal("PartChecklist",()=>Press(form,"ChooseParts"),exercise);
        }

        static void AnswerWarning(Form dialog, string answer, bool capture=false)
        {
            var grid=Find<DataGridView>(dialog,"MissingDrills");
            var before=Findings<Surface>(grid);
            Require(Find<Button>(dialog,"AllowUncolored").Text=="Allow Un-colored Holes",
                "Incorrect override button text.");
            WithModal("ConfirmUncolored",()=>Press(dialog,"AllowUncolored"),warning=>{
                // Keep the exact warning, including both spaces after the question.
                Require(Find<Label>(warning,"WarningText").Text==
                    "Are you sure?  You really should color code all of your circuits.",
                    "The warning wording changed.");
                var no=Find<Button>(warning,"No");
                var yes=Find<Button>(warning,"Yes");
                Require(no.Enabled && no.Visible && no.Text=="No" && yes.Enabled && yes.Visible && yes.Text=="Yes" &&
                    warning.AcceptButton==no && warning.CancelButton==no,
                    "Confirmation must offer both choices and default to No.");
                if (capture) Capture(warning,"confirm-uncolored");
                if (answer=="Close") warning.Close();
                else Press(warning,answer);
            });
            Require(!Application.OpenForms.Cast<Form>().Any(f=>f.Visible && f.Name=="ConfirmUncolored"),
                "Confirmation was left open.");
            if (answer=="Yes")
                Require(dialog.DialogResult==DialogResult.Yes,"Yes did not accept the current scan.");
            else
                Require(dialog.Visible && dialog.Enabled && dialog.DialogResult==DialogResult.None &&
                    grid.Visible && Findings<Surface>(grid).SequenceEqual(before),
                    answer+" did not preserve the missing drill list.");
        }

        static void CheckOverrideOffline(Form host)
        {
            var drills=new[] {
                new Surface { Selection=Expected[0], Feature="Feed", Id=36548, Kind=Surface.Cylinder, Radius=.15625 },
                new Surface { Selection=Expected[0], Feature="Feed", Id=36518, Kind=Surface.Cylinder, Radius=.15625 }
            };
            var error=new CircuitColorException("Found 2 uncolored passage drills.",drills);
            using (var dialog=new CircuitColorDialog(error))
            {
                DialogResult result=DialogResult.None;
                WithModal("CircuitColorDialog",()=>result=dialog.ShowDialog(host),list=>{
                    Require(Findings<Surface>(Find<DataGridView>(list,"MissingDrills")).SequenceEqual(drills),
                        "Missing drill list was not populated.");
                    AnswerWarning(list,"No",true);
                    AnswerWarning(list,"Close");
                    AnswerWarning(list,"Yes");
                });
                Require(result==DialogResult.Yes && !dialog.Visible,"Yes did not close both dialogs.");
            }
            // A later prompt must never inherit acceptance from the last one.
            using (var dialog=new CircuitColorDialog(error))
            {
                DialogResult result=DialogResult.None;
                WithModal("CircuitColorDialog",()=>result=dialog.ShowDialog(host),list=>list.Close());
                Require(result==DialogResult.Cancel && !dialog.Visible,"Closing the drill list allowed a scan.");
            }
            Console.WriteLine("PASS uncolored drill confirmation: No, window close, Yes and a new prompt.");
        }

        static void CheckSelectAll(Form dialog, string query, bool capture)
        {
            var grid = Find<DataGridView>(dialog,"PartChoices");
            var search = Find<TextBox>(dialog,"SearchParts");
            var all = PickerInstances(grid).Select(r=>(PartChoice)r.Tag).ToArray();
            int eligible = all.Count(x => x.Available && x.Visible);
            Press(dialog, "ClearParts");
            Require(!Find<Button>(dialog,"ConfirmParts").Enabled, "Empty selection allowed.");
            search.Text = query;
            int shown = Findings<PartChoice>(grid).Count(x => x.Available && x.Visible);
            Require(shown > 0 && shown < eligible, "Search must hide at least one eligible occurrence.");
            Require(Find<Button>(dialog,"SelectAllVisibleParts").Text.Trim()=="All Visible Parts",
                "Unexpected visible-parts button label.");
            Press(dialog,"SelectAllVisibleParts");
            Require(Find<Button>(dialog,"ConfirmParts").Enabled, "All Visible Parts did not enable OK.");
            // CAD visibility and search visibility are independent. Reveal the
            // filtered rows to verify every occurrence, including inactive ones.
            search.Clear();
            var instances = PickerInstances(grid);
            Require(instances.Length == all.Length && instances.All(row => {
                var p = (PartChoice)row.Tag;
                return Convert.ToBoolean(row.Cells[0].Value) == (p.Available && p.Visible);
            }), "All Visible Parts missed a visible part or selected a hidden or unavailable part.");
            if (capture) Capture(dialog,"parts-all");
            Console.WriteLine("PASS All Visible Parts: {0} eligible ({1} inactive), {2} filtered out, {3} hidden, {4} unavailable.",
                eligible, all.Count(x=>x.Available && x.Visible && x.NeedsActivation), eligible-shown,
                all.Count(x=>x.Available && !x.Visible), all.Count(x=>!x.Available));
            Press(dialog, "SelectCircuits");
            Require(PickerInstances(grid).All(row => {
                var p = (PartChoice)row.Tag;
                return Convert.ToBoolean(row.Cells[0].Value) == (p.Available && p.Visible && (p.ClampPorts || p.Colors.Length>0));
            }), "Select circuit parts did not restore exactly the detected subset.");
            Press(dialog, "ClearParts");
            Require(!Find<Button>(dialog,"ConfirmParts").Enabled &&
                !PickerInstances(grid).Any(r => Convert.ToBoolean(r.Cells[0].Value)),
                "Clear left a pending selection.");
        }

        static void Choose(Form form, bool confirm)
        {
            var picker = Find<PartPicker>(form, "Part");
            var prior = picker.SelectedNames;
            bool priorMode = picker.AllVisibleSelected;
            WithChecklist(form, dialog => {
                CheckSelectAll(dialog, Expected[0], !confirm);
                if (!confirm) { Press(dialog,"CancelParts"); return; }
                var grid = Find<DataGridView>(dialog,"PartChoices");
                var search = Find<TextBox>(dialog,"SearchParts");
                // Search each occurrence separately. All previous checks
                // must survive filtering, including out-of-view entries.
                foreach (var name in Expected)
                {
                    search.Text = name;
                    var row = grid.Rows.Cast<DataGridViewRow>().Single(r =>
                        String.Equals(((PartChoice)r.Tag).Name, name, StringComparison.OrdinalIgnoreCase));
                    var part = (PartChoice)row.Tag;
                    Require(part.Available && part.Visible, name + " is unavailable or hidden.");
                    Click(grid, row, 1);
                    Require(Convert.ToBoolean(row.Cells[0].Value), name + " was not checked.");
                }
                search.Text = "21922";
                Require(grid.Rows.Cast<DataGridViewRow>().Count(r => Convert.ToBoolean(r.Cells[0].Value)) == 4,
                    "Checklist forgot selections after filtering.");
                Capture(dialog,"parts");
                Press(dialog,"ConfirmParts");
            });
            if (confirm)
                Require(!picker.AllVisibleSelected && picker.SelectedNames.Length == 4 &&
                    !Expected.Except(picker.SelectedNames, StringComparer.OrdinalIgnoreCase).Any(),
                    "Incorrect four-part selection.");
            else Require(priorMode == picker.AllVisibleSelected && prior.SequenceEqual(picker.SelectedNames),
                "Cancelling changed the selection or selection mode.");
        }

        static int FaceCount(System.Collections.Generic.IEnumerable<Surface> members)
        {
            return members.Select(x => Tuple.Create(x.Selection,x.Id)).Distinct().Count();
        }

        static void Click(DataGridView grid, DataGridViewRow row, int column = 0)
        {
            grid.CurrentCell = row.Cells[column];
            row.Selected = true;
            var args = new DataGridViewCellMouseEventArgs(column, row.Index, 4, 4,
                new MouseEventArgs(MouseButtons.Left, 1, 4, 4, 0));
            typeof(DataGridView).GetMethod("OnCellMouseClick", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(grid, new object[] { args });
            Application.DoEvents();
        }

        static void CheckSet(F.HighlightSets sets, int index, int size, Color expected)
        {
            using (var scope = new ComScope())
            {
                var set = (F.HighlightSet)scope.Own(sets.Item(index));
                Require(set.Count == size && set.Color == ColorTranslator.ToWin32(expected),
                    "Wrong highlighted face count or color for " + expected.Name + ".");
            }
        }

        // The assembly options choose work for a future scan. Use the real
        // accessible controls with an offline picker and again after a live
        // circuits-only scan to catch changes to the completed run's tooltip.
        static void CheckExternalOption(CheckerWindow form)
        {
            var lines=Find<CheckBox>(form,"IncludeExternal");
            var hardware=Find<CheckBox>(form,"IncludeHardware");
            string scope=form.TestScope;
            var last=form.TestSnapshot;
            Require(lines.Text=="Include external lines" && lines.AccessibleName==lines.Text &&
                lines.Enabled && lines.TabStop && !lines.Checked && !hardware.Checked &&
                (!form.Visible || lines.Visible),"External lines must start off and be available in Basic View.");
            lines.AccessibilityObject.DoDefaultAction();
            Require(lines.Checked && !hardware.Checked && Status(form).Contains("external lines"),
                "External lines must be selectable without checking seals and plugs.");
            Require(lines.Checked && (!form.Visible || lines.Visible) && form.TestScope==scope && Object.ReferenceEquals(last,form.TestSnapshot),
                "The external option was applied to an earlier run.");
            hardware.AccessibilityObject.DoDefaultAction();
            Require(lines.Checked && hardware.Checked,"Both assembly checks must be selectable together.");
            lines.AccessibilityObject.DoDefaultAction();
            Require(!lines.Checked && hardware.Checked,"Turning off external lines changed the hardware option.");
            hardware.AccessibilityObject.DoDefaultAction();
            Require(!lines.Checked && !hardware.Checked && form.TestScope==scope && Object.ReferenceEquals(last,form.TestSnapshot),
                "A pending checkbox change replaced or relabeled an existing scan.");
        }

        static void CheckSensingOption(CheckerWindow form)
        {
            var input=Find<TextBox>(form,"MaxSensingDiameter");
            var hint=Find<Label>(form,"SensingHint");
            Require(input.Text==.0625.ToString("0.0000") && input.Enabled && input.TabStop &&
                input.AccessibleName.Contains("diameter"),"Missing default air sensing diameter.");
            var click=typeof(Control).GetMethod("OnClick",BindingFlags.Instance|BindingFlags.NonPublic);
            foreach (var invalid in new[]{"","0","-0.010","NaN","Infinity","1,234.5"})
            {
                input.Text=invalid;
                Require(input.BackColor==Color.MistyRose && hint.Text=="Check size",
                    "Invalid sensing diameter did not produce a warning.");
            }
            // Force the same button event on the hidden offline form. Validation
            // must return before the worker or any connection to Solid Edge.
            click.Invoke(Find<Button>(form,"Check"),new object[]{EventArgs.Empty});
            Require(Status(form).Contains("positive inch") &&
                form.TestSnapshot==null,"Invalid sensing diameter did not block the scan.");
            input.Text=" .0395 ";
            Require(input.BackColor==Color.White && hint.Text=="Next run" &&
                Targets.Inches(input.Text,"test")==.0395,"A valid limit lost precision.");
            click.Invoke(Find<Button>(form,"Reset"),new object[]{EventArgs.Empty});
            Require(input.Text==.0625.ToString("0.0000") && hint.Text=="Next run",
                "Restore defaults did not restore the sensing diameter.");
            Console.WriteLine("PASS air sensing diameter validation, next-run guidance and restore defaults.");
        }

        static void CheckHelp(Form form)
        {
            Press(form,"HowTo");
            var help=form.OwnedForms.Single(f=>f.Name=="MacroHelp");
            Require(help.Visible && form.Enabled, "Help should leave the checker available.");
            Press(form,"HowTo");
            Require(form.OwnedForms.Single(f=>f.Name=="MacroHelp")==help,"Duplicate help window.");
            for(int i=0;i<10;i++)
            {
                if (i>0) Press(help,"Next");
                Require(Find<Button>(help,"Topic"+i).ForeColor==Color.White,"Wrong help topic");
                Capture(help,"help-"+i);
            }
            Require(Find<Button>(help,"Topic7").Text.Trim()=="External lines","Missing external line guide.");
            Require(Find<Button>(help,"Topic8").Text.Trim()=="Fitting threads","Missing fitting thread guide.");
            Require(Find<Button>(help,"Topic9").Text.Trim()=="Air sensing","Missing sensing outlet guide.");
            Press(help,"Previous");
            help.Size=help.MinimumSize;
            Application.DoEvents();
            var picture=Find<Button>(help,"Topic8").Parent.Controls.OfType<PictureBox>().Single();
            Require(picture.Visible && picture.AccessibleName=="Fitting threads" && picture.Height>=80,
                "The fitting thread illustration must fit below the help topics even in a small window.");
            Capture(help,"help-threads-minimum");
            Press(help,"Topic0");
            Press(help,"CloseHelp");
            Require(help.IsDisposed && form.Enabled,"Help did not close normally.");
        }

        static void CheckOptionLayout(CheckerWindow form)
        {
            var options=Find<Control>(form,"Options");
            var hardware=Find<CheckBox>(options,"IncludeHardware");
            var lines=Find<CheckBox>(options,"IncludeExternal");
            var exclude=Find<CheckBox>(options,"ExcludeCounterbores");
            Require(options.Visible && hardware.PointToScreen(Point.Empty).Y<lines.PointToScreen(Point.Empty).Y &&
                lines.PointToScreen(Point.Empty).Y<exclude.PointToScreen(Point.Empty).Y &&
                options.PointToScreen(new Point(0,options.Height)).Y<=Find<Button>(form,"CircuitTab").PointToScreen(Point.Empty).Y,
                "The options or circuit tabs are out of order.");
            Require(exclude.Right<=exclude.Parent.ClientSize.Width,"The counterbore option was clipped.");
            var between=Find<TextBox>(options,"Passages").Parent.Controls.OfType<PictureBox>().Single();
            var other=Find<TextBox>(options,"Holes").Parent.Controls.OfType<PictureBox>().Single();
            var tip=Find<TextBox>(options,"MaxSensingDiameter").Parent.Controls.OfType<PictureBox>().Single();
            var seal=hardware.Parent.Controls.OfType<PictureBox>().Single();
            foreach(var picture in new[]{between,other,tip,seal})
                Require(picture.Visible && picture.Width>=picture.Image.Width && picture.Height>=picture.Image.Height &&
                    !String.IsNullOrWhiteSpace(form.TestToolTip(picture)),"An option diagram is clipped or missing its tooltip.");
            Require(between.Image.Width>between.Image.Height && between.Image.Size==other.Image.Size &&
                !Object.ReferenceEquals(between.Image,other.Image),"Parallel and perpendicular holes need distinct diagrams.");
            Require(tip.Image.Size==between.Image.Size && !Object.ReferenceEquals(tip.Image,other.Image),
                "The open sensing orifice needs its own cutaway.");
            foreach(var label in new[]{between,other,tip}.Select(p=>p.Parent.Controls.OfType<Label>().First()))
                Require(label.Width>=label.PreferredWidth,"The bore diagram left too little space for the option label.");
            foreach(var ring in new[]{seal.Image,Find<Button>(form,"HardwareTab").Image}.Cast<Bitmap>())
            {
                // Both tab states and the checkbox should show an open center
                // surrounded by a rounded cord with a visible shading range.
                int x=ring.Width/2;
                var cord=Enumerable.Range(0,ring.Height/2).Select(y=>ring.GetPixel(x,y)).Where(c=>c.A>180).ToArray();
                Require(ring.GetPixel(x,ring.Height/2).A==0 && cord.Length>=3 &&
                    cord.Max(c=>c.GetBrightness())-cord.Min(c=>c.GetBrightness())>.1f,
                    "The O-ring must have a transparent center and a shaded cross section.");
            }
            foreach (var key in new[]{"IncludeHardware","IncludeExternal","ExcludeCounterbores","Passages","Holes",
                "MaxSensingDiameter","Cutoff","HighlightAll","Reset","CircuitTab","HardwareTab","QuickGuide","HowTo"})
            {
                var field=Find<Control>(form,key);
                Require(field.Visible && !String.IsNullOrWhiteSpace(form.TestToolTip(field)),
                    key+" needs to remain visible with its tooltip.");
            }
        }

        static void CheckSectionFrames(CheckerWindow form,bool sealing)
        {
            var file=Find<Control>(form,"FileBar");
            var options=Find<Control>(form,"Options");
            var frame=Find<Control>(form,"ResultsFrame");
            Require(form.Controls.Find("ScanLabel",true).Length==0 &&
                !Find<Control>(form,"MessageBar").Visible && frame.Parent.ClientSize.Height-frame.Bottom<=12,
                "Normal results must fill the space formerly used by the footer on both tabs.");
            foreach(string name in new[]{"LoadParts","ActiveFile","Part","Check"})
                Require(file.Contains(Find<Control>(form,name)),name+" must be in the file bar.");
            foreach(string name in new[]{"CircuitTab","HardwareTab","IssueList"})
                Require(frame.Contains(Find<Control>(form,name)),name+" must be in the results frame.");
            Require(file.Left==options.Left && file.Width==options.Width && file.Bottom<=options.Top &&
                frame.Left==options.Left && frame.Width==options.Width && frame.Top>=options.Bottom,
                "The file bar, options and results frames must stay aligned.");
            using(var image=new Bitmap(file.Width,file.Height))
            {
                file.DrawToBitmap(image,file.ClientRectangle);
                Require(image.GetPixel(0,file.Height/2).ToArgb()==Color.FromArgb(227,195,83).ToArgb() &&
                    image.GetPixel(2,file.Height/2).ToArgb()==Color.FromArgb(255,248,209).ToArgb(),
                    "The file bar lost its gold border or pale yellow fill.");
            }
            // Inspect the rendered controls together. A child tab can cover the
            // line painted by its parent even when the parent draws it correctly.
            using(var image=new Bitmap(frame.Width,frame.Height))
            {
                frame.DrawToBitmap(image,frame.ClientRectangle);
                int w=image.Width,h=image.Height,green=Color.FromArgb(0,128,94).ToArgb();
                // Mirror the sealing view so the selected tab is always on the left.
                Func<int,int,bool> edge=(x,y)=>image.GetPixel(sealing?w-1-x:x,y).ToArgb()==green;
                int tabWidth=Enumerable.Range(0,w).TakeWhile(x=>edge(x,0)).Count();
                int seam=Enumerable.Range(0,h).TakeWhile(y=>!edge(w-1,y)).Count();
                var list=Find<Control>(frame,"IssueList");
                int listTop=frame.PointToClient(list.PointToScreen(Point.Empty)).Y;
                Require(tabWidth>w/3 && tabWidth<2*w/3 && seam>0 && seam<listTop,
                    "The outline must follow the selected tab above the issue list.");
                Require(Enumerable.Range(0,seam).All(y=>edge(tabWidth-1,y)) &&
                    Enumerable.Range(tabWidth,w-tabWidth).All(x=>edge(x,seam)) &&
                    Enumerable.Range(0,h).All(y=>edge(0,y) && (y<seam || edge(w-1,y))) &&
                    Enumerable.Range(0,w).All(x=>edge(x,h-1)),
                    "The green outline must connect the active tab to the entire results list.");
            }
        }

        static void CheckBasicOffline()
        {
            var scan=new CombinedScan { Assembly=true, HardwareChecked=true, Envelope=new Targets(.5,.5),
                Measurements=new System.Collections.Generic.List<Finding>(),
                Integrity=new System.Collections.Generic.List<IntegrityFinding>(),
                VisibleChoices=new System.Collections.Generic.List<PartChoice>() };
            scan.Circuits.Add("Blue");
            // Identical local IDs in two different occurrences exercise the
            // tooltip path, clipboard text and cached filtering in a real grid.
            for(int i=1;i<=2;i++)
            {
                string path=SolidEdgeSource.ChildName("Unit.asm:"+i,"Part stop.par:1");
                var first=new Surface { Selection=path,Feature="Hole_18",Id=35,Color="Blue" };
                var other=new Surface { Selection=path,Feature="Hole_19",Id=48 };
                scan.VisibleChoices.Add(new PartChoice { Name=path,Visible=true,Available=true,Colors=new[]{"Blue"} });
                scan.Measurements.Add(new Finding { First=first,Second=other,FirstFaces=new[]{first},SecondFaces=new[]{other},
                    Circuit="Blue",Other="Other",Status="Review",Gap=.07294 });
            }
            scan.Integrity.Add(new IntegrityFinding { Status="Review",Circuit="Blue",Check="Open end",
                First=scan.Measurements[0].First,Detail="Unclassified opening" });
            scan.Integrity.Add(new IntegrityFinding { Status="Error",Circuit="Blue",Check="O-ring",
                First=scan.Measurements[1].First,Detail="Missing O-ring." });
            using(var form=new CheckerWindow(scan))
            {
                if(Screen.FromPoint(Cursor.Position).WorkingArea.Height>=908)
                    Require(form.ClientSize.Height>=864,"Expected a 20 percent taller default window.");
                form.Show();
                Application.DoEvents();
                CheckOptionLayout(form);
                CheckSectionFrames(form,false);
                var list=Find<DataGridView>(form,"IssueList");
                Require(list.RowCount==2 && Findings<Advice>(list).Length==2,
                    "A new scan must start with two collapsed issue groups in this example.");
                Capture(form,"frame-circuits");
                Press(form,"HardwareTab");
                CheckSectionFrames(form,true);
                Capture(form,"frame-sealing");
                Press(form,"CircuitTab");
                CheckIssueTab(form,scan,0);
                var pairs=list.Rows.Cast<DataGridViewRow>().Where(r=>r.Tag is Finding).ToArray();
                Require(pairs.Length==2 && Find<Button>(form,"CollapseAll").Text.Trim()=="Collapse all",
                    "Expand all lost a repeated occurrence or failed to switch the button.");
                foreach (var row in pairs)
                {
                    var pair=(Finding)row.Tag;
                    foreach(string text in new[]{Convert.ToString(row.Cells[0].Value),row.Cells[0].ToolTipText})
                        Require(text.IndexOf(pair.First.Selection,StringComparison.Ordinal)>=0 &&
                            text.LastIndexOf(pair.Second.Selection,StringComparison.Ordinal)>text.IndexOf(pair.First.Selection,StringComparison.Ordinal) &&
                            text.Contains(pair.First.Caption) && text.Contains(pair.Second.Caption) &&
                            text.Contains(.073.ToString("0.000")+" in"),
                            "Each side of a gap must identify its occurrence and feature, with a three-place gap.");
                }
                // Use a long plate name at both widths to check how much of
                // each occurrence can be read with the heavier result font.
                var plate=new Surface { Selection="MTG PLATE_ALT-CHICK 5FP1550-20-70_18722.par:1", Feature="Hole_56", Id=6294 };
                var other=new Surface { Selection=plate.Selection, Feature="Hole_50", Id=3775 };
                scan.Measurements.Add(new Finding { First=plate, Second=other, FirstFaces=new[]{plate},SecondFaces=new[]{other},
                    Circuit="Red plastic",Other="Other",Status="Review",Gap=.112786512 });
                Press(form,"Reset");
                Capture(form,"options-long-names");
                scan.Measurements.RemoveAt(scan.Measurements.Count-1);
                Press(form,"Reset");
                pairs=list.Rows.Cast<DataGridViewRow>().Where(r=>r.Tag is Finding).ToArray();
                Capture(form,"options-default");
                CheckHelp(form);
                form.Size=form.MinimumSize;
                Application.DoEvents();
                CheckOptionLayout(form);
                CheckSectionFrames(form,false);
                Capture(form,"options-minimum");
                Require(list.Font.Name=="Segoe UI Semibold" && list.Font.SizeInPoints>=11 &&
                    Find<Label>(form,"PairCount").Font.SizeInPoints>=10,"Small labels or thin results text.");
                var bottom=pairs.Last();
                list.CurrentCell=bottom.Cells[0];
                bottom.Selected=true;
                list.FirstDisplayedScrollingRowIndex=0;
                int fullHeight=list.Height;
                form.TestPreviewHint("Gap   0.073 in");
                Application.DoEvents();
                var reset=Find<Button>(form,"RestoreView");
                var bar=Find<Control>(form,"MessageBar");
                Require(!bar.Visible && list.Height==fullHeight && form.TestToolTip(reset).Contains("0.073 in"),
                    "A gap selection must provide details without shrinking the results.");
                var shown=list.GetRowDisplayRectangle(bottom.Index,false);
                Require(shown.Height==bottom.Height && shown.Top>=0 && shown.Bottom<=list.ClientSize.Height,
                    "Selected gap was clipped.");
                form.TestWarning();
                Require(bar.Visible && list.Height<fullHeight,"An actionable warning must still appear.");
                form.TestPreviewHint(null);
                Require(!bar.Visible && list.Height==fullHeight && !form.TestToolTip(reset).Contains("0.073 in"),
                    "A fitting preview must clear the previous hint without adding a selection banner.");
                Press(form,"CollapseAll");
                Require(list.RowCount==2 && Find<Button>(form,"CollapseAll").Text.Trim()=="Expand all",
                    "Collapse all left rows or the wrong action.");
                Find<TextBox>(form,"Holes").Text=".05";
                Require(Findings<Advice>(list).Length==1 && Findings<Advice>(list)[0].Items[0] is IntegrityFinding,
                    "The gap filter also removed unrelated issues.");
                Press(form,"Reset");
                Require(Findings<Finding>(ExpandedList(form)).Length==2 && form.TestSnapshot==scan,
                    "Restore defaults did not reuse the original measurements.");
                Press(form,"HardwareTab");
                CheckIssueTab(form,scan,1);
                CheckOptionLayout(form);
                CheckSectionFrames(form,true);
                Press(form,"CircuitTab");
                CheckSectionFrames(form,false);
                form.Close();
            }
        }

        static void Offline()
        {
            // Host the real modal picker in a plain form. No checker Shown
            // handler runs, so these tests can never start a CAD scan.
            using (var host = new Form { ShowInTaskbar=false })
            {
                var picker = new PartPicker();
                host.Controls.Add(picker);
                var choices = new System.Collections.Generic.List<PartChoice> {
                    new PartChoice { Name="plate-A.par:1", Available=true, Colors=new[] {"Green"} },
                    new PartChoice { Name="plate-A.par:2", Available=true, Colors=new[] {"Hydraulic Amber"} },
                    new PartChoice { Name="actuator.par:1", Available=true, ClampPorts=true },
                    new PartChoice { Name="block-B.par:1", Available=true },
                    new PartChoice { Name="inactive.par:1", Available=true, Visible=true, NeedsActivation=true },
                    new PartChoice { Name="hidden.par:1", Available=true, Visible=false, Colors=new[] {"Blue"} },
                    new PartChoice { Name="missing.par:1", Available=false, Colors=new[] {"Red"} }
                };
                var detected = new[] {"plate-A.par:1","plate-A.par:2","actuator.par:1"};
                var visible = new[] {"plate-A.par:1","plate-A.par:2","actuator.par:1","block-B.par:1","inactive.par:1"};
                picker.LoadChoices(choices);
                Require(picker.AllVisibleSelected && picker.SelectedNames.SequenceEqual(visible) &&
                    picker.Text.StartsWith("All Visible Parts"),
                    "Assembly load must select every eligible visible occurrence, including uncolored and inactive parts.");
                host.Show();
                WithChecklist(host, dialog => {
                    var search = Find<TextBox>(dialog,"SearchParts");
                    var grid = Find<DataGridView>(dialog,"PartChoices");
                    search.Text = "Hydraulic Amber";
                    Require(grid.RowCount==1 && ((PartChoice)grid.Rows[0].Tag).Name==detected[1] &&
                        Convert.ToString(grid.Rows[0].Cells["Colors"].Value).Contains(search.Text),
                        "Custom circuit color is missing from the picker or search.");
                    search.Text="Clamp ports only";
                    Require(grid.RowCount==1 && ((PartChoice)grid.Rows[0].Tag).Name==detected[2] &&
                        Convert.ToBoolean(grid.Rows[0].Cells[0].Value),"A preselected clamp must identify its limited scope.");
                    search.Clear();
                    CheckSelectAll(dialog,"plate-A.par:1",false);
                    Press(dialog,"SelectAllVisibleParts");
                    Press(dialog,"ConfirmParts");
                });
                Require(picker.AllVisibleSelected && picker.SelectedNames.SequenceEqual(visible),
                    "OK did not commit all eligible visible occurrences.");
                WithChecklist(host, dialog => {
                    Press(dialog,"SelectCircuits");
                    Press(dialog,"CancelParts");
                });
                Require(picker.AllVisibleSelected && picker.SelectedNames.SequenceEqual(visible),
                    "Cancel lost the previous All Visible Parts selection.");
                WithChecklist(host, dialog => {
                    Press(dialog,"SelectCircuits");
                    Press(dialog,"ConfirmParts");
                });
                Require(!picker.AllVisibleSelected && picker.SelectedNames.SequenceEqual(detected),
                    "Select circuit parts did not leave bulk mode.");

                // A user can explicitly include hidden geometry. Cancelling a
                // subsequent bulk action must keep that manual selection intact.
                WithChecklist(host, dialog => {
                    Press(dialog,"SelectAllVisibleParts");
                    var grid = Find<DataGridView>(dialog,"PartChoices");
                    Click(grid,grid.Rows.Cast<DataGridViewRow>().Single(r=>((PartChoice)r.Tag).Name=="hidden.par:1"),1);
                    Press(dialog,"ConfirmParts");
                });
                var manual = visible.Concat(new[] {"hidden.par:1"}).ToArray();
                Require(!picker.AllVisibleSelected && picker.SelectedNames.SequenceEqual(manual),
                    "Manual selection of a hidden part must override bulk mode.");
                WithChecklist(host, dialog => {
                    Press(dialog,"SelectAllVisibleParts");
                    Press(dialog,"CancelParts");
                });
                Require(!picker.AllVisibleSelected && picker.SelectedNames.SequenceEqual(manual),
                    "Cancelling the bulk action changed the manual selection.");

                // Even when names coincide, the two modes have different scan
                // semantics. The owner must hear about a mode-only change.
                Action selectVisible = () => WithChecklist(host, dialog => {
                    Press(dialog,"SelectAllVisibleParts");
                    Press(dialog,"ConfirmParts");
                });
                selectVisible();
                int changes=0;
                picker.SelectionChanged += delegate { changes++; };
                picker.SelectNames(visible);
                Require(changes==1 && !picker.AllVisibleSelected && picker.SelectedNames.SequenceEqual(visible),
                    "Explicit selection of identical names did not clear bulk mode.");
                selectVisible();
                Require(changes==2 && picker.AllVisibleSelected, "Bulk mode change was not reported.");
                picker.SelectNames(detected);
                picker.LoadChoices(choices);
                Require(picker.AllVisibleSelected && picker.SelectedNames.SequenceEqual(visible) && changes==3,
                    "Reload must replace the previous subset with All Visible Parts without reporting a manual edit.");
                choices[0].Visible=false;
                choices[4].Visible=true;
                picker.LoadChoices(choices);
                Require(picker.AllVisibleSelected && !picker.SelectedNames.Contains(choices[0].Name) &&
                    picker.SelectedNames.Contains(choices[4].Name), "A visibility change left a stale bulk selection.");
                picker.LoadChoices(choices.Skip(3).Take(1).ToList());
                Require(picker.AllVisibleSelected && picker.SelectedNames.Single()==choices[3].Name,
                    "A one-part assembly still needs the visible occurrence refresh.");
                picker.LoadChoices(new[] { new PartChoice { Name="plate.par", Available=true, Standalone=true } }.ToList());
                Require(!picker.AllVisibleSelected && picker.SelectedNames.Single()=="plate.par" && picker.Text=="plate.par",
                    "A standalone file must retain its filename and single-part mode.");
                var nested=Enumerable.Range(1,3).Select(i=>new PartChoice {
                    Name=SolidEdgeSource.ChildName("Chuck.asm:"+i,"Body.par:1"),
                    Available=true, Visible=i!=3, NeedsActivation=true }).ToList();
                picker.LoadChoices(nested);
                Require(picker.AllVisibleSelected && picker.SelectedNames.SequenceEqual(nested.Take(2).Select(p=>p.Name)),
                    "All Visible Parts merged repeated subassemblies or included a hidden branch.");
                WithChecklist(host,dialog=>{
                    var search=Find<TextBox>(dialog,"SearchParts");
                    var grid=Find<DataGridView>(dialog,"PartChoices");
                    search.Text="Chuck.asm:2";
                    Require(grid.RowCount==1 && ((PartChoice)grid.Rows[0].Tag).Name==nested[1].Name &&
                        grid.Rows[0].Cells[1].FormattedValue.ToString().StartsWith("Body.par:1"),
                        "Parent path search or nested part name display failed.");
                    Press(dialog,"CancelParts");
                });
                using (var dialog = new CircuitColorDialog(new CircuitColorException("No color-coded passage bores were found.")))
                {
                    dialog.Show(host);
                    Capture(dialog,"no-colors");
                    Require(Find<Button>(dialog,"RestoreColors").Text.Trim()=="Reset view","Missing Reset view on the color dialog.");
                    Require(Find<Label>(dialog,"Required").Text==CircuitColorException.Required &&
                        !Find<DataGridView>(dialog,"MissingDrills").Visible &&
                        !Find<Button>(dialog,"RestoreColors").Visible, "A blank model needs the general color instruction.");
                    Press(dialog,"CloseColors");
                }
                CheckOverrideOffline(host);
                CheckGroupedPicker(host,picker);
                host.Close();
            }
            // Do not show the window. Shown would start the Solid Edge worker.
            using (var form = new CheckerWindow(false))
            {
                Require(Find<Button>(form,"RestoreView").Text.Trim()=="Reset view","Missing Reset view on the main form.");
                foreach (var retired in new[]{"ViewToggle","BasicLabel","DetailedLabel","EditLimits",
                    "OverviewGrid","ClearancesGrid","IntegrityGrid","BasicExcludeCounterbores"})
                    Require(form.Controls.Find(retired,true).Length==0,"Unexpected legacy control "+retired);
                var options=Find<Control>(form,"Options");
                foreach (var field in new[]{"IncludeHardware","IncludeExternal","ExcludeCounterbores",
                    "Passages","Holes","MaxSensingDiameter","Cutoff","HighlightAll","Reset"})
                    Require(options.Contains(Find<Control>(form,field)),field+" must be inside the Options frame.");
                Require(Find<CheckBox>(form,"ExcludeCounterbores").Checked,"Missing default counterbore exclusion.");
                var picker = Find<PartPicker>(form, "Part");
                picker.LoadChoices(new System.Collections.Generic.List<PartChoice> {
                    new PartChoice { Name="a", Available=true, Colors=new[] {"Red"} },
                    new PartChoice { Name="b", Available=true, Colors=new[] {"Cyan"} },
                    new PartChoice { Name="c", Available=true },
                    new PartChoice { Name="d", Available=false, Colors=new[] {"Green"} }
                });
                Require(picker.AllVisibleSelected && picker.SelectedNames.SequenceEqual(new[] { "a", "b", "c" }),
                    "Assembly default omitted an available visible part or included an unavailable one.");
                CheckExternalOption(form);
                CheckSensingOption(form);
                picker.SelectNames("C","d","c");
                Require(picker.SelectedNames.SequenceEqual(new[] { "c" }), "Manual selection included an unavailable part.");
                var slider = Find<TrackBar>(form, "Cutoff");
                Require(slider.Minimum == 0 && slider.Maximum == 500 && slider.Value == 250,
                    "Unexpected cutoff limits or initial position.");
                var limits = Targets.Parse(Find<TextBox>(form, "Passages").Text, Find<TextBox>(form, "Holes").Text);
                Require(limits.Passages == .25 && limits.Holes == .25, "Unexpected clearance defaults.");
                foreach (string name in new[] { "CircuitTab", "HardwareTab", "QuickGuide", "HowTo", "Reset" })
                    Require(Find<Button>(form, name) != null, "Missing " + name);
                foreach (string key in new[] { "gap", "plug", "seal", "trace" })
                using (var sketch = GraphicsKit.Sketch(key, 205, 96))
                {
                    var colors = new System.Collections.Generic.HashSet<int>();
                    for (int y = 0; y < sketch.Height; y += 2)
                        for (int x = 0; x < sketch.Width; x += 2)
                            colors.Add(sketch.GetPixel(x,y).ToArgb());
                    Require(colors.Count > 3, "Empty guide diagram for " + key);
                }
            }
            CheckBasicOffline();
            Console.WriteLine("PASS independent options, default and minimum sizes, tooltips, both gap components, grouping and guides without CAD.");
        }

        static void CheckBulk(Form form, DataGridView grid, F.HighlightSets sets, int before, Camera start, F.View view)
        {
            var slider = Find<TrackBar>(form, "Cutoff");
            var restore = Find<Button>(form, "RestoreView");
            var original = Findings<Finding>(ExpandedList(form));
            var scan=((CheckerWindow)form).TestSnapshot;
            var tabsTop=Find<Button>(form,"CircuitTab").PointToScreen(Point.Empty).Y;
            var input=Find<TextBox>(form,"Passages");
            var other=Find<TextBox>(form,"Holes");
            Require(slider.Enabled && slider.Value == 250, "Missing .250 slider.");
            Press(form, "HighlightAll");
            foreach (int cutoff in new[] { 250, 125 })
            {
                // Move the actual slider and let the form's timer coalesce
                // changes. Never invoke a private scan or highlight method.
                var expected = original.Where(x => (x.Gap ?? x.LowerBound) < cutoff / 1000.0).ToArray();
                slider.Value = cutoff;
                var clock = Stopwatch.StartNew();
                while (true)
                {
                    Application.DoEvents();
                    var rows = Findings<Finding>(grid);
                    if (restore.Enabled && sets.Count==before+1 && rows.Length == expected.Length &&
                        rows.All(r => (r.Gap ?? r.LowerBound) < cutoff / 1000.0 && r.Target == cutoff / 1000.0)) break;
                    if (clock.Elapsed.TotalSeconds > 90)
                        throw new TimeoutException("Bulk preview stalled. " + Find<Label>(form,"Status").Text);
                    System.Threading.Thread.Sleep(20);
                }
                Require(sets.Count == before + 1 && start.Matches(new Camera(view)), "Bulk preview moved camera or leaked sets.");
                Require(Find<Button>(form,"CircuitTab").PointToScreen(Point.Empty).Y==tabsTop &&
                    (scan.AllowedUncoloredDrills.HasValue || !Find<Control>(form,"MessageBar").Visible) &&
                    ((CheckerWindow)form).TestSnapshot==scan &&
                    Targets.Inches(input.Text,"passages")==.25 && Targets.Inches(other.Text,"holes")==.25,
                    "Slider moved the tabs, added a message, changed configured targets or restarted the scan.");
                var faces = expected.Where(x => x.Gap.HasValue).SelectMany(x => x.FirstFaces.Concat(x.SecondFaces));
                CheckSet(sets, before + 1, FaceCount(faces), Color.Magenta);
            }
            Press(form, "RestoreView");
            var restored=Findings<Finding>(ExpandedList(form));
            Require(sets.Count == before && restored.Length == original.Length && start.Matches(new Camera(view)) &&
                restored.All(x=>x.Target==.25 && original.Any(y=>CheckerWindow.SameFinding(x,y))),
                "Slider did not restore the configured limits or camera.");
        }

        static string[] ComponentStates(A.AssemblyDocument document)
        {
            using (var scope = new ComScope())
            {
                var parts = (A.Occurrences)scope.Own(document.Occurrences);
                return Enumerable.Range(1,parts.Count).Select(i => {
                    using (var item=new ComScope())
                    {
                        var part=(A.Occurrence)item.Own(parts.Item(i));
                        return part.OccurrenceID+"/"+part.Activate+"/"+part.Visible;
                    }
                }).OrderBy(s=>s).ToArray();
            }
        }

        // The test assembly has a plain tie bar with an overall green body
        // finish. A material finish must not turn its holes into a circuit.
        public static void Activation()
        {
            using (new OleMessageFilter())
            using (var scope = new ComScope())
            {
                var app = (F.Application)scope.Own(Marshal.GetActiveObject("SolidEdge.Application"));
                var doc = (object)scope.Own((object)app.ActiveDocument) as A.AssemblyDocument;
                Require(doc!=null && doc.Name=="Assembly 21922.asm","Activate Assembly 21922.asm first.");
                var parts=(A.Occurrences)scope.Own(doc.Occurrences);
                var tie=(A.Occurrence)scope.Own(parts.Item("tie bar 21922.par:5"));
                Require(tie.Visible && !tie.Activate,"The test needs a visible, inactive tie bar.");
                var initial=ComponentStates(doc);
                var selected=new[]{tie.Name};
                bool reading=false;
                try
                {
                    CombinedScan.Read(selected,new Targets(),()=>reading,p=>{
                        if (p.Stage==ScanStage.Features || p.Stage==ScanStage.Faces)
                        {
                            Require(tie.Activate && tie.Visible,"The tie bar was not active during the geometry read.");
                            reading=true;
                        }
                    });
                    throw new Exception("Cancellation was ignored.");
                }
                catch (OperationCanceledException)
                {
                    Require(reading && initial.SequenceEqual(ComponentStates(doc)),
                        "Cancelling failed to restore the starting component states.");
                }
                try
                {
                    CombinedScan.Read(selected,new Targets(),()=>false,null);
                    throw new Exception("A green body finish was counted as a colored passage.");
                }
                catch (CircuitColorException error)
                {
                    Require(error.Missing.Length==0 && initial.SequenceEqual(ComponentStates(doc)),
                        "An uncolored part must give the general color warning and restore activation.");
                }
                Console.WriteLine("PASS inactive 21922 tie bar, cancellation, uncolored body and restoration.");
            }
        }

        // Exercise the same full scan and tabs that the operator uses.
        // Expanding a heading does not zoom or disturb an existing CAD view.
        internal static CombinedScan CheckAssemblyWindow(string number, Action<Surface[]> verifyDrills, Action<Form,CombinedScan> inspect=null,
            bool includeExternal=false)
        {
            using (var form=new CheckerWindow(false,true))
            {
                form.Show();
                try
                {
                    WaitForWork(form);
                    Require(Find<PartPicker>(form,"Part").AllVisibleSelected,"Assembly must start in All Visible Parts.");
                    CheckOptionLayout(form);
                    if (includeExternal) Find<CheckBox>(form,"IncludeExternal").Checked=true;
                    RunChecks(form,number+"-drills",null,true,verifyDrills);
                    var scan=form.TestSnapshot;
                    var list=Find<DataGridView>(form,"IssueList");
                    Require(scan!=null && list.Visible && list.RowCount>0,"Expected Basic View with results. "+Status(form));
                    Click(list,list.Rows[0]);
                    var count=list.RowCount;
                    Capture(form,number+"-basic");
                    Press(form,"HardwareTab");
                    CheckIssueTab(form,scan,1);
                    Capture(form,number+"-hardware");
                    Press(form,"CircuitTab");
                    Press(form,"QuickGuide");
                    Require(!list.Visible && Find<Control>(form,"Options").Visible && Find<Button>(form,"QuickGuide").Text.Trim()=="Back",
                        "Quick guide did not preserve the options above the results.");
                    Capture(form,number+"-quick");
                    Press(form,"QuickGuide");
                    Require(list.Visible && list.RowCount==count && count>1 && !(list.Rows[1].Tag is Advice) &&
                        Object.ReferenceEquals(scan,form.TestSnapshot),"Changing tabs lost the expanded group or repeated the scan.");
                    CheckHelp(form);
                    var diameter=Find<TextBox>(form,"MaxSensingDiameter");
                    diameter.Text=".03125";
                    Require(Find<Label>(form,"SensingHint").Text=="Run again" &&
                        form.TestSnapshot==scan && scan.MaxSensingDiameter==.0625,
                        "Editing a future sensing limit changed the completed results.");
                    diameter.Text=".0625";
                    Require(Find<Label>(form,"SensingHint").Text=="Next run" && form.TestSnapshot==scan,
                        "Returning to the original diameter left a stale pending setting.");
                    if (inspect!=null) inspect(form,scan);
                    return scan;
                }
                finally { form.Close(); }
            }
        }

        public static void PlugWindow()
        {
            using (new OleMessageFilter())
            using (var scope = new ComScope())
            {
                var app = (F.Application)scope.Own(Marshal.GetActiveObject("SolidEdge.Application"));
                var doc = (object)scope.Own((object)app.ActiveDocument) as A.AssemblyDocument;
                Require(doc!=null && doc.Name=="Circuit Checker Test Assembly.asm","Activate the plug specimen first.");
                var sets = (F.HighlightSets)scope.Own(doc.HighlightSets);
                var window = (F.Window)scope.Own((object)app.ActiveWindow);
                var view = (F.View)scope.Own(window.View);
                var start = new Camera(view);
                int before = sets.Count;
                using (var form = new CheckerWindow(false))
                {
                    form.Show();
                    try
                    {
                        WaitForWork(form);
                        var hardware=Find<CheckBox>(form,"IncludeHardware");
                        var hardwareTab=Find<Button>(form,"HardwareTab");
                        Require(Find<PartPicker>(form,"Part").AllVisibleSelected &&
                            !hardware.Checked && Find<Control>(form,"Options").Visible,
                            "New assembly window must start in Basic View with All Visible Parts and hardware deferred.");
                        Capture(form,"start");
                        CheckHelp(form);
                        Require(RunChecks(form,"plug-colors")==null,"Unexpected color warning.");
                        Capture(form,"circuits-only");
                        Require(hardwareTab.Text.Contains("Not checked") && form.TestScope.Contains("Run 1"),"Incorrect scan scope.");
                        CheckExternalOption(form);
                        var list=Find<DataGridView>(form,"IssueList");
                        Require(list.Visible && Find<CheckBox>(form,"ExcludeCounterbores").Checked,"Default exclusion not available.");
                        var dead=(Advice)list.Rows[0].Tag;
                        Console.WriteLine("Circuit stage: "+dead.Title);
                        Require(dead.Items.Length==14 && dead.Items.Cast<IntegrityFinding>().All(x=>x.DeadEnd),
                            "Circuit checks must retain dead-end detection.");
                        // All Visible Parts can also show a component review
                        // for the imported plug during the early scan.
                        int collapsed=list.RowCount;
                        Click(list,list.Rows[0]);
                        Require(list.RowCount==collapsed+14 && list.Rows[2].Tag==dead.Items[1] && sets.Count==before &&
                            start.Matches(new Camera(view)),"Expansion must list all 14 locations without changing the view.");
                        Click(list,list.Rows[2]);
                        Require(sets.Count==before+1 && !start.Matches(new Camera(view)),"Missing guided trace.");
                        var inspected=new Camera(view);
                        Capture(form,"basic-inspect");
                        Press(form,"QuickGuide");
                        Press(form,"QuickGuide");
                        Require(list.SelectedRows.Count==1 && list.SelectedRows[0].Tag==dead.Items[1] &&
                            Findings<IntegrityFinding>(list).All(x=>Advice.TabFor(x)==0) && form.TestScope.Contains("Run 1") &&
                            sets.Count==before+1 && inspected.Matches(new Camera(view)),"Quick guide changed the selection, camera or scan.");
                        Click(list,list.Rows[1]);
                        Press(form,"RestoreView");
                        Require(sets.Count==before && start.Matches(new Camera(view)),"Guided inspection failed to restore.");
                        Click(list,list.Rows[0]);
                        Require(list.RowCount==collapsed && list.Rows[0].Tag is Advice,"A second click should collapse the issue.");
                        Press(form,"HardwareTab");
                        hardware.Checked=true;
                        Require(hardwareTab.Text.Contains("Not checked") && form.TestScope.Contains("Run 1"),"Checkbox rewrote earlier results.");
                        hardware.Checked=false;
                        Capture(form,"hardware-deferred");
                        Press(form,"RunFull");
                        WaitForWork(form,true);
                        Require(hardware.Checked && !hardwareTab.Text.Contains("Not checked") && form.TestScope.Contains("Run 2"),"Missing full scan.");
                        Capture(form,"hardware-full");
                        var mates=(Advice)list.Rows[0].Tag;
                        Require(mates.Items.Length==3 && mates.Items.Cast<IntegrityFinding>().All(x=>x.MissingMate),
                            "Three face seals must have missing mates.");
                        Click(list,list.Rows[0]);
                        Click(list,list.Rows[4]);
                        Require(list.RowCount==6 && list.Rows[1].Tag==mates.Items[0] && list.Rows[5].Tag is IntegrityFinding &&
                            Find<CheckBox>(form,"ExcludeCounterbores").Visible,"Could not expand multiple hardware groups.");
                        Capture(form,"hardware-expanded");
                        Press(form,"CollapseAll");
                        Require(list.RowCount==2,"Collapse all left an expanded group.");
                        Click(list,list.Rows[0]);
                        Click(list,list.Rows[1]);
                        Require(list.SelectedRows.Count==1 && list.SelectedRows[0].Tag==mates.Items[0] &&
                            Findings<IntegrityFinding>(list).All(x=>Advice.TabFor(x)==1),"Hardware tab leaked other results.");
                        Press(form,"RestoreView");
                        Require(form.TestSnapshot.Integrity.Count(x=>CombinedScan.IsPlug(x) && x.Status=="Matched")==16,
                            "Full check should recognize all 16 installed plugs.");
                        foreach (bool trace in new[] {true,false})
                        {
                            Press(form,trace ? "CircuitTab" : "HardwareTab");
                            CheckIssueTab(form,form.TestSnapshot,trace ? 0 : 1);
                            var rows=Findings<IntegrityFinding>(list).Where(r=>trace ? r.DeadEnd : r.MissingMate).ToArray();
                            Require(rows.Length==(trace ? 14 : 3) && rows.All(r=>r.Status=="Error"),
                                "Incorrect dead end or missing mate count in the expanded list.");
                            var affected=list.Rows.Cast<DataGridViewRow>().Where(r=>rows.Contains(r.Tag as IntegrityFinding)).ToArray();
                            Require(affected.All(row=>Convert.ToString(row.Cells[0].Value).Contains(((IntegrityFinding)row.Tag).First.Caption)),
                                "Row is missing its feature and face ID.");
                            Click(list,affected[0]);
                            Require(sets.Count==before+1 && !start.Matches(new Camera(view)),
                                "Click did not zoom. "+Status(form));
                            CheckSet(sets,before+1,FaceCount(rows[0].Members),trace ? Color.Yellow : Color.Cyan);
                            Capture(form,trace ? "plug-dead-ends" : "plug-missing-mates");
                            Press(form,"RestoreView");
                            Require(sets.Count==before && start.Matches(new Camera(view)),"Failed to restore the view.");
                        }
                    }
                    finally { form.Close(); }
                }
                Require(sets.Count==before && start.Matches(new Camera(view)),"Preview remained after close.");
                Console.WriteLine("PASS 14 dead ends, three missing mates, both tabs, zoom, highlight colors and view restoration.");
            }
        }

        public static void Run(bool live, bool allParts, bool allowUncolored=false)
        {
            if (!live) { Offline(); return; }
            using (new OleMessageFilter())
            using (var scope = new ComScope())
            {
                var app = (F.Application)scope.Own(Marshal.GetActiveObject("SolidEdge.Application"));
                var doc = (object)scope.Own((object)app.ActiveDocument) as A.AssemblyDocument;
                Require(doc != null && String.Equals(doc.Name, "Assembly 21922.asm", StringComparison.OrdinalIgnoreCase), "Activate Assembly 21922.asm first.");
                var sets = (F.HighlightSets)scope.Own(doc.HighlightSets);
                var window = (F.Window)scope.Own((object)app.ActiveWindow);
                var view = (F.View)scope.Own(window.View);
                int before = sets.Count;
                var start = new Camera(view);
                bool manifoldsOnly=false;
                var initialStates = ComponentStates(doc);
                using (var form = new CheckerWindow(false))
                {
                    form.Show();
                    try
                    {
                        WaitForWork(form);
                        Find<CheckBox>(form,"IncludeHardware").Checked=true;
                        var picker=Find<PartPicker>(form,"Part");
                        Require(picker.AllVisibleSelected,"Assembly did not default to All Visible Parts.");
                        Choose(form,false);
                        Choose(form,true);
                        var selectedParts=Expected;
                        if(allowUncolored)
                        {
                            // The same selection should form the same paths
                            // before any installed hardware is evaluated.
                            Find<CheckBox>(form,"IncludeHardware").Checked=false;
                            var warningRows=RunChecks(form,"early-colors",null,true);
                            Require(warningRows!=null && form.TestSnapshot!=null && initialStates.SequenceEqual(ComponentStates(doc)),
                                "Missing early circuit paths or changed activation.");
                            Require(!form.TestSnapshot.HardwareChecked &&
                                Find<Button>(form,"HardwareTab").AccessibleName.Contains("Not checked"),"Early check counted hardware.");
                            var early=form.TestSnapshot.Integrity;
                            Require(early.Count(x=>x.Check=="Trace")==11 && early.Count(x=>x.Check=="Connection" && x.Status=="Matched")==45 &&
                                early.All(x=>Advice.TabFor(x)==0 && !x.DeadEnd) &&
                                early.Count(x=>x.Check=="Trace" && x.Members.Select(f=>f.Selection).Distinct().Count()==4)==3,
                                "Incorrect early joints, multi-part paths or unexpected hardware findings.");
                            CheckIssueTab(form,form.TestSnapshot,0);
                            Capture(form,"circuits-21922");
                            Find<CheckBox>(form,"IncludeHardware").Checked=true;
                            Console.WriteLine("PASS early 21922 scan: 11 paths, 45 joints, no dead ends or hardware findings.");
                        }
                        if (allParts)
                        {
                            WithChecklist(form, dialog => {
                                selectedParts=PickerInstances(Find<DataGridView>(dialog,"PartChoices")).Select(r=>(PartChoice)r.Tag)
                                    .Where(x=>x.Available && x.Visible).Select(x=>x.Name).ToArray();
                                Press(dialog,"SelectAllVisibleParts");
                                Press(dialog,"ConfirmParts");
                            });
                            var chosen=picker.SelectedNames;
                            Require(picker.AllVisibleSelected && chosen.Length==selectedParts.Length &&
                                !selectedParts.Except(chosen).Any() && !Expected.Except(chosen,StringComparer.OrdinalIgnoreCase).Any(),
                                "All Visible Parts did not commit exactly the visible available parts.");
                            // The grouped display order can differ from the
                            // stable original order used by the scan.
                            selectedParts=chosen;
                        }
                        var elapsed=Stopwatch.StartNew();
                        var missing=RunChecks(form,allParts?"missing-drills-all":"missing-drills",
                            (dialog,drills)=>CheckDrillPreview(dialog,drills,sets,before,start,view),allowUncolored);
                        Console.WriteLine("Checked {0} selected parts in {1:0.0} s.", selectedParts.Length,elapsed.Elapsed.TotalSeconds);
                        Require(initialStates.SequenceEqual(ComponentStates(doc)),"Scan changed component visibility or activation.");
                        if (allParts) Require(picker.AllVisibleSelected && picker.SelectedNames.SequenceEqual(selectedParts),
                            "Scan lost the visible selection.");
                        if (allowUncolored)
                            Require(missing!=null && !picker.AllVisibleSelected && picker.SelectedNames.Length==Expected.Length &&
                                !Expected.Except(picker.SelectedNames,StringComparer.OrdinalIgnoreCase).Any(),
                                "The confirmation test must resume the original four-part scan.");
                        manifoldsOnly=missing!=null && !allowUncolored;
                        if (manifoldsOnly)
                        {
                            CheckMissing(form,missing,allParts);
                            Require(sets.Count==before && start.Matches(new Camera(view)),
                                "Color warning left highlights or changed the view.");
                            // Remove the unpainted base plate without modifying
                            // it. Retry in the same window to test recovery.
                            selectedParts=Expected.Skip(1).ToArray();
                            picker.SelectNames(selectedParts);
                            Require(!picker.AllVisibleSelected && picker.SelectedNames.Length==selectedParts.Length &&
                                !selectedParts.Except(picker.SelectedNames,StringComparer.OrdinalIgnoreCase).Any(),
                                "Failed to select the painted manifolds.");
                            Require(RunChecks(form,"missing-drills-manifolds")==null,
                                "The three painted manifolds unexpectedly triggered another circuit color warning.");
                            Console.WriteLine("Retried on the three painted manifolds without the base plate.");
                        }
                        bool fourParts=!allParts && !manifoldsOnly;
                        var scan=form.TestSnapshot;
                        Require(scan!=null && scan.HardwareChecked,"Missing full check. "+Status(form));
                        Require(sets.Count == before && start.Matches(new Camera(view)), "Scan changed the current preview.");
                        var warning=Find<Label>(form,"ColorWarning");
                        Require(warning.Visible==allowUncolored && (!allowUncolored ||
                            warning.Text=="Uncolored drills allowed   /   "+missing.Length),
                            "The override indicator does not match this scan.");
                        var all=scan.Integrity;
                        var routes=all.Where(r=>r.Check=="Trace").ToArray();
                        int total=routes.Length;
                        if (allowUncolored)
                        {
                            // The finding and warning should reference the same
                            // detached faces. Matching IDs alone would also pass
                            // after discarding the model and reading it again.
                            var resumed=routes.SelectMany(r=>r.Members)
                                .Where(f=>missing.Any(m=>m.Selection==f.Selection && m.Id==f.Id)).Distinct().ToArray();
                            Require(resumed.Length>0 && resumed.All(f=>missing.Any(m=>Object.ReferenceEquals(f,m))),
                                "The resumed traces did not retain the warned drill faces from the original scan.");
                            Require(!Status(form).Contains(CircuitColorException.Required) &&
                                !Application.OpenForms.Cast<Form>().Any(f=>f.Visible &&
                                    (f.Name=="CircuitColorDialog" || f.Name=="ConfirmUncolored")),
                                "A completed check left a blocking color warning.");
                            Console.WriteLine("PASS resumed four-part scan retained {0} original drill faces.",resumed.Length);
                        }
                        var path = routes.Where(x => x.Check=="Trace" && x.Members.Length>0)
                            .OrderByDescending(x => x.Members.Select(m => m.Selection).Distinct().Count())
                            .ThenBy(x => x.Members.Length).FirstOrDefault();
                        Require(path!=null,"Missing circuit trace.");
                        if (!manifoldsOnly)
                            Require(path.Members.Select(m=>m.Selection).Distinct().Count()>1,"No trace spans multiple selected parts.");
                        else
                            Require(routes.SelectMany(t=>t.Members).All(f=>selectedParts.Contains(f.Selection,StringComparer.OrdinalIgnoreCase)),
                                "Manifold retry retained a trace from the previous selection.");
                        Require(scan.Locations.Count==selectedParts.Length &&
                            !selectedParts.Except(scan.Locations.Keys,StringComparer.OrdinalIgnoreCase).Any(),
                            "The scan does not match the selected occurrences.");
                        Capture(form,"21922-groups");
                        CheckHelp(form);
                        Press(form,"QuickGuide");
                        Capture(form,"guide");
                        Press(form,"QuickGuide");

                        Press(form,"HardwareTab");
                        CheckIssueTab(form,scan,1);
                        Press(form,"CircuitTab");
                        CheckIssueTab(form,scan,0);
                        var grid = Find<DataGridView>(form,"IssueList");
                        var restore = Find<Button>(form,"RestoreView");
                        Require(form.TestSnapshot==scan,"Tab changes unexpectedly reran the checks.");
                        int connections = all.Count(x => x.Check=="Connection");
                        int blocks = all.Count(x => x.Check=="Block-off");
                        // Inactive occurrences can reveal more colors when opened.
                        // Only the controlled four-part scan has fixed totals.
                        if (fourParts)
                        {
                            Require(connections == 45 && blocks == 4 && total == 11, "Unexpected 21922 paths, connections or stops.");
                            Require(routes.Count(t => t.Members.Select(m => m.Selection).Distinct().Count()==4)==3 &&
                                routes.Count(t => t.Circuit=="Green")==8, "21922 branches were merged or split.");
                            Require(all.Count(x=>x.Check=="O-ring" && x.Status=="Matched" && x.Against!=null)==49 &&
                                all.Count(x=>x.Check=="O-ring" && x.Status=="Matched")==65 &&
                                all.Count(x=>CombinedScan.IsPlug(x) && x.Status=="Matched")==94 &&
                                all.Count(x=>x.Check=="Fitting" && x.Status=="Matched")==19,
                                "Check interface rings, external seals, plugs and fittings in 21922.");
                        }
                        foreach (var g in all.GroupBy(x => x.Status+" "+x.Check))
                            Console.WriteLine("{0}  {1}",g.Key,g.Count());
                        Console.WriteLine("21922: {0} paths, {1} connections, {2} block-offs.", total,connections,blocks);
                        var colors=Findings<IntegrityFinding>(grid).Where(x=>x.Check=="Color" ||
                            (x.Check=="Trace" && x.Circuit.Contains(" + "))).ToArray();
                        if (fourParts) Require(colors.Length==4 && colors.All(x=>x.Check=="Color" && x.Against!=null),
                            "Expected three copied baseplate colors and a split RH manifold wall.");
                        Require(colors.Count(x=>x.Check=="Color")==all.Count(x=>x.Check=="Color"),
                            "The list dropped color findings.");
                        var conflict=colors.FirstOrDefault(x=>x.Check=="Color" && x.First!=null && x.Against!=null &&
                            Expected.Contains(x.First.Selection,StringComparer.OrdinalIgnoreCase));
                        if (fourParts || conflict!=null)
                        {
                            Require(conflict!=null, "Missing paired color conflict on the four circuit parts.");
                            Click(grid,grid.Rows.Cast<DataGridViewRow>().First(r=>r.Tag==conflict));
                            Require(sets.Count==before+2,"Color issue must highlight both sides.");
                            Press(form,"RestoreView");
                        }
                        var joint = all.FirstOrDefault(x => x.Check=="Connection" && x.Against!=null &&
                            x.First.Selection!=x.Against.Selection);
                        if (!manifoldsOnly || joint!=null)
                        {
                            Require(joint!=null,"Missing paired connection.");
                            Require(scan.Locations.ContainsKey(joint.First.Selection) && scan.Locations.ContainsKey(joint.Against.Selection),
                                "Missing location for one side of the joint.");
                            form.PreviewForTest(joint);
                            Require(restore.Enabled && sets.Count==before+2 && !start.Matches(new Camera(view)),
                                "Connection preview failed. "+Status(form));
                            CheckSet(sets,before+1,1,Color.Cyan);
                            CheckSet(sets,before+2,1,Color.Magenta);
                            Press(form,"RestoreView");
                            Require(sets.Count==before && start.Matches(new Camera(view)), "Connection restore failed.");
                        }
                        Capture(form,"integrity");

                        // Select a particular trace, even if more than one
                        // disconnected group shares the same paint color.
                        if (CombinedScan.Issue(path))
                        {
                            Click(grid,grid.Rows.Cast<DataGridViewRow>().Single(r=>r.Tag==path));
                            Press(form,"TraceIssue");
                        }
                        else form.PreviewForTest(path);
                        Require(restore.Enabled && sets.Count==before+1,"Circuit trace failed. "+Status(form));
                        CheckSet(sets,before+1,FaceCount(path.Members),Color.Yellow);
                        Console.WriteLine("Trace {0} spans {1} parts, {2} faces.", path.Circuit,
                            path.Members.Select(x=>x.Selection).Distinct().Count(), FaceCount(path.Members));
                        Capture(form,"trace");
                        Press(form,"RestoreView");
                        Require(sets.Count==before && start.Matches(new Camera(view)), "Trace restore failed.");

                        var gaps=ExpandedList(form);
                        var defaultRows = Findings<Finding>(gaps);
                        Require((manifoldsOnly || defaultRows.Length>0) &&
                            defaultRows.Length==scan.At(new Targets()).Configured().Count &&
                            defaultRows.All(x => x.First.Selection==x.Second.Selection),
                            "No results or a clearance measured across different parts.");
                        Console.WriteLine("21922 default clearance pairs: " + defaultRows.Length);
                        var exclusion=Find<CheckBox>(form,"ExcludeCounterbores");
                        Require(exclusion.Checked && Advice.GapFormat=="0.000",
                            "Clearance display or default exclusion is incorrect.");
                        if (fourParts)
                        {
                            Require(defaultRows.All(x=>x.Gap.HasValue) &&
                                !defaultRows.Any(x=>x.Gap>0 && Math.Abs(x.Gap.Value-.012)<.00001) &&
                                !ClearanceResults.Members(defaultRows).Any(f=>f.Diameter(.838) || f.Diameter(.4475)),
                                "A spotface or entrance land still participates in the 21922 clearance scan.");
                            Require(defaultRows.Count(x=>x.Status=="Contact")==5,
                                "Preserve all five pre-existing contacts on the actual drilled faces.");
                            var run=form.TestScope;
                            var drill=defaultRows.FirstOrDefault(r=>r.First.Id==24797 && r.Second.Id==3882);
                            Console.WriteLine("21922 nearest after exclusion: "+String.Join(", ",defaultRows
                                .Where(r=>r.Second.Id==3882).Select(r=>r.First.Caption+" = "+r.Gap)));
                            Require(drill!=null && drill.Gap.HasValue && !ClearanceResults.Members(defaultRows)
                                .Any(x=>x.Id==24789 && x.Selection==Expected[0]),"Missing the underlying drill at face seal 24789.");
                            exclusion.Checked=false;
                            var included=Findings<Finding>(ExpandedList(form));
                            Capture(form,"including-counterbores");
                            Console.WriteLine("21922 included: "+included.Length+" pairs. SAE at .012: "+
                                included.Count(r=>r.Gap>0 && Math.Abs(r.Gap.Value-.012)<.00001));
                            Require(!exclusion.Checked && included.Any(r=>r.First.Id==24789 && r.Second.Id==3882 &&
                                Math.Abs(r.Gap.Value-.095)<.00001) && included.Any(r=>r.Gap>0 && Math.Abs(r.Gap.Value-.012)<.00001),
                                "Did not restore both face seals and SAE entrances when unchecked.");
                            Console.WriteLine("PASS 21922 counterbore switch: {0} included, {1} excluded. .095 seal gap now {2:0.000} in at the drill.",
                                included.Length,defaultRows.Length,drill.Gap);
                            exclusion.Checked=true;
                            Require(exclusion.Checked && Findings<Finding>(ExpandedList(form)).Length==defaultRows.Length &&
                                run==form.TestScope && form.TestSnapshot==scan,
                                "Restoring exclusion lost the clearance set or ran another scan.");
                        }
                        foreach (var gap in defaultRows.Take(12))
                            Console.WriteLine("{0:0.00000} in {1} {2} / {3}",gap.Gap,gap.First.Selection,gap.First.Caption,gap.Second.Caption);
                        var review = gaps.Rows.Cast<DataGridViewRow>().FirstOrDefault(r=>r.Visible && r.Tag is Finding && ((Finding)r.Tag).Gap>0 &&
                            Expected.Contains(((Finding)r.Tag).First.Selection,StringComparer.OrdinalIgnoreCase));
                        if(fourParts) review=gaps.Rows.Cast<DataGridViewRow>().First(r=>r.Tag is Finding &&
                            ((Finding)r.Tag).First.Id==24797 && ((Finding)r.Tag).Second.Id==3882);
                        Require(review!=null || manifoldsOnly,"Missing a measurable clearance on a circuit part.");
                        if (review!=null)
                        {
                            var pair = (Finding)review.Tag;
                            Click(gaps, review);
                            Require(restore.Enabled && sets.Count==before+2 && !start.Matches(new Camera(view)),
                                "Clearance preview failed. "+Status(form));
                            CheckSet(sets,before+1,FaceCount(pair.FirstFaces),Color.Cyan);
                            CheckSet(sets,before+2,FaceCount(pair.SecondFaces),Color.Magenta);
                            Capture(form,"clearances");
                            var gapCamera=new Camera(view);
                            Require(gaps.SelectedRows.Count==1 && CheckerWindow.SameFinding(gaps.SelectedRows[0].Tag,pair) &&
                                Convert.ToString(gaps.SelectedRows[0].Cells[0].Value).Contains(pair.Gap.Value.ToString("0.000")+" in"),
                                "Selected clearance lost its gap or display precision.");
                            Press(form,"CollapseAll");
                            Capture(form,"basic-21922");
                            ExpandedList(form);
                            Require(gaps.SelectedRows.Count==1 && CheckerWindow.SameFinding(gaps.SelectedRows[0].Tag,pair) &&
                                sets.Count==before+2 && gapCamera.Matches(new Camera(view)),
                                "Expanding the groups lost the selected gap or changed the CAD view.");
                            Press(form,"RestoreView");
                            Require(sets.Count==before && start.Matches(new Camera(view)), "Clearance restore failed.");
                            CheckBulk(form,gaps,sets,before,start,view);
                            if(fourParts)
                            {
                                var slider=Find<TrackBar>(form,"Cutoff");
                                if (slider.Value==125) Press(form,"HighlightAll");
                                else slider.Value=125;
                                exclusion.Checked=false;
                                Require(Findings<Finding>(gaps).Any(x=>x.First.Id==24789 && x.Second.Id==3882) &&
                                    sets.Count==before+1,"The active slider lost the newly included recess.");
                                exclusion.Checked=true;
                                Require(!Findings<Finding>(gaps).Any(x=>x.First.Id==24789 && x.Second.Id==3882) &&
                                    sets.Count==before+1,"The active slider retained an excluded recess.");
                                Press(form,"RestoreView");
                            }
                        }
                        else Capture(form,"clearances");
                        var limit=Find<TextBox>(form,"Passages");
                        limit.Text=".125";
                        Require(Findings<Finding>(ExpandedList(form)).Length==defaultRows.Count(x=>x.Other=="Other" || (x.Gap ?? x.LowerBound)<.125),
                            "Updated circuit limit was not applied.");
                        limit.Text=".501";
                        Require(Findings<Finding>(ExpandedList(form)).Length==0 && !Find<Button>(form,"HighlightAll").Enabled,
                            "Stale measurement still visible above the scan range.");
                        Press(form,"Reset");
                        Require(Findings<Finding>(ExpandedList(form)).Length==defaultRows.Length && Find<TrackBar>(form,"Cutoff").Value==250,
                            "Did not recover default limits from the cached scan.");
                        Require(form.TestSnapshot==scan && warning.Visible==allowUncolored,
                            "Preview changed the completed scan or its override indicator.");

                        // A normal close while inspecting a route must release
                        // only the checker's own sets and return to the first view.
                        form.PreviewForTest(path);
                        Require(sets.Count==before+1,"Could not reopen trace.");
                    }
                    finally { form.Close(); }
                }
                Application.DoEvents();
                Require(sets.Count==before && start.Matches(new Camera(view)), "Closing left CAD preview state behind.");
                Require(initialStates.SequenceEqual(ComponentStates(doc)), "Closing changed component visibility or activation.");
                Console.WriteLine(manifoldsOnly
                    ? "PASS 21922 color warning, painted manifold retry, groups, highlights and view cleanup."
                    : allowUncolored ? "PASS 21922 warning declined then accepted, four-part results, previews and cleanup."
                    : "PASS 21922 checklist, help, connections, multi-part trace, grouped issues, clearances and view cleanup.");
            }
        }
    }
}
