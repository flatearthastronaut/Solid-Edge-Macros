using System;
using System.Collections.Generic;
using Hammill.Automation;

namespace CalloutPartDisplay
{
    internal static class SectionMembers
    {
        internal static string OccurrenceKey(dynamic part, ComScope scope)
        {
            // Road maps identify individual placements, including repeated part
            // files. Section roots share this path; alternate positions also
            // require the native position identity from their root.
            var path = new Stack<string>();
            dynamic item = part;
            while (item != null)
            {
                if (path.Count >= 64) throw new InvalidOperationException("Invalid occurrence hierarchy.");
                path.Push((string)item.RoadMap + "\t" + (string)item.ComponentName);
                dynamic parent = scope.Own(item.ImmediateParent);
                if (parent == null)
                    path.Push((string)item.FileName + "\t" + (bool)item.IsAlternatePosition + "\t" +
                        (bool)item.IsPrimaryAlternatePosition + "\t" + (string)item.AlternatePositionMemberName);
                item = parent;
            }
            return String.Join("\n", path);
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

        internal static List<object> ForOccurrence(dynamic view, dynamic part, ComScope scope)
        {
            int viewType = view.DrawingViewType;
            // Cross section, isometric section, and revolved section (Draft SDK).
            if (viewType != 4 && viewType != 6 && viewType != 8) return new List<object> { part };
            dynamic roots = scope.Own(view.ModelMembers);
            int count = roots.Count;
            if (count == 1) return new List<object> { part };

            var path = new Stack<OccurrenceStep>();
            dynamic sourceRoot = part;
            while (true)
            {
                dynamic parent = scope.Own(sourceRoot.ImmediateParent);
                if (parent == null) break;
                if (path.Count == 64) throw new InvalidOperationException("Invalid section occurrence hierarchy.");
                path.Push(new OccurrenceStep { Kind = (int)sourceRoot.ComponentType,
                    RoadMap = (string)sourceRoot.RoadMap, Name = (string)sourceRoot.ComponentName });
                sourceRoot = parent;
            }
            if ((int)sourceRoot.ComponentType != 0 || path.Count == 0)
                throw new InvalidOperationException("Cannot identify the leader's section assembly.");

            var result = new List<object>();
            for (int i = 1; i <= count; i++)
            {
                dynamic root = scope.Own(roots.Item(i));
                // Alternate assembly positions can add other roots to a view.
                // Replicate display only within the model and position of the leader.
                if ((int)root.ComponentType != 0 ||
                    !String.Equals((string)root.FileName, (string)sourceRoot.FileName, StringComparison.OrdinalIgnoreCase) ||
                    (bool)root.IsAlternatePosition != (bool)sourceRoot.IsAlternatePosition ||
                    (bool)root.IsPrimaryAlternatePosition != (bool)sourceRoot.IsPrimaryAlternatePosition ||
                    !String.Equals((string)root.AlternatePositionMemberName, (string)sourceRoot.AlternatePositionMemberName,
                        StringComparison.OrdinalIgnoreCase)) continue;

                object member = root;
                foreach (OccurrenceStep step in path) member = FindChild(member, step, i, scope);
                result.Add(member);
            }
            if (result.Count == 0) throw new InvalidOperationException("No matching cut segment was found.");
            return result;
        }

        private static object FindChild(dynamic parent, OccurrenceStep step, int segment, ComScope scope)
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
                    if (match != 0) throw new InvalidOperationException("Ambiguous occurrence " + step.Name + " in cut segment " + segment + ".");
                    match = i;
                }
                finally { ComScope.Release(candidate); }
            }
            if (match == 0) throw new InvalidOperationException("Cannot locate " + step.Name + " in cut segment " + segment + ".");
            return scope.Own(children.Item(match));
        }
    }
}
