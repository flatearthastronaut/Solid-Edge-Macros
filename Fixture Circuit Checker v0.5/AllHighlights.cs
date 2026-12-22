using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using F = SolidEdge.Framework.Interop;

namespace FixtureChecker
{
    internal sealed partial class SolidEdgeSource
    {
        // Keep a single document-owned set for the slider's lifetime. The
        // operator can pan or rotate freely without changing the highlighted
        // membership. All CAD calls and cleanup run on the form's STA.
        internal sealed class AllHighlights : IDisposable
        {
            readonly ScanLocation scan;
            readonly SolidEdgeSource source;
            readonly F.View view;
            readonly F.HighlightSet set;
            readonly Dictionary<int, object> items = new Dictionary<int, object>();
            readonly HashSet<int> shown = new HashSet<int>();
            bool disposed;

            public AllHighlights(ScanLocation scan)
            {
                this.scan = scan;
                source = new SolidEdgeSource(scan.Selection);
                try
                {
                    Verify();
                    var window = (F.Window)Keep(source.lifetime, (object)source.app.ActiveWindow);
                    view = Keep(source.lifetime, window.View);
                    var sets = Keep(source.lifetime, source.occurrence == null ?
                        source.part.HighlightSets : Assembly(source.active).HighlightSets);
                    set = Keep(source.lifetime, sets.Add());
                    set.Color = ColorTranslator.ToWin32(Color.Magenta);
                }
                catch
                {
                    Dispose();
                    throw;
                }
            }

            private void Verify()
            {
                source.VerifyCurrent();
                scan.Verify(source.Location(scan.Selection));
                var occurrence = source.occurrence;
                if (occurrence == null) return;
                if (!occurrence.Visible)
                    throw new InvalidOperationException("Show the selected part in Solid Edge before highlighting it.");
                if (occurrence.Name != scan.Selection || !occurrence.Activate ||
                    occurrence.HasBodyOverride || occurrence.IsAdjustablePart)
                    throw new InvalidOperationException("The selected component changed. Reload the file and check again.");
            }

            private object Item(Surface member)
            {
                // Cache one reference per face even when it belongs to several
                // pairs. The source's ComScope owns both faces and references.
                object item;
                if (items.TryGetValue(member.Id, out item)) return item;
                var face = source.Resolve(member);
                item = source.occurrence == null ? (object)face :
                    Keep(source.lifetime, (object)Assembly(source.active).CreateReference(source.occurrence, face));
                items.Add(member.Id, item);
                return item;
            }

            public void Show(Surface[] members)
            {
                if (disposed) throw new ObjectDisposedException("AllHighlights");
                Verify();
                var wanted = new HashSet<int>();
                foreach (var member in members) wanted.Add(member.Id);
                if (shown.SetEquals(wanted)) return;

                // Increasing the threshold usually adds just a few faces.
                // On a decrease rebuild from cached objects, since a native
                // HighlightSet index is not a face ID or a result row index.
                if (!shown.IsSubsetOf(wanted))
                {
                    set.RemoveAll();
                    shown.Clear();
                    view.Update();
                }
                foreach (var member in members)
                    if (shown.Add(member.Id)) set.AddItem(Item(member));
                if (set.Count != wanted.Count)
                    throw new InvalidOperationException("Solid Edge could not highlight every face. Run the check again.");
                source.VerifyCurrent();
                if (shown.Count > 0) set.Draw();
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
                catch (COMException) { } // The original document might have closed.
                catch (InvalidComObjectException) { }
                finally
                {
                    items.Clear();
                    source.Dispose();
                }
            }
        }
    }
}
