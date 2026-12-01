using System;
using System.Collections.Generic;
using Hammill.Automation;

namespace PartDisplay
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
