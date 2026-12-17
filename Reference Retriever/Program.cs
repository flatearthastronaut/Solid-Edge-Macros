using System;
using System.Drawing;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Hammill.Automation;

[assembly: AssemblyTitle("Reference Retriever")]
[assembly: AssemblyVersion("2.0.0.0")]
[assembly: AssemblyFileVersion("2.0.0.0")]

namespace Hammill.ReferenceRetriever
{
    internal static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            SingleInstanceWindow.Run(@"Local\Hammill.ReferenceRetriever", "Reference Retriever", delegate
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                using (var form = new RetrieverForm())
                {
                    // Direct Codex searches can pass one matches file. Wait for
                    // the list handle before selecting rows and showing previews.
                    if (args.Length == 2 && args[0] == "--prepare")
                        form.Shown += (s,e) => form.LoadMatches(args[1]);
                    Application.Run(form);
                }
            });
        }
    }

    internal sealed class RetrieverForm : Form
    {
        readonly TabControl tabs = new TabControl { Dock = DockStyle.Fill };
        readonly TabPage searchPage = new TabPage("Co-op Design Search"), reviewPage = new TabPage("Retrieve component");
        readonly PartModelBox model = new PartModelBox();
        readonly TextBox query = Input(), component = Input(), grip = Input(), drawing = Input(),
                         outside = Input(), customer = Input(), designer = Input(), partDesign = Input(), detail = Input();
        readonly CheckBox air = new CheckBox { Text = "Air sensing", AutoSize = true, Margin = new Padding(10, 9, 3, 3) };
        readonly ListView designs = Grid(), bom = Grid(), files = Grid();
        readonly TextBox evidence = Note(), bomEvidence = Note();
        readonly Label scope = new Label { Dock = DockStyle.Fill, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
        readonly Label status = new Label { Dock = DockStyle.Fill, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
        readonly Button search = ActionButton("Search in Codex"), local = ActionButton("Search index"),
                        load = ActionButton("Load results…"), stop = ActionButton("Stop waiting"),
                        review = ActionButton("Review selected design"),
                        selectAll = ActionButton("Select all"), copySelected = ActionButton("Preview selected drafts…"),
                        open = ActionButton("Open assembly PDF"), find = ActionButton("Find drafts on H:"),
                        browse = ActionButton("Choose source folder…"), copy = ActionButton("Preview draft…");
        readonly System.Windows.Forms.Timer poll = new System.Windows.Forms.Timer { Interval = 1500 };
        readonly Icon appIcon = Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
        CodexSearch pending;
        const string Instructions = "Search in Codex opens Co-op Design Search with your request. Press Send in Codex. Matches will appear here.";
        string searchStatus, reviewStatus;
        bool initialized, closing, selectingAll;
        CancellationTokenSource operation;

        static TextBox Input() { return new TextBox { Dock = DockStyle.Fill, MaxLength = 500 }; }
        static TextBox Note() { return new TextBox { Dock = DockStyle.Fill, ReadOnly = true, Multiline = true,
            ScrollBars = ScrollBars.Vertical, BackColor = SystemColors.Window }; }
        static Button ActionButton(string text) { return new Button { Text = text, AutoSize = true, Padding = new Padding(8, 2, 8, 2) }; }
        static ListView Grid() { return new ListView { Dock = DockStyle.Fill, View = View.Details,
            MultiSelect = false, FullRowSelect = true, HideSelection = false, ShowItemToolTips = true }; }
        static FlowLayoutPanel Bar() { return new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false }; }
        static TableLayoutPanel Stack(Control parent)
        {
            var box = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(9) };
            box.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            parent.Controls.Add(box);
            return box;
        }
        static void Add(TableLayoutPanel box, Control control, SizeType mode, float height)
        {
            int row = box.RowStyles.Count;
            box.RowCount = row + 1;
            box.RowStyles.Add(new RowStyle(mode, height));
            box.Controls.Add(control, 0, row);
        }
        static void Field(TableLayoutPanel box, string title, TextBox input, float width)
        {
            int col = box.ColumnStyles.Count;
            box.ColumnCount = col + 1;
            box.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, width));
            box.Controls.Add(new Label { Text = title, AutoSize = true, Anchor = AnchorStyles.Bottom | AnchorStyles.Left }, col, 0);
            box.Controls.Add(input, col, 1);
        }
        static TableLayoutPanel Fields()
        {
            var p = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2 };
            p.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            p.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            return p;
        }
        static void Columns(ListView table, string[] labels, int[] widths)
        {
            for (int i = 0; i < labels.Length; i++) table.Columns.Add(labels[i], widths[i]);
        }
        static T Selected<T>(ListView list) where T : class
        {
            return list.SelectedItems.Count == 1 ? list.SelectedItems[0].Tag as T : null;
        }
        static void Row(ListView list, object value, params string[] cells)
        {
            list.Items.Add(new ListViewItem(cells) { Tag = value, ToolTipText = String.Join("  |  ", cells) });
        }
        internal RetrieverForm()
        {
            Text = "Reference Retriever";
            Icon = appIcon;
            Font = new Font("Segoe UI", 10);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(1060, 720);
            MinimumSize = new Size(900, 655);
            StartPosition = FormStartPosition.CenterScreen;
            var root = Stack(this);
            Add(root, tabs, SizeType.Percent, 100);
            Add(root, status, SizeType.Absolute, 32);
            tabs.TabPages.Add(searchPage);
            var s = Stack(searchPage);
            Add(s, model, SizeType.Absolute, 68);
            // Keep the normal keyboard workflow even though Browse is now
            // above the request field. A drop returns focus here as well.
            Shown += (a,b) => query.Focus();
            var primary = Fields();
            query.MaxLength = 8000;
            Field(primary, "What are you looking for?", query, 74);
            Field(primary, "BOM component (optional)", component, 26);
            Add(s, primary, SizeType.Absolute, 62);
            var filters = Fields();
            Field(filters, "Design drawing #", drawing, 17);
            Field(filters, "Customer or end user", customer, 25);
            Field(filters, "Designer", designer, 23);
            Field(filters, "Grip near (in.)", grip, 15);
            Field(filters, "Chuck O.D. near (in.)", outside, 20);
            Add(s, filters, SizeType.Absolute, 62);
            var searchBar = Bar();
            stop.Visible = false;
            searchBar.Controls.AddRange(new Control[] { search, local, load, stop, air });
            Add(s, searchBar, SizeType.Absolute, 46);
            Add(s, scope, SizeType.Absolute, 30);
            CodexColumns();
            // Only the results grid selects multiple rows. A manual review
            // still refers to exactly one BOM entry and one physical draft.
            designs.MultiSelect = true;
            Add(s, designs, SizeType.Percent, 100);
            Add(s, evidence, SizeType.Absolute, 95);
            var reviewBar = Bar();
            reviewBar.Controls.AddRange(new Control[] { selectAll, copySelected, review });
            Add(s, reviewBar, SizeType.Absolute, 46);

            var r = Stack(reviewPage);
            Columns(bom, new[] { "Assembly PDF", "Page", "Item", "BOM description", "Drawing / detail", "Evidence" },
                    new[] { 260, 48, 50, 190, 125, 245 });
            Add(r, bom, SizeType.Percent, 58);
            Add(r, bomEvidence, SizeType.Absolute, 75);
            var controls = Fields();
            Field(controls, "Component drawing #", partDesign, 50);
            Field(controls, "Detail from BOM", detail, 50);
            Add(r, controls, SizeType.Absolute, 60);
            var locateBar = Bar();
            locateBar.Controls.AddRange(new Control[] { open, find, browse });
            Add(r, locateBar, SizeType.Absolute, 47);
            Columns(files, new[] { "Draft filename", "Filename match", "Source folder" }, new[] { 265, 200, 515 });
            Add(r, files, SizeType.Percent, 42);
            var copyBar = Bar();
            copyBar.Controls.Add(copy);
            Add(r, copyBar, SizeType.Absolute, 47);

            scope.Text = Instructions;
            status.Text = "Use Search index for a quick local lookup by drawing number or description.";
            model.ModelChanged += (a,b) =>
            {
                // A different part invalidates the previous search, including a
                // late reply from an earlier chat. Keep the user's wording.
                local.Enabled = model.FilePath == null;
                ClearResults();
                query.Focus();
            };
            search.Click += (a,b) => Start(SearchInCodex);
            local.Click += (a,b) => Start(SearchIndex);
            load.Click += (a,b) => LoadResults();
            stop.Click += (a,b) =>
            {
                StopWaiting();
                scope.Text = Instructions;
                status.Text = "Stopped waiting. Your Codex chat stays open. Use Load results to review its matches later.";
            };
            poll.Tick += (a,b) => CheckResults();
            review.Click += (a,b) => Start(Inspect);
            selectAll.Click += (a,b) => SelectAllDesigns();
            designs.KeyDown += (a,b) =>
            {
                if (b.Control && b.KeyCode == Keys.A)
                {
                    b.SuppressKeyPress = true;
                    SelectAllDesigns();
                }
            };
            copySelected.Click += (a,b) => Start(CopySelection);
            designs.DoubleClick += (a,b) => { if (review.Enabled) Start(Inspect); };
            designs.SelectedIndexChanged += (a,b) => { if (!selectingAll) ShowSelection(); };
            bom.SelectedIndexChanged += (a,b) => SelectBom();
            partDesign.TextChanged += (a,b) => InvalidateDrafts();
            detail.TextChanged += (a,b) => InvalidateDrafts();
            files.SelectedIndexChanged += (a,b) => UpdateActions();
            find.Click += (a,b) => Start(token => Locate(null, token));
            browse.Click += (a,b) =>
            {
                string folder = Pick("Select the source job folder shown on the assembly.", false);
                if (folder != null) Start(token => Locate(folder, token));
            };
            copy.Click += (a,b) => Start(token =>
            {
                var selected = Selected<Draft>(files);
                var batch = new DraftBatch();
                batch.AddSources(new[] { selected.path });
                return ReviewDrafts(batch, token);
            });
            open.Click += (a,b) =>
            {
                try
                {
                    string pdf = Selected<BomRow>(bom).pdf;
                    if (!File.Exists(pdf)) throw new IOException("The assembly PDF is unavailable.");
                    using (Process.Start(new ProcessStartInfo(pdf) { UseShellExecute = true })) { }
                }
                catch (Exception ex) { Error(ex); }
            };
            tabs.SelectedIndexChanged += (a,b) =>
            {
                bool searching = tabs.SelectedTab == searchPage;
                AcceptButton = searching ? search : null;
                if (searching) reviewStatus = status.Text;
                status.Text = searching ? searchStatus : reviewStatus;
            };
            foreach (var field in new[] { query, component, grip, outside, drawing, customer, designer })
                field.TextChanged += (a,b) => ClearResults();
            air.CheckedChanged += (a,b) => ClearResults();
            AcceptButton = search;
            FormClosing += (a,b) =>
            {
                if (operation == null) return;
                b.Cancel = true;
                closing = true;
                status.Text = "Closing after the current operation stops…";
                operation.Cancel();
            };
            UpdateActions();
        }
        string Pick(string prompt, bool allowNew)
        {
            using (var dialog = new FolderBrowserDialog { Description = prompt, ShowNewFolderButton = allowNew })
                return dialog.ShowDialog(this) == DialogResult.OK ? dialog.SelectedPath : null;
        }
        void UpdateActions()
        {
            int count = designs.SelectedItems.Count;
            selectAll.Enabled = designs.Items.Count > count;
            copySelected.Enabled = count > 0;
            copySelected.Text = count == 0 ? "Preview selected drafts…" :
                count == 1 ? "Preview 1 draft…" : "Preview " + count + " drafts…";
            review.Enabled = Selected<Design>(designs) != null;
            var row = Selected<BomRow>(bom);
            open.Enabled = row != null && !String.IsNullOrEmpty(row.pdf);
            browse.Enabled = row != null && partDesign.TextLength > 0 && detail.TextLength > 0;
            find.Enabled = browse.Enabled && row.folders.Length > 0;
            copy.Enabled = Selected<Draft>(files) != null;
        }
        void SelectAllDesigns()
        {
            selectingAll = true;
            designs.BeginUpdate();
            try { foreach (ListViewItem item in designs.Items) item.Selected = true; }
            finally { designs.EndUpdate(); selectingAll = false; }
            ShowSelection();
            designs.Focus();
        }
        void ShowSelection()
        {
            var d = Selected<Design>(designs);
            if (designs.SelectedItems.Count > 1)
                evidence.Text = designs.SelectedItems.Count + " designs selected. Preview the drawings and check the drafts to copy."
                    + Environment.NewLine + "Shared drafts are copied once. Ambiguous matches and existing files are skipped.";
            else
                evidence.Text = d == null ? "" : String.IsNullOrEmpty(d.evidence)
                    ? "Open the assembly to check the component and its dimensions." : d.evidence;
            UpdateActions();
        }
        async Task CopySelection(CancellationToken token)
        {
            var selection = designs.SelectedItems.Cast<ListViewItem>().Select(item => (Design)item.Tag).ToArray();
            if (selection.Length == 0) return;
            var batch = await DraftBatch.Prepare(selection, message => status.Text = message, token);
            await ReviewDrafts(batch, token);
        }
        async Task ReviewDrafts(DraftBatch batch, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            UseWaitCursor = false;
            bool searching = tabs.SelectedTab == searchPage;
            string summary = "No drafts could be verified. Review the selected designs individually.";
            if (batch.Sources.Count > 0)
            {
                if (searching)
                    evidence.Lines = batch.Sources.Select(path => Path.GetFileName(path)).Concat(batch.Notes).ToArray();
                status.Text = "Check the drafts to copy. Existing files will be skipped.";
                string folder;
                using (var dialog = new DraftReview(batch) { Icon = appIcon })
                {
                    if (dialog.ShowDialog(this) != DialogResult.OK)
                    {
                        status.Text = "No files were copied. Choose Preview to review the drafts again.";
                        if (searching) searchStatus = status.Text;
                        return;
                    }
                    folder = dialog.Destination;
                }
                token.ThrowIfCancellationRequested();
                UseWaitCursor = true;
                status.Text = "Copying drafts to " + folder;
                int copied = await Task.Run(() => batch.CopyTo(folder, token), token);
                UseWaitCursor = false;
                summary = String.Format("Copied {0} of {1} selected {2} to {3}", copied, batch.Sources.Count,
                    batch.Sources.Count == 1 ? "draft" : "drafts", folder);
            }
            status.Text = summary;
            if (searching)
            {
                searchStatus = summary;
                evidence.Lines = new[] { summary }.Concat(batch.Notes).ToArray();
            }
            if (!closing)
            {
                string details = String.Join(Environment.NewLine, batch.Notes.Take(5));
                if (batch.Notes.Count > 5) details += Environment.NewLine + "See the results for the full list.";
                MessageBox.Show(this, details == "" ? summary : summary + Environment.NewLine + Environment.NewLine + details,
                    "Copy drafts", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }
        void InvalidateDrafts()
        {
            files.Items.Clear();
            UpdateActions();
        }
        void SelectBom()
        {
            var row = Selected<BomRow>(bom);
            partDesign.Text = row == null ? "" : row.number;
            detail.Text = row == null ? "" : row.detail;
            bomEvidence.Text = row == null ? "" : row.line + Environment.NewLine +
                (row.folders.Length > 0 ? String.Join(Environment.NewLine, row.folders)
                  : "No original job path resolved. Check the assembly PDF and choose the source folder.");
            InvalidateDrafts();
        }
        void Error(Exception ex)
        {
            status.Text = ex.Message;
            MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        async void Start(Func<CancellationToken,Task> action)
        {
            if (operation != null) return;
            operation = new CancellationTokenSource();
            tabs.Enabled = false;
            UseWaitCursor = true;
            try { await action(operation.Token); }
            catch (Exception ex) { if (!closing) Error(ex); }
            finally
            {
                operation.Dispose();
                operation = null;
                tabs.Enabled = true;
                UseWaitCursor = false;
                UpdateActions();
                if (closing) Close();
            }
        }
        void ClearResults()
        {
            StopWaiting();
            designs.Items.Clear();
            tabs.TabPages.Remove(reviewPage);
            scope.Text = Instructions;
            evidence.Clear();
            status.Text = model.FilePath == null ? "Press Enter to search in Codex. Use Search index for a local lookup."
                : "Describe the part or enter its BOM name. Codex reads the saved model. Remove it to use Search index.";
            UpdateActions();
        }
        void CodexColumns()
        {
            designs.Columns.Clear();
            Columns(designs, new[] { "Drawing", "BOM component", "Part / detail", "Assembly PDF", "Page", "Why it matches" },
                    new[] { 80, 165, 115, 240, 50, 320 });
        }
        void StopWaiting()
        {
            poll.Stop();
            pending = null;
            stop.Visible = false;
            search.Enabled = true;
        }
        async Task SearchInCodex(CancellationToken token)
        {
            string path = model.FilePath;
            if (path != null && String.IsNullOrWhiteSpace(query.Text) && String.IsNullOrWhiteSpace(component.Text))
            {
                throw new ArgumentException("Describe the part or enter a BOM component to search for with this model.");
            }
            string request = CodexSearch.Request(query.Text, component.Text, grip.Text, outside.Text,
                                                 drawing.Text, customer.Text, designer.Text, air.Checked);
            if (path != null)
            {
                status.Text = "Checking read access to " + Path.GetFileName(path) + "…";
                request = await Task.Run(() => CodexSearch.WithModel(request, path), token);
                token.ThrowIfCancellationRequested();
            }
            var next = new CodexSearch(CodexSearch.Workspace, request);
            next.Open();
            WaitForResults(next);
        }
        void WaitForResults(CodexSearch next)
        {
            ClearResults();
            CodexColumns();
            pending = next;
            search.Enabled = false;
            stop.Visible = true;
            scope.Text = "Press Send in Codex. Leave Reference Retriever open to receive the results.";
            status.Text = "Waiting for Codex   ·   " + Path.GetFileName(next.ResultPath);
            poll.Start();
        }
        void CheckResults()
        {
            if (pending == null || !Enabled || operation != null || !File.Exists(pending.ResultPath)) return;
            CodexSearch.Results results;
            try { results = CodexSearch.Read(pending.ResultPath); }
            catch (Exception ex)
            {
                // The file can be partially written or still held open by Codex.
                // Keep waiting so an updated file works in the same chat.
                status.Text = "Waiting for complete Codex results. " + ex.Message;
                return;
            }
            ShowResults(results, component.Text.Trim(), model.FilePath != null);
        }
        void LoadResults()
        {
            using (var dialog = new OpenFileDialog { Title = "Load Reference Retriever results",
                InitialDirectory = CodexSearch.Workspace, Filter = "Codex matches|matches-*.json|JSON files|*.json" })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                LoadMatches(dialog.FileName);
            }
        }
        internal void LoadMatches(string path)
        {
            try
            {
                if (!String.Equals(Path.GetExtension(path), ".json", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Select a JSON results file.");
                ShowResults(CodexSearch.Read(path), "");
            }
            catch (Exception ex) { Error(ex); }
        }
        void ShowResults(CodexSearch.Results results, string fallbackComponent, bool modelSearch = false)
        {
            // Stop polling before opening the previews so a timer tick
            // cannot reload the results or repeat a cancelled operation.
            ClearResults();
            tabs.SelectedTab = searchPage;
            CodexColumns();
            var matches = results.designs;
            foreach (var d in matches)
            {
                if (d.component == "") d.component = fallbackComponent;
                string part = d.componentDrawing;
                if (d.requestedDetail != "") part = (part == "" ? d.number : part) + "-" + d.requestedDetail;
                Row(designs, d, d.number, d.component, part, d.preferred,
                    d.preferredPage > 0 ? d.preferredPage.ToString() : "", d.evidence);
            }
            scope.Text = "Results in Codex order. Select one or more designs, then preview the drafts to choose which to copy.";
            if (matches.Length > 0) designs.Items[0].Selected = true;
            else evidence.Text = "Codex returned no matches. See the Codex chat for details.";
            searchStatus = status.Text = String.Format("Codex returned {0} candidate(s).", matches.Length);
            if (results.Ready || (modelSearch && results.ReadyForModel))
            {
                if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
                Activate();
                SelectAllDesigns();
                Start(CopySelection);
            }
            else if (results.requestedCount > 0)
                searchStatus = status.Text = String.Format(
                    "Requested {0} distinct designs. Review the {1} returned results before copying.",
                    results.requestedCount, matches.Length);
        }
        async Task SearchIndex(CancellationToken token)
        {
            ClearResults();
            designs.Columns.Clear();
            Columns(designs, new[] { "Drawing", "Design description", "Customer / end user", "Indexed grip (in.)", "Δ in.", "Air sensing", "BOM detail", "First release" },
                    new[] { 80, 310, 175, 205, 75, 0, 0, 108 });
            status.Text = "Co-op Design Search is checking indexed Jobs and assembly evidence…";
            var result = await Lookup.Run(new { op = "search", query = query.Text, component = component.Text,
                grip = grip.Text, outside = outside.Text, air = air.Checked, drawing = drawing.Text,
                customer = customer.Text, designer = designer.Text, doctor = !initialized }, token);
            initialized = true;
            string wanted = result.component;
            string dimension = result.outside ? "chuck O.D." : "grip";
            scope.Text = result.scope + (wanted == "" ? "" : "   ·   BOM: " + wanted)
                + (result.air ? "   ·   Air sensing" : "")
                + (result.target == "" ? "" : "   ·   Nearest " + dimension + " to " + result.target + " in.");
            designs.BeginUpdate();
            try
            {
                designs.Columns[1].Width = result.air ? 200 : 310;
                designs.Columns[3].Text = result.outside ? "Chuck O.D. (in.)" : "Indexed grip (in.)";
                designs.Columns[3].Width = result.air ? 135 : 205;
                designs.Columns[5].Width = result.air ? 95 : 0;
                designs.Columns[6].Width = result.air && wanted != "" ? 110 : 0;
                foreach (var d in result.designs)
                {
                    d.component = wanted;
                    string party = String.IsNullOrWhiteSpace(d.endUser) || d.endUser == d.customer
                        ? d.customer : (d.customer + " / " + d.endUser).Trim(' ', '/');
                    Row(designs, d, d.number, d.description, party,
                        result.target != "" && d.size == "" ? "Unknown" : d.size,
                        d.distance.HasValue ? d.distance.Value.ToString("0.####") : "", d.air, d.detail, d.firstRelease ?? "Unknown");
                }
            }
            finally { designs.EndUpdate(); }
            if (designs.Items.Count > 0) designs.Items[0].Selected = true;
            else evidence.Text = result.shortlisted == 0
                ? "No matching Jobs descriptions. Try the mechanism alone in the request and enter the part in BOM component."
                : "The shortlisted drawings have no indexed air-sensing evidence. Clear that criterion to review other designs.";
            searchStatus = String.Format("Co-op Design Search   ·   {0} Jobs matches   ·   {1} candidates",
                                        result.shortlisted, result.designs.Length)
                + (result.air ? "   ·   Review indicates conditional or conflicting air-sensing notes." : "");
            status.Text = searchStatus;
        }
        async Task Inspect(CancellationToken token)
        {
            var d = Selected<Design>(designs);
            if (d == null) return;
            status.Text = "Reading assembly BOM and job paths for " + d.number + "…";
            var result = await Lookup.Run(new { op = "inspect", d.number, d.component, d.preferred, d.preferredPage,
                                                d.requestedDetail, d.componentDrawing }, token);
            bom.Items.Clear();
            SelectBom();
            if (!tabs.TabPages.Contains(reviewPage)) tabs.TabPages.Add(reviewPage);
            reviewPage.Text = "Retrieve component · " + d.number;
            tabs.SelectedTab = reviewPage;
            foreach (var row in result.rows)
                Row(bom, row, row.file, row.page.ToString(), row.item, row.description,
                    row.detail == "" ? "" : row.number + "-" + row.detail,
                    (row.sourceSheet ? "Search source · " : "") + row.basis);
            bool needsCheck = d.requestedDetail != null && (result.rows.Length == 0 || !result.rows[0].requestedMatch);
            if (bom.Items.Count > 0 && !needsCheck) bom.Items[0].Selected = true;
            status.Text = bom.Items.Count == 0 ? "No indexed assembly text for this design. Select another design."
                : needsCheck ? "No verified BOM match for the Codex suggestion. Select a row and check the assembly PDF."
                : "Check the dimensions and BOM on the assembly PDF, then find the selected detail.";
        }
        async Task Locate(string overrideFolder, CancellationToken token)
        {
            var row = Selected<BomRow>(bom);
            if (row == null) return;
            files.Items.Clear();
            status.Text = "Looking for component drafts in the source job folder…";
            var result = await Lookup.Run(new { op = "locate", number = partDesign.Text.Trim(), detail = detail.Text.Trim(),
                description = row.description, folders = overrideFolder == null ? row.folders : new[] { overrideFolder } }, token);
            foreach (var f in result.files) Row(files, f, f.name, f.match, f.folder);
            status.Text = files.Items.Count == 0 ? "No matching draft. Check the detail and source folder."
                : String.Format("{0} matching draft(s). Select a filename to preview.", files.Items.Count);
            if (result.issues.Length > 0)
            {
                bomEvidence.AppendText(Environment.NewLine + String.Join(Environment.NewLine, result.issues));
                status.Text += " See folder access details above.";
            }
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                poll.Dispose();
                if (appIcon != null) appIcon.Dispose();
                if (!tabs.TabPages.Contains(reviewPage)) reviewPage.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
