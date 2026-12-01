using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Hammill.Automation;

namespace CalloutPartDisplay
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

        private sealed class Target
        {
            internal object Member;
            internal string Label, Key;
            internal DisplayRule Rule;
        }

        private sealed class ViewPlan
        {
            internal object View;
            internal string Label;
            internal readonly List<Target> Targets = new List<Target>();
            internal bool Changed;
        }

        internal static Report Run(object draft)
        {
            WorkbookRules rules = WorkbookRules.LoadInstalled();
            var report = new Report { SettingsPath = rules.PathName };
            var views = new Dictionary<string, ViewPlan>(StringComparer.Ordinal);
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
                                DisplayRule rule = rules.Match((string)note.BalloonText, (string)note.BalloonTextLower,
                                    (string)note.BalloonTextPrefix, (string)note.BalloonTextSuffix);
                                if (rule == null) continue;
                                report.Tagged++;
                                Resolve((object)note, rule, label, i, views, owned);
                            }
                            catch (Exception error) { report.Issues.Add(noteLabel + " - " + error.Message); }
                        }
                    }
                    catch (Exception error) { report.Issues.Add(label + " - " + error.Message); }
                }

                var knownStyles = new Dictionary<string,bool>(StringComparer.OrdinalIgnoreCase);
                foreach (ViewPlan plan in views.Values)
                foreach (var group in plan.Targets.GroupBy(t => t.Key, StringComparer.OrdinalIgnoreCase))
                {
                    // Different leaders can return different COM wrappers for
                    // the same occurrence. Apply the rightmost column once to
                    // prevent contradictory styles from toggling it on reruns.
                    Target target = group.OrderByDescending(t => t.Rule.Column).First();
                    try
                    {
                        CheckStyle(draft, target.Rule.VisibleStyle, knownStyles);
                        CheckStyle(draft, target.Rule.HiddenStyle, knownStyles);

                        bool changed;
                        using (var segments = new ComScope())
                        {
                            var members = SectionMembers.ForOccurrence(plan.View, target.Member, segments);
                            changed = DisplaySettings.Apply(members, target.Rule);
                        }
                        if (changed) { plan.Changed = true; report.Changed++; }
                        else report.Already++;
                        string others = String.Join(", ", group.Where(t => t.Rule != target.Rule).Select(t => t.Rule.Tag).Distinct());
                        report.Details.Add(target.Label + "  " + target.Rule.Tag + (changed ? "  (updated)" : "  (already set)") +
                            (others.Length == 0 ? "" : " takes precedence over " + others));
                    }
                    catch (Exception error) { report.Issues.Add(target.Label + " - " + error.Message); }
                }

                foreach (ViewPlan plan in views.Values)
                {
                    if (!plan.Changed) continue;
                    try { ((dynamic)plan.View).Update(); }
                    catch (Exception error) { report.Issues.Add(plan.Label + " - update this view in Solid Edge. " + error.Message); }
                }
            }
            return report;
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

        private static void Resolve(object note, DisplayRule rule, string sheet, int noteIndex, Dictionary<string, ViewPlan> views, ComScope owned)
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

            string viewLabel = sheet + ", view " + (int)view.Index;
            ViewPlan plan;
            if (!views.TryGetValue(viewLabel, out plan))
            {
                plan = new ViewPlan { View = view, Label = viewLabel };
                views.Add(viewLabel, plan);
            }
            plan.Targets.Add(new Target { Member = member, Rule = rule, Key = SectionMembers.OccurrenceKey(member, owned),
                Label = viewLabel + ", callout " + noteIndex + " - " + (string)member.ComponentName });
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
