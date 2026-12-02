using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using PartDisplay;
using Hammill.Automation;

// A ModelMember container propagates writes to its children but returns
// false/empty on reads in the 21930 draft. Reproduce that API behavior here.
internal sealed class Members : List<Member>
{
    public Member Item(int oneBased) { return this[oneBased - 1]; }
}

internal sealed class Member
{
    public string RoadMap { get; set; }
    public string ComponentName { get; set; }
    public string FileName { get; set; }
    public Member ModelNode { get { return this; } }
    public bool IsAlternatePosition { get; set; }
    public bool IsPrimaryAlternatePosition { get; set; }
    public bool DisplayPart { get; set; }
    public bool ShowHiddenEdges { get; set; }
    public bool ShowEdgesHiddenByOtherParts { get; set; }
    public string HiddenEdgeStyleName { get; set; }
    public string AlternatePositionMemberName { get; set; }
    public int ComponentType { get; set; }
    public Member ImmediateParent { get; set; }
    public Members ModelMembers { get; private set; }
    private bool derive, reference;
    private string style;
    internal bool RejectPhantom;
    internal int Writes;

    internal Member(int type, bool derive, bool reference, string style, params Member[] children)
    {
        ComponentType = type;
        this.derive = derive;
        this.reference = reference;
        this.style = style;
        DisplayPart = true;
        HiddenEdgeStyleName = "Hidden";
        ModelMembers = new Members();
        foreach (Member child in children) { ModelMembers.Add(child); child.ImmediateParent = this; }
    }

    public bool DeriveDisplayAsReferenceFromAsm
    {
        get { return ModelMembers.Count == 0 && derive; }
        set
        {
            Writes++;
            derive = value;
            foreach (Member child in ModelMembers) child.DeriveDisplayAsReferenceFromAsm = value;
        }
    }

    public bool DisplayAsReference
    {
        get { return ModelMembers.Count == 0 && reference; }
        set
        {
            Writes++;
            if (DeriveDisplayAsReferenceFromAsm) throw new InvalidOperationException("Reference is inherited.");
            reference = value;
            foreach (Member child in ModelMembers) child.DisplayAsReference = value;
        }
    }

    public string VisibleEdgeStyleName
    {
        get { return ModelMembers.Count == 0 ? style : ""; }
        set
        {
            Writes++;
            if (RejectPhantom && value == "Phantom") throw new InvalidOperationException("Style rejected.");
            style = value;
            foreach (Member child in ModelMembers) child.VisibleEdgeStyleName = value;
        }
    }
}

internal sealed class View
{
    public int DrawingViewType { get; set; }
    public Members ModelMembers { get; set; }
}

