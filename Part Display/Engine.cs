using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Hammill.Automation;

namespace PartDisplay
{
    // The SDK uses an IDispatch** for the attached entity. A dynamic out object
    // would marshal a VARIANT* instead and lose the native leader connection.
    [ComImport, Guid("4A603C12-E750-11CE-BB40-080036776C02"), InterfaceType(ComInterfaceType.InterfaceIsIDispatch)]
    internal interface IBalloonTerminator
    {
        [DispId(27)] void GetTerminator([MarshalAs(UnmanagedType.IDispatch)] out object entity,
            out double x, out double y, out double z, [MarshalAs(UnmanagedType.VariantBool)] out bool keyPoint);
    }

    internal sealed class Report
    {
        internal int Tagged, Changed, Already;
        internal string SettingsPath;
        internal readonly List<string> Details = new List<string>();
        internal readonly List<string> Issues = new List<string>();

        public override string ToString()
        {
            var lines = new List<string> { String.Format(
                "Tagged callouts: {0}     Applied: {1}     Already set: {2}     Review: {3}",
                Tagged, Changed, Already, Issues.Count), "Settings: " + SettingsPath, "" };
            lines.AddRange(Details);
            lines.AddRange(Issues);
            if (Changed > 0) lines.Add("\r\nReview the draft and save it in Solid Edge.");
            return String.Join("\r\n", lines);
        }
    }

    internal static class Engine
    {
        private const int GraphicReference = -768828720; // SolidEdgeFramework.igReference

        internal sealed class Target
        {
            internal object Member;
            internal string Label, Key, PartName, ModelFile, Position;
            internal bool AllInstances, Expanded;
            internal Target ParentAssembly;
            internal bool UseAssembly, IsAssembly;
            internal Target Effective { get { return UseAssembly && ParentAssembly != null ? ParentAssembly : this; } }
            internal ViewPlan Source;
            internal DisplayRule Rule;
        }

        internal sealed class ViewPlan
        {
            internal object View;
            internal string Label, AssemblyKey;
            internal readonly List<Target> Targets = new List<Target>();
            internal bool Changed;
            public string Sheet { get; internal set; }
            public int Index { get; internal set; }
            public string Description { get; internal set; }
            public string Model { get; internal set; }
            internal readonly HashSet<Target> Available = new HashSet<Target>();
            internal readonly HashSet<Target> Selected = new HashSet<Target>();

            internal void FindAvailable(IEnumerable<Target> sources)
            {
                // A local leader already decides this occurrence's display. A
                // checkbox is useful only if another occurrence can receive the tag.
                var localParts = new HashSet<string>(Targets.Select(t => t.Effective.Key), StringComparer.OrdinalIgnoreCase);
                Available.Clear();
                Available.UnionWith(sources.Where(t => t.Source != this && (t.Effective.AllInstances || !localParts.Contains(t.Effective.Key))));
            }

            internal IEnumerable<Target> Candidates(IEnumerable<Target> sources)
            {
                return Targets.Concat(sources.Where(t => Selected.Contains(t) && Available.Contains(t))).Select(t => t.Effective);
            }
        }

