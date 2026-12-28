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
            if (!held.Activate)
            {
                activated.Add(held);
                held.Activate = true;
                if (!held.Activate)
                    throw new InvalidOperationException("Solid Edge could not activate " + item.Name + ".");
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
            activated.Clear();
            references.Dispose();
            if (failed>0) throw new InvalidOperationException("Solid Edge could not restore the inactive state of " +
                failed + " component(s). Check their activation in the assembly.");
        }
    }
}