internal static class Tests
{
    private static int count;
    private static DisplayRule Reference, Phantom;
    private static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
        count++;
    }

    private static void CheckReleaseIcon(string executable)
    {
        string selected = Path.GetFullPath(@"Icon Options\B - Phantom edges.ico");
        using (var resource = Assembly.LoadFrom(executable).GetManifestResourceStream("PartDisplay.Icon"))
        using (var bytes = new MemoryStream())
        {
            Check(resource != null, "Results window has an embedded icon");
            resource.CopyTo(bytes);
            Check(bytes.ToArray().SequenceEqual(File.ReadAllBytes(selected)), "Results window uses the selected ICO at all sizes");
        }

        // Compare the Windows shell rendering as well: embedding an icon for
        // the form alone would still leave the executable with its default icon.
        using (var expected = Icon.ExtractAssociatedIcon(selected))
        using (var actual = Icon.ExtractAssociatedIcon(executable))
        using (var left = expected.ToBitmap())
        using (var right = actual.ToBitmap())
        {
            Check(left.Size == right.Size, "Shell icon dimensions");
            for (int y = 0; y < left.Height; y++)
                for (int x = 0; x < left.Width; x++)
                    if (left.GetPixel(x, y).ToArgb() != right.GetPixel(x, y).ToArgb())
                        throw new Exception("The executable icon differs from the selected phantom-edges artwork.");
        }
    }

    [STAThread]
    public static void Main(string[] args)
    {
        CheckReleaseIcon(Path.GetFullPath(args[0]));
        var rules = WorkbookRules.Load(Path.GetFullPath("settings.xlsx"));
        Reference = rules.Match("%REF");
        Phantom = rules.Match("%UC");
        TestTagGrid(rules);
        TestKeyLayout();
        TestInstances();
        Check(Reference != null && rules.Match(null, "", "NOTE (%ref)", null) == Reference, "Read prefix");
        Check(Phantom != null && rules.Match("%REF", "PART\r\n%UC.") == Phantom, "Combined markers");
        Check(rules.Match("", "", "", "%uc") == Phantom, "Read suffix");
        Check(rules.Match("%%UC", "%REF_ONLY", "%UCS", "%REFERENCE") == null, "Ignore unrelated tokens");
        var a = new Member(7, true, false, "Visible");
        var b = new Member(7, false, true, "Custom");
        var part = new Member(1, false, false, "", a, b);
        var other = new Member(1, true, false, "Visible");
        var nested = new Member(0, false, false, "", part, other);
        using (var scope = new ComScope())
        {
            Check(ReferenceEquals(Engine.OwningPart(a, scope), part), "Find exact part in subassembly");
            Check(ReferenceEquals(Engine.OwningPart(part, scope), part), "Direct part target");
            bool skipped = false;
            try { Engine.OwningPart(nested, scope); }
            catch (InvalidOperationException) { skipped = true; }
            Check(skipped, "Reject assembly-only target");
        }
        b.RejectPhantom = true;
        bool rejected = false;
        try { DisplaySettings.Apply(new[] { part }, Phantom); }
        catch (InvalidOperationException) { rejected = true; }
        Check(rejected && a.DeriveDisplayAsReferenceFromAsm && !a.DisplayAsReference &&
            a.VisibleEdgeStyleName == "Visible", "Restore partially edited first body");
        Check(!b.DeriveDisplayAsReferenceFromAsm && b.DisplayAsReference && b.VisibleEdgeStyleName == "Custom",
            "Restore mixed original settings");

        Check(DisplaySettings.Apply(new[] { part }, Reference), "Apply reference override");
        Check(!a.DeriveDisplayAsReferenceFromAsm && !b.DeriveDisplayAsReferenceFromAsm &&
            a.DisplayAsReference && b.DisplayAsReference, "Explicit reference on all bodies");
        Check(a.VisibleEdgeStyleName == "VisibleReference" && b.VisibleEdgeStyleName == "VisibleReference", "REF uses the workbook style");
        b.RejectPhantom = false;
        Check(DisplaySettings.Apply(new[] { part }, Phantom) && a.VisibleEdgeStyleName == "Phantom" &&
            b.VisibleEdgeStyleName == "Phantom", "Apply Phantom across occurrence");
        int writes = part.Writes + a.Writes + b.Writes;
        Check(!DisplaySettings.Apply(new[] { part }, Phantom) &&
            writes == part.Writes + a.Writes + b.Writes, "Rerun makes no redundant edits");
        Check(DisplaySettings.Apply(new[]{part}, rules.Match("%HID")) && a.DeriveDisplayAsReferenceFromAsm &&
            !a.DisplayAsReference && a.VisibleEdgeStyleName == "Visible" && a.ShowHiddenEdges &&
            a.HiddenEdgeStyleName == "Hidden" && a.ShowEdgesHiddenByOtherParts, "HID applies all workbook settings");
        Check(DisplaySettings.Apply(new[]{part}, rules.Match("%NORM")) && a.DeriveDisplayAsReferenceFromAsm &&
            !a.ShowHiddenEdges && !a.ShowEdgesHiddenByOtherParts, "NORM clears the two HID checkboxes");
        var plane = new Member(8,true,false,"Visible") { DisplayPart = false };
        var hiddenPart = new Member(1,false,false,"", a, plane);
        a.DisplayPart = false;
        DisplaySettings.Apply(new[]{hiddenPart}, Phantom);
        Check(a.DisplayPart && !plane.DisplayPart, "Show reveals the part without turning on its hidden reference planes");
        var off = new DisplayRule {Tag="%OFF", VisibleStyle="", HiddenStyle="", Show=false};
        DisplaySettings.Apply(new[]{hiddenPart}, off);
        Check(!a.DisplayPart && !plane.DisplayPart && a.VisibleEdgeStyleName == "Phantom", "Blank Show and visible style");
        Check(other.Writes == 0, "Sibling occurrence untouched");
        TestSectionSegments();
        Console.WriteLine("{0} checks passed.", count);
    }

    private static void TestTagGrid(WorkbookRules workbook)
    {
        var home = new Engine.ViewPlan { Sheet = "Assembly", Index = 1, Description = "Principal" };
        var detail = new Engine.ViewPlan { Sheet = "Details", Index = 1, Description = "Detail" };
        var section = new Engine.ViewPlan { Sheet = "Assembly", Index = 2, Description = "Section" };
        var other = new Engine.ViewPlan { Sheet = "Details", Index = 2, Description = "Different assembly" };
        home.AssemblyKey = detail.AssemblyKey = section.AssemblyKey = "Assembly";
        var local = new Engine.Target { Source = home, Key = "body:1", PartName = "body.par:1", ModelFile = @"C:\job\body.par", Rule = Reference };
        var samePart = new Engine.Target { Source = detail, Key = "body:1", PartName = "body.par:1", ModelFile = local.ModelFile, Rule = Phantom };
        var otherPart = new Engine.Target { Source = detail, Key = "body:2", PartName = "body.par:2", ModelFile = local.ModelFile, Rule = Phantom };
        home.Targets.Add(local);
        detail.Targets.AddRange(new [] { samePart, otherPart });
        var sources = new [] { local, samePart, otherPart };
        home.FindAvailable(sources);
        section.FindAvailable(sources);
        detail.FindAvailable(sources);
        Check(home.Available.SetEquals(new [] { otherPart }) && detail.Available.Count == 0,
            "Availability excludes local matches and offers additional occurrences");
        section.Selected.Add(local);
        Check(section.Candidates(sources).SequenceEqual(new [] { local }), "Selecting one tag excludes other tags");
        home.Selected.Add(otherPart);
        Check(Engine.Winner(home, home.Candidates(sources).Where(t => t.Key == local.Key)) == local,
            "A selected import cannot displace a local leader");
        home.Selected.Clear();
        section.Selected.Clear();
        var views = new List<Engine.ViewPlan> { home, detail, section, other };
        local.ParentAssembly = new Engine.Target { Source = home, Key = "sub:1", Rule = Reference,
            PartName = "chuck.asm:1", ModelFile = @"C:\job\chuck.asm", IsAssembly = true };
        using (var form = new ViewPicker(views, sources.ToList(), workbook, null))
        {
            var grid = (DataGridView)form.Controls.Find("DrawingViews", true)[0];
            var key = (TagKey)form.Controls.Find("TagKey", true)[0];
            Check(grid.Rows.Count == 9 && (string)grid.Rows[3].Cells[0].Value == "Assembly" &&
                grid.Rows[4].Tag == home && grid.Rows[5].Tag == section && (string)grid.Rows[6].Cells[0].Value == "Details" &&
                grid.Rows[7].Tag == detail && grid.Rows[8].Tag == other, "Views grouped by sheet even with repeated view indices");
            Check((string)grid.Rows[4].Cells["%REF"].Value == "Local" && grid.Rows[4].Cells["%UC (2)"] is DataGridViewCheckBoxCell &&
                !(grid.Rows[8].Cells["%UC (2)"] is DataGridViewCheckBoxCell), "Local, eligible and unavailable tag cells");
            Check((string)grid.Rows[0].Cells["%UC (1)"].Value == samePart.PartName && (string)grid.Rows[0].Cells["%UC (2)"].Value == otherPart.PartName &&
                (string)grid.Rows[2].Cells["%UC (1)"].Value == ViewPicker.LeaderOnly, "Each duplicated tag gets its own column and scope");
            grid.Rows[2].Cells["%UC (2)"].Value = ViewPicker.AllInstances;
            Check(otherPart.AllInstances && !samePart.AllInstances && !local.AllInstances, "Scope control is independent for each part");
            grid.Rows[2].Cells["%REF"].Value = ViewPicker.AllInstances;
            Check(grid.Rows[7].Cells["%REF"] is DataGridViewCheckBoxCell, "Broader scope permits copying to locally overridden views");
            grid.Rows[2].Cells["%REF"].Value = ViewPicker.LeaderOnly;
            Check(!(grid.Rows[7].Cells["%REF"] is DataGridViewCheckBoxCell), "Leader-only restores the original view eligibility");
            var level = (DataGridViewComboBoxCell)grid.Rows[1].Cells["%REF"];
            Check((string)level.Value == "Part", "Part is the default target");
            level.Value = level.Items[1];
            Check(local.Effective == local.ParentAssembly && grid.Rows[7].Cells["%REF"] is DataGridViewCheckBoxCell,
                "Subassembly changes target identity and refreshes the other views");
            Check(grid.Columns.Count == 4 && !grid.Columns.Contains("%HID") && !grid.Columns.Contains("%NORM"),
                "Unused tags do not get view checkboxes");
            Check(key.Controls.Cast<Control>().Select(entry => entry.Name)
                .SequenceEqual(workbook.InColumnOrder.Select(rule => rule.Tag)), "All workbook tags appear once in workbook order");
            Check(key.Controls.Cast<Control>().Select(entry => entry.Controls["Description"].Text)
                .SequenceEqual(workbook.InColumnOrder.Select(rule => rule.KeyText)), "Unused and detected tags have their workbook descriptions");
            // Exercise the frozen view column and a horizontally scrolled set of
            // callouts. Compare native screen coordinates across the two panels.
            form.ShowInTaskbar = false;
            form.Opacity = 0;
            form.Show();
            form.ClientSize = new Size(540, 430);
            grid.FirstDisplayedScrollingColumnIndex = grid.Columns.Count - 1;
            int last = grid.Columns.Count - 1;
            var pair = form.Controls.Find("SelectAll" + last, true)[0].Parent;
            var column = grid.GetColumnDisplayRectangle(last, false);
            var pairCenter = pair.PointToScreen(new Point(pair.Width / 2, 0));
            var columnCenter = grid.PointToScreen(new Point(column.Left + column.Width / 2, grid.Height));
            Check(grid.HorizontalScrollingOffset > 0 && Math.Abs(pairCenter.X - columnCenter.X) <= 2 &&
                pairCenter.Y >= columnCenter.Y, String.Format("Column buttons stay centered after scrolling by {0}: button {1}, column {2}, bounds {3}",
                    grid.HorizontalScrollingOffset, pairCenter, columnCenter, column));
            Check(key.Controls.Cast<Control>().All(entry => key.ClientRectangle.Contains(entry.Bounds)),
                "Resizing the review window keeps the entire workbook key visible");
            var second = grid.Columns["%UC (2)"];
            ((Button)form.Controls.Find("SelectAll" + second.Index, true)[0]).PerformClick();
            Check(grid.Rows.Cast<DataGridViewRow>().SelectMany(row => row.Cells.Cast<DataGridViewCell>())
                .OfType<DataGridViewCheckBoxCell>().All(cell => Object.Equals(cell.Value, cell.ColumnIndex == second.Index)),
                "Select all checks only eligible views for this occurrence across sheets");
            ((Button)form.Controls.Find("SelectAll1", true)[0]).PerformClick();
            ((Button)form.Controls.Find("Clear" + second.Index, true)[0]).PerformClick();
            Check(grid.Rows.Cast<DataGridViewRow>().SelectMany(row => row.Cells.Cast<DataGridViewCell>())
                .OfType<DataGridViewCheckBoxCell>().All(cell => Object.Equals(cell.Value, cell.ColumnIndex == 1)),
                "Clearing one occurrence preserves the checked views in the other column");
        }
        using (var empty = new ViewPicker(views, new List<Engine.Target>(), workbook, null))
        {
            var grid = (DataGridView)empty.Controls.Find("DrawingViews", true)[0];
            var key = (TagKey)empty.Controls.Find("TagKey", true)[0];
            Check(grid.Columns.Count == 1 && key.Controls.Count == workbook.InColumnOrder.Count(),
                "Untagged drawing shows the full key and no destination checkboxes");
            Check(((PictureBox)key.Controls["%REF"].Controls["Example"]).Image != null, "The REF example appears even without a REF callout");
            Check(((PictureBox)key.Controls["%HID"].Controls["Example"]).Image != null, "The supplied HID example appears on an untagged drawing");
        }
        var duplicate = new Engine.Target { Source = detail, Rule = Phantom, Key = otherPart.Key,
            PartName = otherPart.PartName, ModelFile = otherPart.ModelFile };
        var detached = new Engine.Target { Rule = Reference, Label = "Sheet 1, callout 4" };
        detail.Targets.Add(duplicate);
        var repeated = new List<Engine.Target> { detached, otherPart, duplicate };
        section.FindAvailable(repeated.Where(t => t.Source != null));
        section.Selected.Add(duplicate);
        Check(section.Candidates(repeated).Single() == duplicate, "Identical tag and occurrence retain independent callout selection");
        using (var form = new ViewPicker(views, repeated, workbook, null))
        {
            var grid = (DataGridView)form.Controls.Find("DrawingViews",true)[0];
            Check(!form.Controls.Find("SelectAll1", true)[0].Enabled && !form.Controls.Find("Clear1", true)[0].Enabled,
                "Unresolved callouts have no eligible views for their buttons");
            Check((string)grid.Rows[0].Cells["%REF"].Value == "Unresolved leader" &&
                !(grid.Rows[0].Cells["%REF"] is DataGridViewComboBoxCell) &&
                grid.Columns["%UC (1)"].Tag == otherPart && grid.Columns["%UC (2)"].Tag == duplicate,
                "Detached and identical callouts retain separate columns");
        }
        Check(workbook.Matches("%UC %REF", "%UC").Count() == 3, "Keep every tag occurrence from the callout fields");
        Check(Reference.KeyText.Contains("VisibleReference") && Phantom.KeyText.Contains("Phantom") &&
            workbook.Match("%HID").KeyText.Contains("behind other parts") && workbook.Match("%NORM").KeyText.Contains("visible edges only"),
            "Key describes the four supplied workbook configurations");
    }

    private static void TestKeyLayout()
    {
        var rules = Enumerable.Range(1, 12).Select(i => new DisplayRule { Tag = "%TEST" + i,
            Description = "Show visible and hidden edges, including edges hidden by other parts." }).ToList();
        using (var picture = new Bitmap(90, 140))
        using (var key = new TagKey(rules, rule => picture, SystemFonts.MessageBoxFont, delegate { }))
        {
            foreach (var available in new[] { new Size(780, 360), new Size(1220, 440) })
            {
                int height = key.RequiredHeight(available.Width, available.Height);
                key.Size = new Size(available.Width, height);
                key.PerformLayout();
                var entries = key.Controls.Cast<Control>().ToList();
                Check(height <= available.Height && entries.Count == rules.Count &&
                    entries.All(entry => key.ClientRectangle.Contains(entry.Bounds) &&
                        entry.Controls.Cast<Control>().All(c => entry.ClientRectangle.Contains(c.Bounds))),
                    String.Format("All 12 examples and descriptions fit at {0} pixels wide (required {1}, available {2})",
                        available.Width, height, available.Height));
                Check(entries.All(entry => entries.All(other => entry == other || !entry.Bounds.IntersectsWith(other.Bounds))) &&
                    entries.All(entry => { var label = entry.Controls["Description"];
                        return label.Height >= label.GetPreferredSize(new Size(label.Width, 0)).Height; }),
                    "Tag key entries do not overlap or clip wrapped descriptions at " + available.Width);
            }
        }

        using (var picture = new Bitmap(176, 112))
        using (var key = new TagKey(rules.Take(4), rule => picture, SystemFonts.MessageBoxFont, delegate { }))
        {
            foreach (int width in new[] { 500, 884, 1550 })
            {
                key.Size = new Size(width, key.RequiredHeight(width, 340));
                key.PerformLayout();
                var cells = key.Controls.Cast<Control>().ToArray();
                var first = cells[0].Bounds;
                Check(first.Left == 1 && first.Top == 1 &&
                    cells[1].Top == first.Top && cells[1].Left == first.Right + 1 &&
                    cells[2].Left == first.Left && cells[2].Top == first.Bottom + 1 &&
                    cells[3].Left == cells[1].Left && cells[3].Top == cells[2].Top &&
                    cells[3].Right == key.Width - 1 && cells[3].Bottom == key.Height - 1,
                    "Four workbook tags occupy a bordered 2-by-2 grid at width " + width);
                using (var snapshot = new Bitmap(key.Width, key.Height))
                {
                    key.DrawToBitmap(snapshot, key.ClientRectangle);
                    int line = SystemColors.ControlDark.ToArgb();
                    Check(snapshot.GetPixel(0, 0).ToArgb() == line &&
                        snapshot.GetPixel(first.Right, first.Height / 2).ToArgb() == line &&
                        snapshot.GetPixel(first.Width / 2, first.Bottom).ToArgb() == line &&
                        snapshot.GetPixel(key.Width - 1, key.Height - 1).ToArgb() == line,
                        "Shared horizontal and vertical grid lines are visible at width " + width);
                }
            }
        }
    }

    private static void TestInstances()
    {
        Member first, second, alternate;
        var root = Root(out first);
        var secondRoot = Root(out second);
        var alternateRoot = Root(out alternate);
        alternateRoot.IsAlternatePosition = true;
        string file = @"C:\Hardware\body.par";
        foreach (Member r in new [] { root, secondRoot, alternateRoot })
        {
            foreach (Member sub in r.ModelMembers)
                foreach (Member m in sub.ModelMembers) m.FileName = file;
            // A different file with the same display name in another directory.
            r.ModelMembers[1].ModelMembers.Add(new Member(1, true, false, "Visible") {
                ImmediateParent = r.ModelMembers[1], FileName = @"C:\Other\body.par", ComponentName = "body.par:3", RoadMap = "/2/10/" });
        }
        var plan = new Engine.ViewPlan { View = new View { DrawingViewType = 8,
            ModelMembers = new Members { root, secondRoot, alternateRoot } } };
        using (var scope = new ComScope())
        {
            var inner = first.ImmediateParent;
            Check(SectionMembers.ContainingAssembly(first, scope) == inner && SectionMembers.ContainingAssembly(inner, scope) == null,
                "Only the nearest non-root assembly can be selected");
            string asmFile = @"C:\job\unit.asm";
            root.ModelMembers[0].FileName = inner.FileName = asmFile;
            secondRoot.ModelMembers[0].FileName = second.ImmediateParent.FileName = asmFile;
            string assemblyPosition;
            string assemblyKey = SectionMembers.OccurrenceKey(inner, scope, out assemblyPosition);
            var asmTarget = new Engine.Target { Source = plan, Member = inner, PartName = inner.ComponentName, Key = assemblyKey,
                Position = assemblyPosition, ModelFile = SectionMembers.ModelFile(inner, true), IsAssembly = true,
                AllInstances = true, Rule = Phantom };
            var both = SectionMembers.WithInstances(plan, new List<Engine.Target> { asmTarget }, scope, new Report());
            Check(both.Count == 2 && both.All(t => t.IsAssembly), "All instances matches the subassembly model, across cut roots");
            var asmSegments = SectionMembers.ForOccurrence(plan.View, inner, scope, true);
            string skipPosition;
            var skip = new HashSet<string>(new [] { SectionMembers.OccurrenceKey(first, scope, out skipPosition) });
            Check(DisplaySettings.Apply(asmSegments, Phantom, skip) && !DisplaySettings.Apply(asmSegments, Phantom, skip) &&
                inner.ModelMembers[0].VisibleEdgeStyleName == "Phantom" && second.ImmediateParent.ModelMembers[0].VisibleEdgeStyleName == "Phantom" &&
                first.VisibleEdgeStyleName == "Visible" && second.VisibleEdgeStyleName == "Visible" &&
                root.ModelMembers[0].ModelMembers[0].VisibleEdgeStyleName == "Visible",
                "Selected assembly applies through both cut segments, preserves explicit child and outside placement, reruns cleanly");
            string position;
            string key = SectionMembers.OccurrenceKey(first, scope, out position);
            var leader = new Engine.Target { Member = first, Source = plan, Rule = Phantom, Key = key, Position = position, ModelFile = file };
            var direct = new List<Engine.Target> { leader };
            Check(SectionMembers.WithInstances(plan, direct, scope, new Report()).Count == 1, "Default uses only the leader");
            leader.AllInstances = true;
            var all = SectionMembers.WithInstances(plan, direct, scope, new Report());
            Check(all.Count == 3 && all.Count(t => t.Expanded) == 2 && all.All(t => ((Member)t.Member).FileName == file),
                "All instances spans nested placements, excludes other files and positions, and counts cut roots once");
            var sibling = all.First(t => t.Expanded);
            var attached = new Engine.Target { Source = plan, Rule = Reference, Key = sibling.Key };
            Check(Engine.Winner(plan, new [] { sibling, attached }) == attached, "An explicit leader wins over an expanded instance");
            first.FileName = "body.par";
            Check(SectionMembers.ModelFile(first) == null, "A basename alone cannot identify repeated parts");
        }
    }

    private static Member Root(out Member part)
    {
        part = new Member(1, true, false, "Visible") { RoadMap = "/2/9/", ComponentName = "body.par:1" };
        var repeated = new Member(1, true, false, "Visible") { RoadMap = "/2/8/", ComponentName = "body.par:2" };
        var inner = new Member(0, false, false, "", repeated, part) { RoadMap = "/2/", ComponentName = "unit.asm:2" };
        var otherPart = new Member(1, true, false, "Visible") { RoadMap = "/1/9/", ComponentName = "body.par:1" };
        var otherInner = new Member(0, false, false, "", otherPart) { RoadMap = "/1/", ComponentName = "unit.asm:1" };
        return new Member(0, false, false, "", otherInner, inner) { FileName = "assembly.asm" };
    }

    private static void TestSectionSegments()
    {
        Member first, attached, third, alternate;
        var view = new View { DrawingViewType = 8, ModelMembers = new Members {
            Root(out first), Root(out attached), Root(out third), Root(out alternate) } };
        view.ModelMembers[3].IsAlternatePosition = true;
        first.ImmediateParent.ModelMembers.Reverse();
        using (var scope = new ComScope())
        {
            var targets = SectionMembers.ForOccurrence(view, attached, scope);
            Check(targets.Count == 3 && targets[0] == first && targets[1] == attached && targets[2] == third,
                "Resolve the leader occurrence in every cut segment across reordered nested assemblies");
            DisplaySettings.Apply(new[] { attached }, Reference);
            int attachedWrites = attached.Writes;
            third.VisibleEdgeStyleName = "Custom";
            Check(DisplaySettings.Apply(targets, Reference) && attached.Writes == attachedWrites &&
                first.DisplayAsReference && third.DisplayAsReference && third.VisibleEdgeStyleName == "VisibleReference",
                "Repair missing segments of an existing REF and apply the workbook edge style");
            third.RejectPhantom = true;
            bool rejected = false;
            try { DisplaySettings.Apply(targets, Phantom); }
            catch (InvalidOperationException) { rejected = true; }
            Check(rejected && first.VisibleEdgeStyleName == "VisibleReference" && attached.VisibleEdgeStyleName == "VisibleReference" &&
                third.VisibleEdgeStyleName == "VisibleReference", "Roll back other segments if one rejects the change");
            third.RejectPhantom = false;
            Check(DisplaySettings.Apply(targets, Phantom) && !DisplaySettings.Apply(targets, Phantom) &&
                first.VisibleEdgeStyleName == "Phantom" && third.VisibleEdgeStyleName == "Phantom" &&
                attached.VisibleEdgeStyleName == "Phantom" && alternate.Writes == 0, "UC across segments and rerun");

            view.DrawingViewType = 1;
            var principal = SectionMembers.ForOccurrence(view, attached, scope);
            Check(principal.Count == 1 && principal[0] == attached, "Principal view uses only the attached occurrence");
            view.DrawingViewType = 4;
            third.RoadMap = "/not-the-same-occurrence/";
            bool missing = false;
            try { SectionMembers.ForOccurrence(view, attached, scope); }
            catch (InvalidOperationException) { missing = true; }
            Check(missing, "Report a missing segment occurrence before writing");
            third.RoadMap = attached.RoadMap;
            third.ImmediateParent.ModelMembers[0].RoadMap = third.RoadMap;
            bool ambiguous = false;
            try { SectionMembers.ForOccurrence(view, attached, scope); }
            catch (InvalidOperationException) { ambiguous = true; }
            Check(ambiguous, "Reject an ambiguous native occurrence path");

            Member remotePart;
            var remoteRoot = Root(out remotePart);
            var remote = new View { DrawingViewType = 1, ModelMembers = new Members { remoteRoot } };
            var remoteTargets = SectionMembers.ForOccurrence(remote, attached, scope, true);
            Check(remoteTargets.Count == 1 && remoteTargets[0] == remotePart, "Resolve an untagged single-root destination");
            int sourceWrites = attached.Writes;
            DisplaySettings.Apply(remoteTargets, Reference);
            Check(remotePart.DisplayAsReference && attached.Writes == sourceWrites &&
                remotePart.ImmediateParent.ModelMembers[0].Writes == 0, "Change only the matched destination occurrence");
            remoteRoot.IsAlternatePosition = true;
            bool wrongPosition = false;
            try { SectionMembers.ForOccurrence(remote, attached, scope, true); }
            catch (InvalidOperationException) { wrongPosition = true; }
            Check(wrongPosition, "Do not propagate to another assembly position");

            var local = new Engine.ViewPlan();
            var external = new Engine.ViewPlan();
            var specific = new Engine.Target { Source = local, Rule = Reference };
            var higher = new Engine.Target { Source = external, Rule = Phantom };
            Check(Engine.Winner(local, new[] { higher, specific }) == specific, "Destination's own tag takes precedence");
            Check(Engine.Winner(new Engine.ViewPlan(), new[] { higher, specific }) == higher, "Imported tags use workbook precedence");
        }
    }
}
