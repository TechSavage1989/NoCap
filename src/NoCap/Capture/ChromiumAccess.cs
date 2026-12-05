using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace NoCap.Capture
{
    /// <summary>
    /// Chromium apps (Edge, Chrome, Electron apps like Teams or VS Code) keep the parts of their page out of the
    /// accessibility tree until an assistive tool asks for them, so UI Automation first sees an empty "Chrome Legacy
    /// Window" pane. Asking the page's own window for its accessible object (as Inspect or a screen reader does)
    /// turns the tree on for that window; the parts appear a moment later. Nothing is changed and nothing is read beyond
    /// the role and child count of the page itself. Called on the element probe's thread, once per window per pick.
    /// </summary>
    internal static class ChromiumAccess
    {
        private const uint OBJID_CLIENT = 0xFFFFFFFC;
        private static readonly Guid IID_IAccessible = new Guid("618736E0-3C3D-11CF-810C-00AA00389B71");

        [DllImport("oleacc.dll")]
        private static extern int AccessibleObjectFromWindow(IntPtr hwnd, uint id, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out object obj);

        internal static bool IsChromium(IntPtr top)
        {
            string c = Native.ClassName(top) ?? "";
            return c.StartsWith("Chrome_WidgetWin_", StringComparison.Ordinal);
        }

        /// <summary>The visible page windows inside a Chromium top-level window.</summary>
        internal static List<IntPtr> Pages(IntPtr top)
        {
            var list = new List<IntPtr>();
            Native.EnumChildWindows(top, (c, _) =>
            {
                if (Native.IsWindowVisible(c) && Native.ClassName(c) == "Chrome_RenderWidgetHostHWND") list.Add(c);
                return list.Count < 8;
            }, IntPtr.Zero);
            return list;
        }

        /// <summary>Asks each page window of a Chromium window for its accessible object. Returns how many answered.</summary>
        internal static int Wake(IntPtr top)
        {
            int woke = 0;
            if (top == IntPtr.Zero || !IsChromium(top)) return 0;
            foreach (var page in Pages(top))
            {
                object o = null;
                try
                {
                    var iid = IID_IAccessible;
                    if (AccessibleObjectFromWindow(page, OBJID_CLIENT, ref iid, out o) != 0 || o == null) continue;
                    var acc = o as Accessibility.IAccessible;
                    if (acc == null) continue;
                    // the questions a screen reader asks first; Chromium turns its page tree on when it sees them
                    var role = acc.get_accRole(0);
                    int count = acc.accChildCount;
                    if (count > 0) { var first = acc.get_accChild(1); if (first != null && Marshal.IsComObject(first)) Marshal.ReleaseComObject(first); }
                    woke++;
                    Log.Info("Asked a Chromium page for its parts (role " + role + ", " + count + " children)");
                }
                catch (Exception ex) { Log.Warn("Chromium page didn't answer: " + ex.GetType().Name); }
                finally { if (o != null && Marshal.IsComObject(o)) Marshal.ReleaseComObject(o); }
            }
            return woke;
        }
    }
}