        internal static Report Run(object draft, Func<List<ViewPlan>, List<Target>, string, bool> selectViews)
        {
            WorkbookRules rules = WorkbookRules.LoadInstalled();
            var report = new Report { SettingsPath = rules.PathName };
            var views = new List<ViewPlan>();
            var detected = new List<Target>();
            // Keep model members alive until all callouts are resolved. Updating
            // a parent view can regenerate projected geometry in dependent views.
            using (var owned = new ComScope())
            {
                dynamic sheets = owned.Own(((dynamic)draft).Sheets);
                int sheetCount = sheets.Count;
                for (int si = 1; si <= sheetCount; si++)
                using (var sheetScope = new ComScope())
                {
                    string label = "Sheet " + si;
                    try
                    {
                        dynamic sheet = sheetScope.Own(sheets.Item(si));
                        if ((int)sheet.SectionType != 0) continue; // igWorkingSection
                        label = sheet.Name;
                        var sheetViews = new Dictionary<int, ViewPlan>();
                        dynamic drawings = sheetScope.Own(sheet.DrawingViews);
                        int viewCount = drawings.Count;
                        for (int v = 1; v <= viewCount; v++)
                        {
                            try
                            {
                                dynamic view = owned.Own(drawings.Item(v));
                                int index = view.Index;
                                var plan = new ViewPlan { View = view, Sheet = label, Index = index,
                                    Label = label + ", view " + index, Description = "View " + index, Model = "" };
                                sheetViews.Add(index, plan);
                                views.Add(plan);
                                ReadView(plan, sheetScope);
                            }
                            catch (Exception error) { report.Issues.Add(label + ", drawing view " + v + " - " + error.Message); }
                        }
                        dynamic notes = sheetScope.Own(sheet.Balloons);
                        int count = notes.Count;
                        for (int i = 1; i <= count; i++)
                        using (var noteScope = new ComScope())
                        {
                            string noteLabel = label + ", callout " + i;
                            try
                            {
                                dynamic note = noteScope.Own(notes.Item(i));
                                if ((int)note.Callout == 0) continue;
                                var markers = rules.Matches((string)note.BalloonText, (string)note.BalloonTextLower,
                                    (string)note.BalloonTextPrefix, (string)note.BalloonTextSuffix).ToList();
                                if (markers.Count == 0) continue;
                                report.Tagged++;
                                foreach (var rule in markers)
                                {
                                    var target = new Target { Rule = rule, Label = noteLabel };
                                    detected.Add(target); // Detached tags still appear in the review, with no selectable destinations.
                                    try { Resolve((object)note, target, i, sheetViews, owned); }
                                    catch (Exception error) { report.Issues.Add(noteLabel + " " + rule.Tag + " - " + error.Message); }
                                }
                            }
                            catch (Exception error) { report.Issues.Add(noteLabel + " - " + error.Message); }
                        }
                    }
                    catch (Exception error) { report.Issues.Add(label + " - " + error.Message); }
                }

                var sources = Sources(views);
                foreach (ViewPlan plan in views)
                    plan.FindAvailable(sources[plan.AssemblyKey]);

                // The review above only reads the draft. Cancel and the window's
                // close button exit before any member setters or view updates.
                if (!selectViews(views, detected.OrderBy(t => t.Rule.Column).ToList(), Path.GetDirectoryName(rules.PathName))) return null;
                var knownStyles = new Dictionary<string,bool>(StringComparer.OrdinalIgnoreCase);
                foreach (ViewPlan plan in views)
                {
                    ApplyView(draft, plan, plan.Candidates(sources[plan.AssemblyKey]), knownStyles, report);
                }
                foreach (ViewPlan plan in views)
                {
                    if (!plan.Changed) continue;
                    try { ((dynamic)plan.View).Update(); }
                    catch (Exception error) { report.Issues.Add(plan.Label + " - update this view in Solid Edge. " + error.Message); }
                }
            }
            return report;
        }

        internal static ILookup<string,Target> Sources(List<ViewPlan> views)
        {
            return views.Where(v => v.AssemblyKey != null).SelectMany(v => v.Targets)
                .ToLookup(t => t.Source.AssemblyKey, StringComparer.OrdinalIgnoreCase);
        }

        private static void ReadView(ViewPlan plan, ComScope scope)
        {
            dynamic view = plan.View;
            string[] types = { "View", "Principal", "Isometric", "Auxiliary", "Section", "Detail",
                "Isometric section", "User view", "Revolved section", "Broken view", "Nailboard" };
            int type = view.DrawingViewType;
            string kind = type >= 0 && type < types.Length ? types[type] : "View";
            plan.Description = plan.Index + "   " + kind;
            string caption = null;
            // Captions are optional, including for converted view types.
            try { caption = view.CaptionDisplayedTextPrimary; }
            catch (COMException) { }
            if (!String.IsNullOrWhiteSpace(caption)) plan.Description += "   " + caption.Trim().Replace("\r", " ").Replace("\n", " ");
            dynamic link = scope.Own(view.ModelLink);
            if (link == null) return;
            string file = link.FileName;
            plan.Model = Path.GetFileName(file);
            if ((int)link.ModelType != 1) return;
            // Absolute model links can identify the same assembly across sheets.
            // For unresolved/relative paths use the draft's native link index;
            // two different assemblies can have identical filenames and road maps.
            string identity;
            if (!String.IsNullOrEmpty(file) && Path.IsPathRooted(file)) identity = Path.GetFullPath(file);
            else
            {
                int index = link.IndexReference;
                if (index <= 0) return;
                identity = "link:" + index;
            }
            plan.AssemblyKey = identity + "\t" + ((bool)link.IsAssemblyFamilyMember ? (string)link.AssemblyFamilyMemberName : "");
        }

        internal static Target Winner(ViewPlan plan, IEnumerable<Target> candidates)
        {
            // A callout drawn specifically in the destination view keeps its
            // local intent. Within either tier the workbook's rightmost tag wins.
            return candidates.OrderBy(t => t.Expanded).ThenByDescending(t => t.Source == plan).ThenByDescending(t => t.Rule.Column).First();
        }

