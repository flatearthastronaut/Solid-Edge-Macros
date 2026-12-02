using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Hammill.Automation;

namespace PartDisplay
{
    internal static class SectionMembers
    {
        private static string Position(dynamic root)
        {
            return (string)root.FileName + "\t" + (bool)root.IsAlternatePosition + "\t" +
                (bool)root.IsPrimaryAlternatePosition + "\t" + (string)root.AlternatePositionMemberName;
        }

        internal static string OccurrenceKey(dynamic part, ComScope scope, out string position)
        {
            // Road maps identify individual placements, including repeated part
            // files. Section roots share this path; alternate positions also
            // require the native position identity from their root.
            var path = new Stack<string>();
            position = null;
            dynamic item = part;
            while (item != null)
            {
                if (path.Count >= 64) throw new InvalidOperationException("Invalid occurrence hierarchy.");
                path.Push((string)item.RoadMap + "\t" + (string)item.ComponentName);
                dynamic parent = scope.Own(item.ImmediateParent);
                if (parent == null)
                {
                    position = Position(item);
                    path.Push(position);
                }
                item = parent;
            }
            return String.Join("\n", path);
        }

        internal static object ContainingAssembly(dynamic part, ComScope scope)
        {
            dynamic member = scope.Own(part.ImmediateParent);
            for (int depth = 0; member != null && depth < 64; depth++)
            {
                dynamic parent = scope.Own(member.ImmediateParent);
                if (parent == null) return null; // The drawing's top-level assembly is never a containing subassembly.
                int kind = member.ComponentType;
                if (kind == 0 || kind == 3) return member;
                member = parent;
            }
            return null;
        }

        internal static string ModelFile(dynamic part, bool assembly = false)
        {
            // ModelMember.FileName can be just a basename. ModelNode gives the
            // referenced model path even for library fasteners on a UNC share.
            using (var scope = new ComScope())
            {
                string file = null;
                try
                {
                    dynamic node = scope.Own(part.ModelNode);
                    if (node != null) file = node.FileName;
                }
                catch (COMException) { } // An unresolved model can still have a usable member path.
                if (!FullPath(file))
                {
                    try { file = part.FileName; }
                    catch (COMException) { return null; }
                }
                if (!FullPath(file)) return null;
                // A container .asm does not uniquely identify an internal part.
                if (!assembly && String.Equals(Path.GetExtension(file), ".asm", StringComparison.OrdinalIgnoreCase)) return null;
                try { return Path.GetFullPath(file); }
                catch (ArgumentException) { return null; }
                catch (NotSupportedException) { return null; }
                catch (PathTooLongException) { return null; }
            }
        }

        private static bool FullPath(string path)
        {
            return !String.IsNullOrWhiteSpace(path) && (path.StartsWith(@"\\", StringComparison.Ordinal) ||
                (path.Length >= 3 && path[1] == ':' && (path[2] == '\\' || path[2] == '/')));
        }

        // Expand within the destination tree. A different drawing view may
        // expose placements that are absent from the leader's drawing view.
        internal static List<Engine.Target> WithInstances(Engine.ViewPlan plan, List<Engine.Target> direct,
            ComScope scope, Report report)
        {
            var broad = direct.Where(t => t.AllInstances && t.ModelFile != null).ToList();
            if (broad.Count == 0) return direct;
            var all = new List<Engine.Target>(direct);
            var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool matchAssemblies = broad.Any(t => t.IsAssembly);
            dynamic roots = scope.Own(((dynamic)plan.View).ModelMembers);
            int count = roots.Count;
            for (int i = 1; i <= count; i++)
            {
                dynamic root = scope.Own(roots.Item(i));
                if ((int)root.ComponentType != 0) continue;
                string position = Position(root);
                var rules = broad.Where(t => String.Equals(t.Position, position, StringComparison.OrdinalIgnoreCase))
                    .ToLookup(t => t.ModelFile, StringComparer.OrdinalIgnoreCase);
                if (rules.Count > 0) WalkInstances(root, rules, all, visited, scope, 0, plan.Label, report, matchAssemblies);
            }
            return all;
        }

