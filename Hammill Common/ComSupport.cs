using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Hammill.Automation
{
    // Each getter/Item acquisition belongs to one scope. Indexed traversal avoids
    // the hidden COM enumerators created by foreach over Solid Edge collections.
    internal sealed class ComScope : IDisposable
    {
        private readonly List<object> references = new List<object>();
        public dynamic Own(object value) { references.Add(value); return value; }
        public static void Release(object value)
        {
            if (value == null || !Marshal.IsComObject(value)) return;
            try { Marshal.ReleaseComObject(value); }
            catch (InvalidComObjectException) { }
            catch (COMException) { }
        }
        public void Dispose()
        { for (int i = references.Count - 1; i >= 0; i--) Release(references[i]); references.Clear(); }
    }

    [ComImport, Guid("00000016-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IOleMessageFilter
    {
        [PreserveSig] int HandleInComingCall(int type, IntPtr caller, int ticks, IntPtr info);
        [PreserveSig] int RetryRejectedCall(IntPtr callee, int ticks, int rejectType);
        [PreserveSig] int MessagePending(IntPtr callee, int ticks, int pendingType);
    }
    // Adapted from the bundled SDK Variables/OleMessageFilter pattern. All CAD
    // automation stays on the STA UI thread; retries are bounded to ten seconds.
    internal sealed class OleMessageFilter : IOleMessageFilter, IDisposable
    {
        private IOleMessageFilter previous;
        public OleMessageFilter() { Marshal.ThrowExceptionForHR(CoRegisterMessageFilter(this, out previous)); }
        public int HandleInComingCall(int type, IntPtr caller, int ticks, IntPtr info) { return 0; }
        public int RetryRejectedCall(IntPtr callee, int ticks, int rejectType) { return rejectType == 2 && ticks < 10000 ? 250 : -1; }
        public int MessagePending(IntPtr callee, int ticks, int pendingType) { return 2; }
        public void Dispose()
        { IOleMessageFilter removed; Marshal.ThrowExceptionForHR(CoRegisterMessageFilter(previous, out removed)); previous = null; GC.KeepAlive(this); }
        [DllImport("ole32.dll")] private static extern int CoRegisterMessageFilter(IOleMessageFilter filter, out IOleMessageFilter previous);
    }

    internal static class SingleInstanceWindow
    {
        // Keep the mutex name stable across release numbers and ribbon aliases.
        // Acquire ownership before constructing any forms or touching Solid Edge.
        internal static void Run(string mutexName, string titlePrefix, Action run)
        {
            using (var mutex = new Mutex(false, mutexName))
            {
                bool acquired;
                try { acquired = mutex.WaitOne(0); }
                catch (AbandonedMutexException) { acquired = true; }
                if (!acquired)
                {
                    ActivateExisting(titlePrefix);
                    return;
                }
                try { run(); }
                finally { mutex.ReleaseMutex(); }
            }
        }

        static void ActivateExisting(string titlePrefix)
        {
            // Match the macro's WinForms title across versions. A launch while the
            // primary is still starting can exit immediately: its window is on its way.
            EnumWindows(delegate(IntPtr window, IntPtr ignored)
            {
                if (!IsWindowVisible(window)) return true;
                var title = new StringBuilder(256);
                GetWindowText(window, title, title.Capacity);
                var caption = title.ToString();
                if (!caption.StartsWith(titlePrefix, StringComparison.Ordinal) &&
                    !caption.Equals("Hammill " + titlePrefix, StringComparison.Ordinal)) return true;
                var className = new StringBuilder(96);
                GetClassName(window, className, className.Capacity);
                if (!className.ToString().StartsWith("WindowsForms10.Window.", StringComparison.Ordinal)) return true;

                if (IsIconic(window)) ShowWindowAsync(window, 9); // SW_RESTORE
                // When the form is waiting on a modal prompt, return to that prompt.
                var popup = GetLastActivePopup(window);
                SetForegroundWindow(popup != IntPtr.Zero && IsWindowVisible(popup) ? popup : window);
                return false;
            }, IntPtr.Zero);
        }

        delegate bool WindowVisitor(IntPtr window, IntPtr parameter);
        [DllImport("user32.dll")] static extern bool EnumWindows(WindowVisitor visit, IntPtr parameter);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
        [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr window, int command);
        [DllImport("user32.dll")] static extern IntPtr GetLastActivePopup(IntPtr window);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr window, StringBuilder text, int length);
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr window, StringBuilder text, int length);
    }
}
