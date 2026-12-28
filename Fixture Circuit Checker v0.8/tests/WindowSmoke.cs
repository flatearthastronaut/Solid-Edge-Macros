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
                .Select(r => (T)r.Tag).ToArray();
        }

        static void Press(Control form, string name)
        {
            var button = Find<Button>(form, name);
            Require(button.Visible && button.Enabled, name + " is unavailable.");
            button.PerformClick();
            Application.DoEvents();
        }

        // Use the native check box action, including its CheckedChanged event.
        // The same path is available to keyboard and accessibility clients.
        static void SwitchView(Form form,bool detailed)
        {
            var toggle=Find<CheckBox>(form,"ViewToggle");
            Require(toggle.Enabled && (!form.Visible || toggle.Visible) && toggle.Checked!=detailed,
                "Unexpected view switch state.");
            var before=toggle.Image;
            string run=Find<Label>(form,"ScanLabel").Text;
            toggle.AccessibilityObject.DoDefaultAction();
            Application.DoEvents();
            Require(toggle.Checked==detailed && toggle.Image!=before &&
                Find<Label>(form,"ScanLabel").Text==run,"View switch failed or started a new scan.");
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
            foreach (var name in new[] {"OverviewGrid","IntegrityGrid","ClearancesGrid"})
                Require(Find<DataGridView>(form,name).RowCount==0,"Partial results in "+name+" after color warning.");
        }

        static void CheckMissing(Form form, Surface[] missing, bool allParts)
        {
            CheckMissingFeeds(missing,allParts);
            RequireEmptyGrids(form);
            Require(!Find<Button>(form,"HighlightAll").Enabled && !Find<Button>(form,"RestoreView").Enabled &&
                !Find<Button>(form,"Trace").Enabled && Find<Button>(form,"Check").Enabled,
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
            var all = Findings<PartChoice>(grid);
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
            Require(grid.RowCount == all.Length && grid.Rows.Cast<DataGridViewRow>().All(row => {
                var p = (PartChoice)row.Tag;
                return Convert.ToBoolean(row.Cells[0].Value) == (p.Available && p.Visible);
            }), "All Visible Parts missed a visible part or selected a hidden or unavailable part.");
            if (capture) Capture(dialog,"parts-all");
            Console.WriteLine("PASS All Visible Parts: {0} eligible ({1} inactive), {2} filtered out, {3} hidden, {4} unavailable.",
                eligible, all.Count(x=>x.Available && x.Visible && x.NeedsActivation), eligible-shown,
                all.Count(x=>x.Available && !x.Visible), all.Count(x=>!x.Available));
            Press(dialog, "SelectCircuits");
            Require(grid.Rows.Cast<DataGridViewRow>().All(row => {
                var p = (PartChoice)row.Tag;
                return Convert.ToBoolean(row.Cells[0].Value) == (p.Available && p.Visible && (p.ClampPorts || p.Colors.Length>0));
            }), "Select circuit parts did not restore exactly the detected subset.");
            Press(dialog, "ClearParts");
            Require(!Find<Button>(dialog,"ConfirmParts").Enabled &&
                !grid.Rows.Cast<DataGridViewRow>().Any(r => Convert.ToBoolean(r.Cells[0].Value)),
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
        // circuits-only scan to catch changes to the completed run's label.
        static void CheckExternalOption(CheckerWindow form)
        {
            var lines=Find<CheckBox>(form,"IncludeExternal");
            var hardware=Find<CheckBox>(form,"IncludeHardware");
            var label=Find<Label>(form,"ScanLabel");
            string scope=label.Text;
            var last=form.TestSnapshot;
            Require(lines.Text=="Include external lines" && lines.AccessibleName==lines.Text &&
                lines.Enabled && lines.TabStop && !lines.Checked && !hardware.Checked &&
                (!form.Visible || lines.Visible),"External lines must start off and be available in Basic View.");
            lines.AccessibilityObject.DoDefaultAction();
            Require(lines.Checked && !hardware.Checked && Status(form).Contains("external lines"),
                "External lines must be selectable without checking seals and plugs.");
            SwitchView(form,true);
            Require(lines.Checked && (!form.Visible || lines.Visible) && label.Text==scope && Object.ReferenceEquals(last,form.TestSnapshot),
                "Detailed View lost the external option or applied it to an earlier run.");
            hardware.AccessibilityObject.DoDefaultAction();
            Require(lines.Checked && hardware.Checked,"Both assembly checks must be selectable together.");
            lines.AccessibilityObject.DoDefaultAction();
            Require(!lines.Checked && hardware.Checked,"Turning off external lines changed the hardware option.");
            hardware.AccessibilityObject.DoDefaultAction();
            SwitchView(form,false);
            Require(!lines.Checked && !hardware.Checked && label.Text==scope && Object.ReferenceEquals(last,form.TestSnapshot),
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
            Require(Find<CheckBox>(form,"ViewToggle").Checked && Status(form).Contains("positive inch") &&
                form.TestSnapshot==null,"Invalid sensing diameter did not block the scan.");
            input.Text=" .0395 ";
            Require(input.BackColor==Color.White && hint.Text=="Next run" &&
                Targets.Inches(input.Text,"test")==.0395,"A valid limit lost precision.");
            click.Invoke(Find<Button>(form,"Reset"),new object[]{EventArgs.Empty});
            Require(input.Text==.0625.ToString("0.0000") && hint.Text=="Next run",
                "Restore defaults did not restore the sensing diameter.");
            SwitchView(form,false);
            Console.WriteLine("PASS air sensing diameter validation, next-run guidance and restore defaults.");
        }

        static void CheckHelp(Form form)
        {
            Press(form,"HowTo");
            var help=form.OwnedForms.Single(f=>f.Name=="MacroHelp");
            Require(help.Visible && form.Enabled, "Help should leave the checker available.");
            Press(form,"HowTo");
            Require(form.OwnedForms.Single(f=>f.Name=="MacroHelp")==help,"Duplicate help window.");
            for(int i=0;i<9;i++)
            {
                if (i>0) Press(help,"Next");
                Require(Find<Button>(help,"Topic"+i).ForeColor==Color.White,"Wrong help topic");
                Capture(help,"help-"+i);
            }
            Require(Find<Button>(help,"Topic7").Text.Trim()=="External lines","Missing external line guide.");
            Require(Find<Button>(help,"Topic8").Text.Trim()=="Air sensing","Missing sensing outlet guide.");
            Press(help,"Previous");
            Press(help,"Topic0");
            Press(help,"CloseHelp");
            Require(help.IsDisposed && form.Enabled,"Help did not close normally.");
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
                host.Close();
            }
            // Do not show the window. Shown would start the Solid Edge worker.
            using (var form = new CheckerWindow(false))
            {
                Require(Find<Button>(form,"RestoreView").Text.Trim()=="Reset view","Missing Reset view on the main form.");
                var toggle=Find<CheckBox>(form,"ViewToggle");
                var basic=Find<Label>(form,"BasicLabel");
                var detail=Find<Label>(form,"DetailedLabel");
                Require(!toggle.Checked && toggle.Image!=null && basic.Text=="Basic View" &&
                    detail.Text=="Detailed View" && toggle.TabStop,"Expected a single switch starting in Basic View.");
                SwitchView(form,true);
                SwitchView(form,false);
                var click=typeof(Control).GetMethod("OnClick",BindingFlags.Instance|BindingFlags.NonPublic);
                click.Invoke(detail,new object[]{EventArgs.Empty});
                Require(toggle.Checked,"Detailed label did not set the switch.");
                click.Invoke(basic,new object[]{EventArgs.Empty});
                Require(!toggle.Checked,"Basic label did not set the switch.");
                click.Invoke(Find<Button>(form,"EditLimits"),new object[]{EventArgs.Empty});
                Require(toggle.Checked,"Opening clearance settings did not synchronize the switch.");
                SwitchView(form,false);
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
                foreach (string name in new[] { "OverviewTab", "ClearancesTab", "IntegrityTab", "QuickGuide", "HowTo", "Reset" })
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
            Console.WriteLine("PASS independent external line and hardware options, view toggle, clickable labels, clearance settings, tabs and guide diagrams without CAD.");
        }

        static void CheckBulk(Form form, DataGridView grid, F.HighlightSets sets, int before, Camera start, F.View view)
        {
            var slider = Find<TrackBar>(form, "Cutoff");
            var restore = Find<Button>(form, "RestoreView");
            var original = Findings<Finding>(grid);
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
                    if (restore.Enabled && rows.Length == expected.Length &&
                        rows.All(r => (r.Gap ?? r.LowerBound) < cutoff / 1000.0 && r.Target == cutoff / 1000.0)) break;
                    if (clock.Elapsed.TotalSeconds > 90)
                        throw new TimeoutException("Bulk preview stalled. " + Find<Label>(form,"Status").Text);
                    System.Threading.Thread.Sleep(20);
                }
                Require(sets.Count == before + 1 && start.Matches(new Camera(view)), "Bulk preview moved camera or leaked sets.");
                var faces = expected.Where(x => x.Gap.HasValue).SelectMany(x => x.FirstFaces.Concat(x.SecondFaces));
                CheckSet(sets, before + 1, FaceCount(faces), Color.Magenta);
            }
            Press(form, "RestoreView");
            Require(sets.Count == before && grid.RowCount == original.Length && start.Matches(new Camera(view)),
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

        // Exercise the same full scan and switch that the operator uses.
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
                    if (includeExternal) Find<CheckBox>(form,"IncludeExternal").Checked=true;
                    RunChecks(form,number+"-drills",null,true,verifyDrills);
                    var scan=form.TestSnapshot;
                    var list=Find<DataGridView>(form,"IssueList");
                    Require(scan!=null && list.Visible && list.RowCount>0,"Expected Basic View with results. "+Status(form));
                    Click(list,list.Rows[0]);
                    var count=list.RowCount;
                    Capture(form,number+"-basic");
                    SwitchView(form,true);
                    Press(form,"IntegrityTab");
                    Require(Find<DataGridView>(form,"IntegrityGrid").RowCount>0,"No details in the full check.");
                    Capture(form,number+"-detailed");
                    SwitchView(form,false);
                    Require(list.Visible && list.RowCount==count && count>1 && !(list.Rows[1].Tag is Advice) &&
                        Object.ReferenceEquals(scan,form.TestSnapshot),"The switch lost the expanded group or repeated the scan.");
                    CheckHelp(form);
                    var diameter=Find<TextBox>(form,"MaxSensingDiameter");
                    diameter.Text=".03125";
                    Require(Find<Label>(form,"SensingHint").Text=="Run again" &&
                        form.TestSnapshot==scan && scan.MaxSensingDiameter==.0625,
                        "Editing a future sensing limit changed the completed results.");
                    diameter.Text=".0625";
                    Require(Find<Label>(form,"SensingHint").Text=="Next run" && form.TestSnapshot==scan,
                        "Returning to the original diameter left a stale pending setting.");
                    if (inspect!=null)
                    {
                        SwitchView(form,true);
                        Press(form,"IntegrityTab");
                        inspect(form,scan);
                    }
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
                        var label=Find<Label>(form,"ScanLabel");
                        var hardwareTab=Find<Button>(form,"HardwareTab");
                        Require(Find<PartPicker>(form,"Part").AllVisibleSelected &&
                            !hardware.Checked && !Find<CheckBox>(form,"ViewToggle").Checked,
                            "New assembly window must start in Basic View with All Visible Parts and hardware deferred.");
                        Capture(form,"start");
                        CheckHelp(form);
                        Require(RunChecks(form,"plug-colors")==null,"Unexpected color warning.");
                        Capture(form,"circuits-only");
                        Require(hardwareTab.Text.Contains("Not checked") && label.Text.Contains("Run 1"),"Incorrect scan scope.");
                        CheckExternalOption(form);
                        var list=Find<DataGridView>(form,"IssueList");
                        Require(list.Visible && Find<CheckBox>(form,"BasicExcludeCounterbores").Checked &&
                            Find<CheckBox>(form,"ExcludeCounterbores").Checked,"Default exclusion not available.");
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
                        SwitchView(form,true);
                        var grid = Find<DataGridView>(form,"IntegrityGrid");
                        Require(grid.Visible && grid.SelectedRows.Count==1 && grid.SelectedRows[0].Tag==dead.Items[1] &&
                            Findings<IntegrityFinding>(grid).All(x=>Advice.TabFor(x)==0) && label.Text.Contains("Run 1") &&
                            sets.Count==before+1 && inspected.Matches(new Camera(view)),"View toggle changed the selection, camera or scan.");
                        Capture(form,"detailed-inspect");
                        SwitchView(form,false);
                        Require(list.SelectedRows.Count==1 && list.SelectedRows[0].Tag==dead.Items[1] &&
                            inspected.Matches(new Camera(view)),"Lost expanded selection on view toggle.");
                        Click(list,list.Rows[1]);
                        Press(form,"RestoreView");
                        Require(sets.Count==before && start.Matches(new Camera(view)),"Guided inspection failed to restore.");
                        Click(list,list.Rows[0]);
                        Require(list.RowCount==collapsed && list.Rows[0].Tag is Advice,"A second click should collapse the issue.");
                        Press(form,"HardwareTab");
                        hardware.Checked=true;
                        Require(hardwareTab.Text.Contains("Not checked") && label.Text.Contains("Run 1"),"Checkbox rewrote earlier results.");
                        hardware.Checked=false;
                        Capture(form,"hardware-deferred");
                        Press(form,"RunFull");
                        WaitForWork(form,true);
                        Require(hardware.Checked && !hardwareTab.Text.Contains("Not checked") && label.Text.Contains("Run 2"),"Missing full scan.");
                        Capture(form,"hardware-full");
                        var mates=(Advice)list.Rows[0].Tag;
                        Require(mates.Items.Length==3 && mates.Items.Cast<IntegrityFinding>().All(x=>x.MissingMate),
                            "Three face seals must have missing mates.");
                        Click(list,list.Rows[0]);
                        Click(list,list.Rows[4]);
                        Require(list.RowCount==6 && list.Rows[1].Tag==mates.Items[0] && list.Rows[5].Tag is IntegrityFinding &&
                            !Find<CheckBox>(form,"BasicExcludeCounterbores").Visible,"Could not expand multiple hardware groups.");
                        Capture(form,"hardware-expanded");
                        Press(form,"CollapseAll");
                        Require(list.RowCount==2,"Collapse all left an expanded group.");
                        Click(list,list.Rows[0]);
                        Click(list,list.Rows[1]);
                        SwitchView(form,true);
                        Require(grid.SelectedRows.Count==1 && grid.SelectedRows[0].Tag==mates.Items[0] &&
                            Findings<IntegrityFinding>(grid).All(x=>Advice.TabFor(x)==1),"Hardware tab leaked other results.");
                        Press(form,"RestoreView");
                        Press(form,"CircuitTab");
                        Press(form,"IntegrityTab");
                        Require(Findings<IntegrityFinding>(grid).Count(x=>CombinedScan.IsPlug(x) && x.Status=="Matched")==16,
                            "Full check should recognize all 16 installed plugs.");
                        var type = Find<ComboBox>(form,"CheckType");
                        foreach (bool trace in new[] {true,false})
                        {
                            type.SelectedIndex=type.FindStringExact(trace ? "Dead ends" : "Missing mates");
                            var rows=Findings<IntegrityFinding>(grid);
                            Require(type.SelectedIndex>0 && rows.Length==(trace ? 14 : 3) &&
                                rows.All(r=>r.Status=="Error" && (trace ? r.DeadEnd : r.MissingMate)),
                                "Incorrect filter results for "+type.Text);
                            Require(grid.Rows.Cast<DataGridViewRow>().All(row =>
                                Convert.ToString(row.Cells[4].Value).Contains(((IntegrityFinding)row.Tag).First.Caption)),
                                "Row is missing its feature and face ID.");
                            Click(grid,grid.Rows[0]);
                            Require(sets.Count==before+1 && !start.Matches(new Camera(view)),
                                "Click did not zoom to "+type.Text+". "+Status(form));
                            CheckSet(sets,before+1,FaceCount(rows[0].Members),trace ? Color.Yellow : Color.Cyan);
                            Capture(form,trace ? "plug-dead-ends" : "plug-missing-mates");
                            Press(form,"RestoreView");
                            Require(sets.Count==before && start.Matches(new Camera(view)),"Failed to restore "+type.Text);
                        }
                    }
                    finally { form.Close(); }
                }
                Require(sets.Count==before && start.Matches(new Camera(view)),"Preview remained after close.");
                Console.WriteLine("PASS 14 dead ends, three missing mates, filters, zoom, highlight colors and view restoration.");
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
                        var overview = Find<DataGridView>(form, "OverviewGrid");
                        WaitForWork(form);
                        Find<CheckBox>(form,"IncludeHardware").Checked=true;
                        SwitchView(form,true);
                        Press(form,"OverviewTab");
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
                            Require(warningRows!=null && overview.RowCount==11 && initialStates.SequenceEqual(ComponentStates(doc)),
                                "Missing early circuit paths or changed activation.");
                            Require(!Find<Button>(form,"Metric3").Enabled &&
                                Find<Button>(form,"HardwareTab").Text.Contains("Not checked"),"Early check counted hardware.");
                            Press(form,"IntegrityTab");
                            var early=Findings<IntegrityFinding>(Find<DataGridView>(form,"IntegrityGrid"));
                            Require(early.Count(x=>x.Check=="Connection" && x.Status=="Matched")==45 &&
                                early.All(x=>Advice.TabFor(x)==0 && !x.DeadEnd) &&
                                early.Count(x=>x.Check=="Trace" && x.Members.Select(f=>f.Selection).Distinct().Count()==4)==3,
                                "Incorrect early joints, multi-part paths or unexpected hardware findings.");
                            SwitchView(form,false);
                            Capture(form,"circuits-21922");
                            SwitchView(form,true);
                            Press(form,"OverviewTab");
                            Find<CheckBox>(form,"IncludeHardware").Checked=true;
                            Console.WriteLine("PASS early 21922 scan: 11 paths, 45 joints, no dead ends or hardware findings.");
                        }
                        if (allParts)
                        {
                            WithChecklist(form, dialog => {
                                selectedParts=Findings<PartChoice>(Find<DataGridView>(dialog,"PartChoices"))
                                    .Where(x=>x.Available && x.Visible).Select(x=>x.Name).ToArray();
                                Press(dialog,"SelectAllVisibleParts");
                                Press(dialog,"ConfirmParts");
                            });
                            var chosen=picker.SelectedNames;
                            Require(picker.AllVisibleSelected && chosen.Length==selectedParts.Length &&
                                !selectedParts.Except(chosen).Any() && !Expected.Except(chosen,StringComparer.OrdinalIgnoreCase).Any(),
                                "All Visible Parts did not commit exactly the visible available parts.");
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
                        int expectedCount=selectedParts.Length;
                        bool fourParts=!allParts && !manifoldsOnly;
                        Require(overview.Visible && overview.RowCount>0,"Missing overview. "+Status(form));
                        Require(sets.Count == before && start.Matches(new Camera(view)), "Scan changed the current preview.");
                        var warning=Find<Label>(form,"ColorWarning");
                        Require(warning.Visible==allowUncolored && (!allowUncolored ||
                            warning.Text=="Uncolored drills allowed   /   "+missing.Length),
                            "The override indicator does not match this scan.");
                        int total = overview.RowCount;
                        var routes = Findings<IntegrityFinding>(overview);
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
                        var parts = Find<ComboBox>(form,"PartFilter");
                        Require(parts.Enabled && parts.Items.Count==expectedCount+1 &&
                            !selectedParts.Except(parts.Items.Cast<string>().Skip(1),StringComparer.OrdinalIgnoreCase).Any(),
                            "Part filters do not match the selected occurrences.");
                        if (manifoldsOnly)
                        {
                            var part=path.Members[0].Selection;
                            parts.SelectedIndex=parts.FindStringExact(part);
                            Require(parts.SelectedIndex>0 && Findings<IntegrityFinding>(overview).Contains(path) &&
                                overview.RowCount==routes.Count(r=>r.Members.Any(f=>f.Selection==part)),
                                "Manifold part filter lost or added a route.");
                            parts.SelectedIndex=0;
                            var colorsFilter=Find<ComboBox>(form,"Circuit");
                            var color=colorsFilter.Items.Cast<string>().Skip(1).First(c=>CombinedScan.Includes(path,c));
                            colorsFilter.SelectedIndex=colorsFilter.FindStringExact(color);
                            Require(Findings<IntegrityFinding>(overview).Contains(path) &&
                                overview.RowCount==routes.Count(r=>CombinedScan.Includes(r,color)),
                                "Manifold color filter lost or added a route.");
                            colorsFilter.SelectedIndex=0;
                        }
                        Capture(form,"overview");
                        CheckHelp(form);
                        Press(form,"QuickGuide");
                        Capture(form,"guide");
                        Press(form,"QuickGuide");

                        Press(form,"IntegrityTab");
                        var grid = Find<DataGridView>(form,"IntegrityGrid");
                        var issues = Find<CheckBox>(form,"IssuesOnly");
                        var restore = Find<Button>(form,"RestoreView");
                        var circuit = Find<ComboBox>(form,"Circuit");
                        var type = Find<ComboBox>(form,"CheckType");
                        Require(grid.Visible, "Integrity tab failed to display results.");
                        issues.Checked = false;
                        var all = Findings<IntegrityFinding>(grid);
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
                        Require(all.Count(x => x.Check=="Trace")==total, "Trace count differs from overview.");
                        Console.WriteLine("21922: {0} paths, {1} connections, {2} block-offs.", total,connections,blocks);
                        issues.Checked = true;
                        var filtered = Findings<IntegrityFinding>(grid);
                        Require(filtered.Length == all.Count(CombinedScan.Issue) && filtered.All(CombinedScan.Issue),
                            "Issues filter lost or added rows.");
                        issues.Checked = false;
                        Press(form,"OverviewTab");
                        foreach (int index in new[] {0,1,3})
                        {
                            Press(form,"Metric"+index);
                            var rows = Findings<IntegrityFinding>(grid);
                            Func<IntegrityFinding,bool> match=x => index==0 ? x.Status=="Error" : index==1 ?
                                x.Status=="Review" : x.Status=="Matched" && CombinedScan.IsPlug(x);
                            Require(rows.Length==all.Count(match) && rows.All(match),"Incorrect dashboard filter "+index);
                            type.SelectedIndex=0;
                            Press(form,"OverviewTab");
                        }
                        Press(form,"IntegrityTab");
                        type.SelectedIndex=type.FindStringExact("Color conflicts");
                        var colors=Findings<IntegrityFinding>(grid);
                        if (fourParts) Require(colors.Length==4 && colors.All(x=>x.Check=="Color" && x.Against!=null),
                            "Expected three copied baseplate colors and a split RH manifold wall.");
                        Require(colors.Count(x=>x.Check=="Color")==all.Count(x=>x.Check=="Color"),
                            "Color conflicts filter dropped color findings.");
                        var conflict=colors.FirstOrDefault(x=>x.Check=="Color" && x.First!=null && x.Against!=null &&
                            Expected.Contains(x.First.Selection,StringComparer.OrdinalIgnoreCase));
                        if (fourParts || conflict!=null)
                        {
                            Require(conflict!=null, "Missing paired color conflict on the four circuit parts.");
                            Click(grid,grid.Rows.Cast<DataGridViewRow>().First(r=>r.Tag==conflict));
                            Require(sets.Count==before+2,"Color issue must highlight both sides.");
                            Press(form,"RestoreView");
                        }
                        type.SelectedIndex=type.FindStringExact("Fittings");
                        Require(grid.Rows.Count==all.Count(x=>x.Check=="Fitting") &&
                            Findings<IntegrityFinding>(grid).All(x=>x.Check=="Fitting"),"Fittings filter");
                        type.SelectedIndex=type.FindStringExact("Connections");
                        var joints = Findings<IntegrityFinding>(grid);
                        Require(type.SelectedIndex > 0 && joints.Count(x=>x.Check=="Connection")==connections &&
                            joints.Count(x=>x.Check=="Block-off")==blocks, "Connection filter dropped joints.");
                        var joint = joints.FirstOrDefault(x => x.Check=="Connection" && x.Against!=null &&
                            x.First.Selection!=x.Against.Selection);
                        if (!manifoldsOnly || joint!=null)
                        {
                            Require(joint!=null,"Missing paired connection.");
                            foreach (var selected in new[] { joint.First.Selection, joint.Against.Selection })
                            {
                                parts.SelectedIndex=parts.FindStringExact(selected);
                                Require(parts.SelectedIndex>0 && Findings<IntegrityFinding>(grid).Contains(joint),
                                    "Part filter lost a connection on " + selected);
                            }
                            parts.SelectedIndex=0;
                            Require(sets.Count==before && start.Matches(new Camera(view)), "Filtering changed the view.");
                            Click(grid, grid.Rows.Cast<DataGridViewRow>().First(r=>r.Tag==joint));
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
                        type.SelectedIndex=type.FindStringExact("Trace");
                        var pathRow=grid.Rows.Cast<DataGridViewRow>().First(r=>r.Tag==path);
                        grid.CurrentCell=pathRow.Cells[0];
                        pathRow.Selected=true;
                        Press(form,"Trace");
                        Require(restore.Enabled && sets.Count==before+1,"Circuit trace failed. "+Status(form));
                        CheckSet(sets,before+1,FaceCount(path.Members),Color.Yellow);
                        Console.WriteLine("Trace {0} spans {1} parts, {2} faces.", path.Circuit,
                            path.Members.Select(x=>x.Selection).Distinct().Count(), FaceCount(path.Members));
                        Capture(form,"trace");
                        Press(form,"RestoreView");
                        Require(sets.Count==before && start.Matches(new Camera(view)), "Trace restore failed.");

                        type.SelectedIndex=0;
                        Press(form,"ClearancesTab");
                        var gaps = Find<DataGridView>(form,"ClearancesGrid");
                        var defaultRows = Findings<Finding>(gaps);
                        Require(gaps.Visible && (manifoldsOnly || defaultRows.Length>0) &&
                            defaultRows.All(x => x.First.Selection==x.Second.Selection),
                            "No results or a clearance measured across different parts.");
                        Console.WriteLine("21922 default clearance pairs: " + defaultRows.Length);
                        var exclusion=Find<CheckBox>(form,"ExcludeCounterbores");
                        var basicExclusion=Find<CheckBox>(form,"BasicExcludeCounterbores");
                        Require(exclusion.Checked && gaps.Columns[1].DefaultCellStyle.Format=="0.000",
                            "Detailed clearance display or default exclusion is incorrect.");
                        if (fourParts)
                        {
                            Require(defaultRows.All(x=>x.Gap.HasValue) &&
                                !defaultRows.Any(x=>x.Gap>0 && Math.Abs(x.Gap.Value-.012)<.00001) &&
                                !ClearanceResults.Members(defaultRows).Any(f=>f.Diameter(.838) || f.Diameter(.4475)),
                                "A spotface or entrance land still participates in the 21922 clearance scan.");
                            Require(defaultRows.Count(x=>x.Status=="Contact")==5,
                                "Preserve all five pre-existing contacts on the actual drilled faces.");
                            var label=Find<Label>(form,"ScanLabel");
                            var run=label.Text;
                            var drill=defaultRows.FirstOrDefault(r=>r.First.Id==24797 && r.Second.Id==3882);
                            Console.WriteLine("21922 nearest after exclusion: "+String.Join(", ",defaultRows
                                .Where(r=>r.Second.Id==3882).Select(r=>r.First.Caption+" = "+r.Gap)));
                            Require(drill!=null && drill.Gap.HasValue && !ClearanceResults.Members(defaultRows)
                                .Any(x=>x.Id==24789 && x.Selection==Expected[0]),"Missing the underlying drill at face seal 24789.");
                            exclusion.Checked=false;
                            var included=Findings<Finding>(gaps);
                            Capture(form,"including-counterbores");
                            Console.WriteLine("21922 included: "+included.Length+" pairs. SAE at .012: "+
                                included.Count(r=>r.Gap>0 && Math.Abs(r.Gap.Value-.012)<.00001));
                            Require(!basicExclusion.Checked && included.Any(r=>r.First.Id==24789 && r.Second.Id==3882 &&
                                Math.Abs(r.Gap.Value-.095)<.00001) && included.Any(r=>r.Gap>0 && Math.Abs(r.Gap.Value-.012)<.00001),
                                "Did not restore both face seals and SAE entrances when unchecked.");
                            Console.WriteLine("PASS 21922 counterbore switch: {0} included, {1} excluded. .095 seal gap now {2:0.000} in at the drill.",
                                included.Length,defaultRows.Length,drill.Gap);
                            SwitchView(form,false);
                            Require(basicExclusion.Visible && !basicExclusion.Checked,"Basic option did not follow Detailed.");
                            basicExclusion.Checked=true;
                            SwitchView(form,true);
                            Require(exclusion.Checked && gaps.RowCount==defaultRows.Length && run==label.Text,
                                "Restoring exclusion lost the clearance set or ran another scan.");
                        }
                        foreach (var gap in defaultRows.Take(12))
                            Console.WriteLine("{0:0.00000} in {1} {2} / {3}",gap.Gap,gap.First.Selection,gap.First.Caption,gap.Second.Caption);
                        var review = gaps.Rows.Cast<DataGridViewRow>().FirstOrDefault(r=>r.Visible && ((Finding)r.Tag).Gap>0 &&
                            Expected.Contains(((Finding)r.Tag).First.Selection,StringComparer.OrdinalIgnoreCase));
                        if(fourParts) review=gaps.Rows.Cast<DataGridViewRow>().First(r=>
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
                            SwitchView(form,false);
                            Capture(form,"basic-gap");
                            var list=Find<DataGridView>(form,"IssueList");
                            Require(list.SelectedRows.Count==1 && CheckerWindow.SameFinding(list.SelectedRows[0].Tag,pair) &&
                                Convert.ToString(list.SelectedRows[0].Cells[0].Value).Contains(pair.Gap.Value.ToString("0.000")+" in"),
                                "Detailed clearance did not open its Basic finding.");
                            Press(form,"CollapseAll");
                            Capture(form,"basic-21922");
                            SwitchView(form,true);
                            Require(gaps.SelectedRows.Count==1 && CheckerWindow.SameFinding(gaps.SelectedRows[0].Tag,pair) &&
                                sets.Count==before+2 && gapCamera.Matches(new Camera(view)),
                                "Changing views lost the selected gap or changed the CAD view.");
                            Press(form,"RestoreView");
                            Require(sets.Count==before && start.Matches(new Camera(view)), "Clearance restore failed.");
                            CheckBulk(form,gaps,sets,before,start,view);
                            if(fourParts)
                            {
                                Find<TrackBar>(form,"Cutoff").Value=125;
                                Press(form,"HighlightAll");
                                exclusion.Checked=false;
                                Require(Findings<Finding>(gaps).Any(x=>x.First.Id==24789 && x.Second.Id==3882) &&
                                    sets.Count==before+1,"The active slider lost the newly included recess.");
                                exclusion.Checked=true;
                                Require(!Findings<Finding>(gaps).Any(x=>x.First.Id==24789 && x.Second.Id==3882) &&
                                    sets.Count==before+1,"The active slider retained an excluded recess.");
                                Press(form,"RestoreView");
                            }
                            circuit.SelectedIndex=circuit.FindStringExact(pair.Circuit);
                            Require(circuit.SelectedIndex>0 && gaps.RowCount==defaultRows.Count(x=>x.Circuit==pair.Circuit ||
                                x.Other==pair.Circuit), "Circuit filter lost a clearance pair.");
                            circuit.SelectedIndex=0;
                        }
                        else Capture(form,"clearances");
                        var limit=Find<TextBox>(form,"Passages");
                        limit.Text=".125";
                        Require(gaps.RowCount==defaultRows.Count(x=>x.Other=="Other" || (x.Gap ?? x.LowerBound)<.125),
                            "Updated circuit limit was not applied.");
                        limit.Text=".501";
                        Require(gaps.RowCount==0 && !Find<Button>(form,"HighlightAll").Enabled,
                            "Stale measurement still visible above the scan range.");
                        Press(form,"Reset");
                        Require(gaps.RowCount==defaultRows.Length && Find<TrackBar>(form,"Cutoff").Value==250,
                            "Did not recover default limits from the cached scan.");
                        foreach (var selected in defaultRows.Select(x=>x.First.Selection).Distinct())
                        {
                            parts.SelectedIndex=parts.FindStringExact(selected);
                            Require(parts.SelectedIndex>0 && gaps.RowCount==defaultRows.Count(x=>x.First.Selection==selected) &&
                                Findings<Finding>(gaps).All(x=>x.First.Selection==selected), "Wrong part filter.");
                        }
                        parts.SelectedIndex=0;
                        Press(form,"OverviewTab");
                        Require(overview.Visible && overview.RowCount==total,"Overview lost results after preview.");
                        Require(warning.Visible==allowUncolored,"Filters changed the scan's override indicator.");

                        // A normal close while inspecting a route must release
                        // only the checker's own sets and return to the first view.
                        Click(overview,overview.Rows.Cast<DataGridViewRow>().First(r=>r.Tag==path));
                        Require(sets.Count==before+1,"Could not reopen trace.");
                    }
                    finally { form.Close(); }
                }
                Application.DoEvents();
                Require(sets.Count==before && start.Matches(new Camera(view)), "Closing left CAD preview state behind.");
                Require(initialStates.SequenceEqual(ComponentStates(doc)), "Closing changed component visibility or activation.");
                Console.WriteLine(manifoldsOnly
                    ? "PASS 21922 color warning, painted manifold retry, filters, highlights and view cleanup."
                    : allowUncolored ? "PASS 21922 warning declined then accepted, four-part results, previews and cleanup."
                    : "PASS 21922 checklist, overview, help, connections, multi-part trace, filters, clearances and view cleanup.");
            }
        }
    }
}
