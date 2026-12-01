using System;
using System.Collections.Generic;
using System.Linq;
using Hammill.Automation;

namespace CalloutPartDisplay
{
    internal static class DisplaySettings
    {
        private sealed class State
        {
            internal object Member;
            internal bool Derive, Reference;
            internal string Style;

            internal static State Read(dynamic member)
            {
                return new State { Member = member, Derive = (bool)member.DeriveDisplayAsReferenceFromAsm,
                    Reference = (bool)member.DisplayAsReference, Style = (string)member.VisibleEdgeStyleName };
            }

            internal bool Matches(bool derive, bool reference, string style)
            {
                return Derive == derive && Reference == reference &&
                    String.Equals(Style, style, StringComparison.OrdinalIgnoreCase);
            }

            internal void Restore()
            {
                dynamic member = Member;
                State current = Read(member);
                if (current.Matches(Derive, Reference, Style)) return;
                // Restore the explicit value while inheritance is off, then
                // restore the original inheritance setting as the last step.
                if (current.Derive) member.DeriveDisplayAsReferenceFromAsm = false;
                if ((bool)member.DisplayAsReference != Reference) member.DisplayAsReference = Reference;
                if ((string)member.VisibleEdgeStyleName != Style) member.VisibleEdgeStyleName = Style;
                if (Derive) member.DeriveDisplayAsReferenceFromAsm = true;
                if (!Read(member).Matches(Derive, Reference, Style))
                    throw new InvalidOperationException("Solid Edge did not restore the previous display settings.");
            }
        }

        private static void ReadLeaves(dynamic member, ComScope scope, List<State> states, int depth)
        {
            if (depth > 64) throw new InvalidOperationException("Invalid part display hierarchy.");
            dynamic children = scope.Own(member.ModelMembers);
            int count = children == null ? 0 : (int)children.Count;
            if (count == 0) { states.Add(State.Read(member)); return; }
            for (int i = 1; i <= count; i++)
                ReadLeaves(scope.Own(children.Item(i)), scope, states, depth + 1);
        }

        internal static bool Apply(object occurrence, Marker rule)
        {
            using (var scope = new ComScope())
            {
                // The native Selected Part(s) setters propagate to all children.
                // A container can read False/blank even after a successful edit.
                // Capture effective leaf values, including mixed styles, first.
                var before = new List<State>();
                ReadLeaves(occurrence, scope, before, 0);
                bool phantom = rule == Marker.Phantom;
                if (before.All(s => s.Matches(false, true, phantom ? "Phantom" : s.Style))) return false;
                dynamic part = occurrence;
                try
                {
                    if (before.Any(s => s.Derive)) part.DeriveDisplayAsReferenceFromAsm = false;
                    // Clearing inheritance can expose a different explicit value.
                    part.DisplayAsReference = true;
                    if (phantom) part.VisibleEdgeStyleName = "Phantom";
                    foreach (State old in before)
                    {
                        State actual = State.Read(old.Member);
                        if (!actual.Matches(false, true, phantom ? "Phantom" : old.Style))
                            throw new InvalidOperationException("Solid Edge did not retain the requested part settings.");
                    }
                    return true;
                }
                catch (Exception error)
                {
                    var failures = new List<string>();
                    foreach (State old in before)
                    {
                        try { old.Restore(); }
                        catch (Exception restore) { failures.Add(restore.Message); }
                    }
                    if (failures.Count > 0)
                        throw new InvalidOperationException(error.Message + " Check this occurrence. Restore failed: " + failures[0], error);
                    throw;
                }
            }
        }
    }
}