        private static void ApplyView(object draft, ViewPlan plan, IEnumerable<Target> candidates,
            Dictionary<string,bool> knownStyles, Report report)
        {
            using (var instances = new ComScope())
            {
                var direct = candidates.ToList();
                List<Target> targets;
                try { targets = SectionMembers.WithInstances(plan, direct, instances, report); }
                catch (Exception error)
                {
                    report.Issues.Add(plan.Label + " - could not enumerate all instances. " + error.Message);
                    targets = direct;
                }
                foreach (var group in targets.GroupBy(t => t.Key, StringComparer.OrdinalIgnoreCase))
                {
                    Target target = Winner(plan, group);
                    bool fromOther = !target.Expanded && target.Source != plan;
                    string label = fromOther ? plan.Label + ", " + target.PartName + " (from " + target.Label + ")" : target.Label;
                    try
                    {
                        CheckStyle(draft, target.Rule.VisibleStyle, knownStyles);
                        CheckStyle(draft, target.Rule.HiddenStyle, knownStyles);

                        bool changed;
                        using (var segments = new ComScope())
                        {
                            var members = SectionMembers.ForOccurrence(plan.View, target.Member, segments, fromOther);
                            // Where a selected assembly contains a more specific tagged
                            // occurrence, leave that entire branch to its own winner.
                            var excluded = target.IsAssembly ? new HashSet<string>(targets.Where(t =>
                                t.Key.StartsWith(target.Key + "\n", StringComparison.OrdinalIgnoreCase)).Select(t => t.Key),
                                StringComparer.OrdinalIgnoreCase) : null;
                            changed = DisplaySettings.Apply(members, target.Rule, excluded);
                        }
                        if (changed) { plan.Changed = true; report.Changed++; }
                        else report.Already++;
                        string others = String.Join(", ", group.Where(t => t.Rule != target.Rule).Select(t => t.Rule.Tag).Distinct());
                        report.Details.Add(label + "  " + target.Rule.Tag + (changed ? "  (updated)" : "  (already set)") +
                            (others.Length == 0 ? "" : " takes precedence over " + others));
                    }
                    catch (Exception error) { report.Issues.Add(label + " - " + error.Message); }
                }
            }
        }

        private static void CheckStyle(object draft, string name, Dictionary<string,bool> known)
        {
            if (name.Length == 0) return;
            bool exists;
            if (!known.TryGetValue(name, out exists))
            using (var scope = new ComScope())
            {
                try
                {
                    dynamic styles = scope.Own(((dynamic)draft).LinearStyles);
                    dynamic style = scope.Own(styles.Item(name));
                    exists = String.Equals((string)style.Name, name, StringComparison.OrdinalIgnoreCase);
                }
                catch (COMException) { exists = false; }
                known[name] = exists;
            }
            if (!exists) throw new InvalidOperationException("The draft has no edge style named " + name + ".");
        }

        private static void Resolve(object note, Target target, int noteIndex, Dictionary<int, ViewPlan> views, ComScope owned)
        {
            if (!(bool)((dynamic)note).IsTerminatorAttachedToEntity)
                throw new InvalidOperationException("The leader is detached.");
            object entity;
            double x, y, z;
            bool keyPoint;
            ((IBalloonTerminator)note).GetTerminator(out entity, out x, out y, out z, out keyPoint);
            dynamic edge = owned.Own(entity);
            for (int depth = 0; edge != null && (int)edge.Type == GraphicReference; depth++)
            {
                if (depth >= 32) throw new InvalidOperationException("The graphical reference could not be resolved.");
                edge = owned.Own(edge.Object);
            }
            if (edge == null) throw new InvalidOperationException("The leader has no graphical target.");
            dynamic view = owned.Own(edge.DrawingView);
            dynamic link = owned.Own(view.ModelLink);
            if (link == null || (int)link.ModelType != 1) // igAssemblyLink
                throw new InvalidOperationException("The leader is outside an assembly view.");
            dynamic member = OwningPart((object)owned.Own(edge.ModelMember), owned);

            ViewPlan plan;
            if (!views.TryGetValue((int)view.Index, out plan))
                throw new InvalidOperationException("The leader's drawing view is unavailable.");
            string location = plan.Label + ", callout " + noteIndex + " - ";
            SetMember(target, member, plan, location, owned);
            plan.Targets.Add(target);
            dynamic parent = SectionMembers.ContainingAssembly(member, owned);
            if (parent != null)
            {
                var assembly = new Target { Rule = target.Rule, IsAssembly = true };
                SetMember(assembly, parent, plan, location, owned);
                target.ParentAssembly = assembly;
            }
        }

        private static void SetMember(Target target, dynamic member, ViewPlan plan, string location, ComScope owned)
        {
            string position;
            target.Key = SectionMembers.OccurrenceKey(member, owned, out position);
            target.Position = position;
            target.ModelFile = SectionMembers.ModelFile(member, target.IsAssembly);
            target.Member = member;
            target.Source = plan;
            target.PartName = member.ComponentName;
            target.Label = location + target.PartName;
        }

        internal static object OwningPart(object first, ComScope owned)
        {
            dynamic member = first;
            for (int depth = 0; member != null && depth < 64; depth++)
            {
                int kind = member.ComponentType;
                if (kind == 1 || kind == 4 || kind == 6) return member; // Part, weld part, sheet metal
                if (kind == 0) break; // An assembly-level graphic identifies no particular part.
                member = owned.Own(member.ImmediateParent);
            }
            throw new InvalidOperationException("The leader does not identify a part occurrence.");
        }
    }
}
