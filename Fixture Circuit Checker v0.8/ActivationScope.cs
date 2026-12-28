using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Hammill.Automation;
using A = SolidEdge.Assembly.Interop;

namespace FixtureChecker
{
    // A worker or a preview owns its own activation lifetime on one STA.
    // Keep independent occurrence references until all geometry/highlights
    // have been released. Never toggle visibility or save the assembly.
    internal sealed class ActivationScope : IDisposable
    {
        readonly ComScope references = new ComScope();
        readonly List<A.Occurrence> activated = new List<A.Occurrence>();
        readonly Dictionary<string,A.Occurrence> originals =
            new Dictionary<string,A.Occurrence>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string,Dictionary<string,int>> positions = new Dictionary<string,Dictionary<string,int>>();

        // SubOccurrences.Item accepts only a one-based index in Solid Edge.
        // Index each branch once per session. Never trust a cached position
        // without checking the live name again after an assembly edit.
        public A.SubOccurrence Child(A.SubOccurrences children, string parent, string name, ComScope owner)
        {
            Dictionary<string,int> index;
            if (!positions.TryGetValue(parent,out index))
            {
                index = new Dictionary<string,int>();
                int count = children.Count;
                for (int i=1; i<=count; ++i)
                using (var scope = new ComScope())
                {
                    string key;
                    try
                    {
                        var child = (A.SubOccurrence)scope.Own(children.Item(i));
                        if (child==null) continue;
                        key = child.Name;
                    }
                    catch (COMException) { continue; } // Discovery can also encounter an unresolved sibling.
                    if (String.IsNullOrWhiteSpace(key)) continue;
                    if (index.ContainsKey(key))
                        throw new InvalidOperationException("Duplicate component name in " + parent + ". Check " + key + ".");
                    index.Add(key,i);
                }
                positions.Add(parent,index);
            }
            int position;
            if (index.TryGetValue(name,out position))
            {
                var child = (A.SubOccurrence)owner.Own(children.Item(position));
                if (child != null && child.Name == name) return child;
            }
            throw new InvalidOperationException("The components in " + parent + " changed. Reload the active file.");
        }

        public A.Occurrence Resolve(A.SubOccurrence item, bool reuse=false)
        {
            // Activation belongs to the definition in the immediate parent.
            // Several placed assemblies can share this same local occurrence.
            var held = (A.Occurrence)references.Own(item.ThisAsOccurrence);
            if (held == null || held.FileMissing())
                throw new InvalidOperationException("Cannot resolve " + item.Name + ". Reload the assembly.");
            if (held.Activate) return held;
            string file = held.OccurrenceFileName;
            A.Occurrence original;
            if (reuse && originals.TryGetValue(file,out original) && original.Activate)
                return original;
            return Activate(held,file,reuse);
        }

        public A.Occurrence Resolve(A.Occurrences occurrences, A.Occurrence item, bool reuse=false)
        {
            if (item.Activate) return item;
            // Repeated parts with no local overrides share one native solid.
            // Only the document is borrowed. The requesting occurrence still
            // supplies its own transform, name, ID and assembly references.
            string file = item.OccurrenceFileName;
            A.Occurrence original;
            if (reuse && originals.TryGetValue(file,out original) && original.Activate)
                return original;
            var held = (A.Occurrence)references.Own(occurrences.Item(item.Name));
            if (held.OccurrenceID != item.OccurrenceID || held.FileMissing())
                throw new InvalidOperationException("Cannot resolve " + item.Name + ". Reload the assembly.");
            return Activate(held,file,reuse);
        }

        A.Occurrence Activate(A.Occurrence held, string file, bool reuse)
        {
            if (!held.Activate)
            {
                activated.Add(held);
                held.Activate = true;
                if (!held.Activate)
                    throw new InvalidOperationException("Solid Edge could not activate " + held.Name + ".");
            }
            if (reuse) originals[file] = held;
            return held;
        }

        public void Dispose() { Restore(); }

        // Also release temporary activations before the operator reviews
        // missing colors. A continued scan reacquires geometry on demand.
        public void Restore()
        {
            int failed = 0;
            for (int i=activated.Count-1; i>=0; --i)
            {
                try
                {
                    var item = activated[i];
                    if (item.Activate) item.Activate = false;
                    if (item.Activate) ++failed;
                }
                catch (COMException) { ++failed; }
                catch (InvalidComObjectException) { ++failed; }
            }
            originals.Clear();
            positions.Clear();
            activated.Clear();
            references.Dispose();
            if (failed>0) throw new InvalidOperationException("Solid Edge could not restore the inactive state of " +
                failed + " component(s). Check their activation in the assembly.");
        }
    }
}
