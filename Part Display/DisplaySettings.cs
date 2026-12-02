using System;
using System.Collections.Generic;
using System.Linq;
using Hammill.Automation;

namespace PartDisplay
{
    internal static class DisplaySettings
    {
        private sealed class State
        {
            internal object Member;
            internal bool Show, Derive, Reference, Hidden, OtherHidden;
            internal string VisibleStyle, HiddenStyle;
            internal bool Body;

            internal static State Read(dynamic member)
            {
                int kind = (int)member.ComponentType;
                return new State { Member = member, Show = (bool)member.DisplayPart,
                    Derive = (bool)member.DeriveDisplayAsReferenceFromAsm, Reference = (bool)member.DisplayAsReference,
                    VisibleStyle = (string)member.VisibleEdgeStyleName, Hidden = (bool)member.ShowHiddenEdges,
                    HiddenStyle = (string)member.HiddenEdgeStyleName, OtherHidden = (bool)member.ShowEdgesHiddenByOtherParts,
                    Body = kind == 1 || kind == 4 || kind == 5 || kind == 6 || kind == 7 };
            }

            internal State Desired(DisplayRule rule, bool reveal)
            {
                var wanted = (State)MemberwiseClone();
                wanted.Show = rule.Show && (Show || reveal);
                wanted.Derive = rule.Derive;
                wanted.Reference = rule.Reference;
                if (rule.VisibleStyle.Length > 0) wanted.VisibleStyle = rule.VisibleStyle;
                wanted.Hidden = rule.ShowHidden;
                if (wanted.Hidden) wanted.HiddenStyle = rule.HiddenStyle;
                wanted.OtherHidden = rule.OtherHidden;
                return wanted;
            }

            internal bool Matches(State wanted)
            {
                // With inheritance enabled the assembly supplies the effective
                // reference flag. The dependent checkbox is disabled in Draft.
                return Show == wanted.Show && Derive == wanted.Derive && (wanted.Derive || Reference == wanted.Reference) &&
                    Hidden == wanted.Hidden && OtherHidden == wanted.OtherHidden &&
                    String.Equals(VisibleStyle, wanted.VisibleStyle, StringComparison.OrdinalIgnoreCase) &&
                    String.Equals(HiddenStyle, wanted.HiddenStyle, StringComparison.OrdinalIgnoreCase);
            }

            internal void Set(State wanted)
            {
                dynamic m = Member;
                if (Derive && !wanted.Derive) m.DeriveDisplayAsReferenceFromAsm = false;
                if ((!Derive || !wanted.Derive) && (Derive || Reference != wanted.Reference))
                    m.DisplayAsReference = wanted.Reference;
                if (!Derive && wanted.Derive) m.DeriveDisplayAsReferenceFromAsm = true;
                if (VisibleStyle != wanted.VisibleStyle) m.VisibleEdgeStyleName = wanted.VisibleStyle;
                if (HiddenStyle != wanted.HiddenStyle) m.HiddenEdgeStyleName = wanted.HiddenStyle;
                if (Hidden != wanted.Hidden) m.ShowHiddenEdges = wanted.Hidden;
                if (OtherHidden != wanted.OtherHidden) m.ShowEdgesHiddenByOtherParts = wanted.OtherHidden;
                if (Show != wanted.Show) m.DisplayPart = wanted.Show;
            }
        }

        private static void ReadLeaves(dynamic member, ComScope scope, List<State> states, int depth, HashSet<string> excluded)
        {
            if (depth > 64) throw new InvalidOperationException("Invalid part display hierarchy.");
            if (depth > 0 && excluded != null && excluded.Count > 0)
            {
                int kind = member.ComponentType;
                if (kind == 0 || kind == 1 || kind == 3 || kind == 4 || kind == 6)
                {
                    string position;
                    if (excluded.Contains((string)SectionMembers.OccurrenceKey(member, scope, out position))) return;
                }
            }
            dynamic children = scope.Own(member.ModelMembers);
            int count = children == null ? 0 : (int)children.Count;
            if (count == 0) { states.Add(State.Read(member)); return; }
            for (int i = 1; i <= count; i++)
                ReadLeaves(scope.Own(children.Item(i)), scope, states, depth + 1, excluded);
        }

        internal static bool Apply(IEnumerable<object> occurrences, DisplayRule rule, HashSet<string> excluded = null)
        {
            using (var scope = new ComScope())
            {
                var edits = new List<KeyValuePair<State,State>>();
                foreach (object occurrence in occurrences)
                {
                    // A selected part may already show its design body while
                    // hiding Base, sketches, planes or optional bodies. A blind
                    // DisplayPart=true on its container also turns those on.
                    var leaves = new List<State>();
                    ReadLeaves(occurrence, scope, leaves, 0, excluded);
                    bool hasBodies = leaves.Any(s => s.Body);
                    bool visible = leaves.Any(s => s.Show && (s.Body || !hasBodies));
                    foreach (State before in leaves)
                    {
                        State wanted = before.Desired(rule, !visible && (before.Body || !hasBodies));
                        if (!before.Matches(wanted)) edits.Add(new KeyValuePair<State,State>(before, wanted));
                    }
                }

                int attempted = 0;
                try
                {
                    foreach (var edit in edits)
                    {
                        attempted++;
                        edit.Key.Set(edit.Value);
                    }
                    // The effective properties live on the leaves of each cut
                    // segment. A container can return False or an empty string.
                    foreach (var edit in edits)
                        if (!State.Read(edit.Key.Member).Matches(edit.Value))
                            throw new InvalidOperationException("Solid Edge did not retain the settings for " + rule.Tag + ".");
                    return edits.Count > 0;
                }
                catch (Exception error)
                {
                    Exception failure = null;
                    for (int i = attempted - 1; i >= 0; i--)
                    {
                        State original = edits[i].Key;
                        try
                        {
                            State.Read(original.Member).Set(original);
                            if (!State.Read(original.Member).Matches(original))
                                throw new InvalidOperationException("Original display settings were not retained.");
                        }
                        catch (Exception restore) { failure = restore; }
                    }
                    if (failure != null) throw new InvalidOperationException(error.Message + " Check this occurrence. Restore failed: " + failure.Message, error);
                    throw;
                }
            }
        }
    }
}