        private static void WalkInstances(dynamic assembly, ILookup<string, Engine.Target> rules, List<Engine.Target> results,
            HashSet<string> visited, ComScope scope, int depth, string label, Report report, bool matchAssemblies)
        {
            if (depth >= 64) throw new InvalidOperationException("Invalid assembly occurrence hierarchy.");
            dynamic children = scope.Own(assembly.ModelMembers);
            int count = children == null ? 0 : (int)children.Count;
            for (int i = 1; i <= count; i++)
            {
                dynamic child = scope.Own(children.Item(i));
                int kind = child.ComponentType;
                bool isAssembly = kind == 0 || kind == 3;
                if (kind != 1 && kind != 4 && kind != 6)
                {
                    // Descend through subassemblies and weldment containers, but
                    // stop at a part so its design bodies are never treated as instances.
                    WalkInstances(child, rules, results, visited, scope, depth + 1, label, report, matchAssemblies);
                    if (!isAssembly || !matchAssemblies) continue;
                }
                string file = ModelFile(child, isAssembly);
                if (file == null)
                {
                    string basename = Path.GetFileName((string)child.FileName);
                    if (rules.Any(r => String.Equals(Path.GetFileName(r.Key), basename, StringComparison.OrdinalIgnoreCase)))
                        report.Issues.Add(label + ", " + (string)child.ComponentName + " - cannot verify the referenced model file.");
                    continue;
                }
                if (!rules.Contains(file)) continue;
                string position;
                string key = OccurrenceKey(child, scope, out position);
                // Repeated cut roots represent the same physical occurrence.
                // ForOccurrence will resolve every segment together at write time.
                if (!visited.Add(key)) continue;
                string name = child.ComponentName;
                foreach (Engine.Target source in rules[file])
                    if (source.IsAssembly == isAssembly && !String.Equals(key, source.Key, StringComparison.OrdinalIgnoreCase))
                        results.Add(new Engine.Target { Key = key, Member = child, PartName = name, Expanded = true, IsAssembly = isAssembly,
                            Source = source.Source, Rule = source.Rule, Label = label + ", " + name + " (all instances from " + source.Label + ")" });
            }
        }

        // Each cut segment has its own ModelMember tree. Follow the leader's
        // occurrence path within each tree, since siblings may use the same file
        // and nested assembly occurrences may repeat the same local part name.
        private sealed class OccurrenceStep
        {
            internal int Kind;
            internal string RoadMap, Name;

            internal bool Matches(dynamic candidate)
            {
                if ((int)candidate.ComponentType != Kind) return false;
                if (!String.IsNullOrWhiteSpace(RoadMap))
                    return String.Equals((string)candidate.RoadMap, RoadMap, StringComparison.Ordinal);
                return !String.IsNullOrWhiteSpace(Name) &&
                    String.Equals((string)candidate.ComponentName, Name, StringComparison.OrdinalIgnoreCase);
            }
        }

        internal static List<object> ForOccurrence(dynamic view, dynamic part, ComScope scope, bool fromOtherView = false)
        {
            int viewType = view.DrawingViewType;
            // Cross section, isometric section, and revolved section (Draft SDK).
            bool section = viewType == 4 || viewType == 6 || viewType == 8;
            if (!fromOtherView && !section) return new List<object> { part };
            dynamic roots = scope.Own(view.ModelMembers);
            int count = roots == null ? 0 : (int)roots.Count;
            // A source member only sets display in its own view. Even an
            // ordinary single-root destination needs its own native member.
            if (!fromOtherView && count == 1) return new List<object> { part };

            var path = new Stack<OccurrenceStep>();
            dynamic sourceRoot = part;
            while (true)
            {
                dynamic parent = scope.Own(sourceRoot.ImmediateParent);
                if (parent == null) break;
                if (path.Count == 64) throw new InvalidOperationException("Invalid occurrence hierarchy.");
                path.Push(new OccurrenceStep { Kind = (int)sourceRoot.ComponentType,
                    RoadMap = (string)sourceRoot.RoadMap, Name = (string)sourceRoot.ComponentName });
                sourceRoot = parent;
            }
            if ((int)sourceRoot.ComponentType != 0 || path.Count == 0)
                throw new InvalidOperationException("Cannot identify the leader's assembly.");

            var result = new List<object>();
            string sourcePosition = Position(sourceRoot);
            for (int i = 1; i <= count; i++)
            {
                dynamic root = scope.Own(roots.Item(i));
                // Alternate assembly positions can add other roots to a view.
                // Replicate display only within the model and position of the leader.
                if ((int)root.ComponentType != 0 || !String.Equals((string)Position(root), sourcePosition,
                    StringComparison.OrdinalIgnoreCase)) continue;

                object member = root;
                string location = section ? "cut segment " + i : "the destination view";
                foreach (OccurrenceStep step in path) member = FindChild(member, step, location, scope);
                result.Add(member);
            }
            if (result.Count == 0) throw new InvalidOperationException("No matching assembly and position in this view.");
            if (!section && result.Count > 1) throw new InvalidOperationException("Multiple matching assembly roots in this view.");
            return result;
        }

        private static object FindChild(dynamic parent, OccurrenceStep step, string location, ComScope scope)
        {
            dynamic children = scope.Own(parent.ModelMembers);
            int count = children == null ? 0 : (int)children.Count;
            int match = 0;
            for (int i = 1; i <= count; i++)
            {
                object candidate = children.Item(i);
                try
                {
                    if (!step.Matches(candidate)) continue;
                    if (match != 0) throw new InvalidOperationException("Ambiguous occurrence " + step.Name + " in " + location + ".");
                    match = i;
                }
                finally { ComScope.Release(candidate); }
            }
            if (match == 0) throw new InvalidOperationException("Cannot locate " + step.Name + " in " + location + ".");
            return scope.Own(children.Item(match));
        }
    }
}
