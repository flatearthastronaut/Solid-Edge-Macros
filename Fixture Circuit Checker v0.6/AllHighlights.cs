using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using F = SolidEdge.Framework.Interop;

namespace FixtureChecker
{
    internal sealed partial class SolidEdgeSource
    {
        // One document-owned set for the whole slider session. A single
        // occurrence is opened only once, even on repeated slider sweeps.
        internal sealed class AllHighlights : IDisposable
        {
            readonly PreviewSources sources;
            F.View view;
            F.HighlightSet set;
            readonly HashSet<Tuple<string,int>> shown = new HashSet<Tuple<string,int>>();
            bool disposed;

            public AllHighlights(ScanLocation scan) : this(One(scan)) { }

            public AllHighlights(Dictionary<string,ScanLocation> scans)
            {
                sources = new PreviewSources(scans);
            }

            // Wait for a nonempty result before creating the set. The first
            // entry in the scan dictionary might be hidden and unrelated.
            void Start(Surface first)
            {
                var source = sources.For(first);
                var window = (F.Window)Keep(source.lifetime, (object)source.app.ActiveWindow);
                view = Keep(source.lifetime, window.View);
                var sets = Keep(source.lifetime, source.occurrence == null ?
                    source.part.HighlightSets : Assembly(source.active).HighlightSets);
                set = Keep(source.lifetime, sets.Add());
                set.Color = ColorTranslator.ToWin32(Color.Magenta);
            }

            public void Show(Surface[] members)
            {
                if (disposed) throw new ObjectDisposedException("AllHighlights");
                try
                {
                    sources.Verify();
                    var wanted = new HashSet<Tuple<string,int>>();
                    foreach (var member in members) wanted.Add(sources.Key(member));
                    if (shown.SetEquals(wanted)) return;
                    if (set == null) Start(members[0]);

                    // An increase usually adds just a few faces. Rebuild from
                    // cached references on a decrease. Native set indices are
                    // neither face IDs nor occurrence IDs.
                    if (!shown.IsSubsetOf(wanted))
                    {
                        set.RemoveAll();
                        shown.Clear();
                        view.Update();
                    }
                    foreach (var member in members)
                        if (shown.Add(sources.Key(member))) set.AddItem(sources.Item(member));
                    if (set.Count != wanted.Count)
                        throw new InvalidOperationException("Solid Edge could not highlight every face. Run checks again.");
                    sources.Verify();
                    if (shown.Count > 0) set.Draw();
                }
                catch
                {
                    // A failed resolve must not leave a partly updated set.
                    Dispose();
                    throw;
                }
            }

            public void Dispose()
            {
                if (disposed) return;
                disposed = true;
                try
                {
                    if (set != null) set.Delete();
                    if (view != null) view.Update();
                }
                catch (COMException) { } // The original document may have closed.
                catch (InvalidComObjectException) { }
                finally
                {
                    shown.Clear();
                    sources.Dispose();
                }
            }
        }
    }
}
