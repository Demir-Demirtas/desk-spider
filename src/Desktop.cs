using System;
using System.Diagnostics;
using System.Drawing;
using System.Text;
using System.Windows.Forms;

namespace DeskSpider
{
    /// <summary>Watches the rest of the desktop: full-screen apps and sudden window changes.</summary>
    internal static class Desktop
    {
        static readonly uint ourPid = (uint)Process.GetCurrentProcess().Id;
        static readonly StringBuilder classBuf = new StringBuilder(64);
        static IntPtr lastFg;
        static Rectangle lastFgRect;

        static bool IsShell(IntPtr h)
        {
            classBuf.Clear();
            Native.GetClassName(h, classBuf, classBuf.Capacity);
            var c = classBuf.ToString();
            return c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd" || c == "Shell_SecondaryTrayWnd";
        }

        static bool IsOurs(IntPtr h)
        {
            Native.GetWindowThreadProcessId(h, out uint pid);
            return pid == ourPid;
        }

        /// <summary>True when a game or video is running full screen.</summary>
        public static bool IsFullscreenForeground()
        {
            IntPtr fg = Native.GetForegroundWindow();
            if (fg == IntPtr.Zero || IsOurs(fg) || IsShell(fg)) return false;
            if (!Native.GetWindowRect(fg, out var r)) return false;
            var b = Screen.FromHandle(fg).Bounds;
            return r.Left <= b.Left && r.Top <= b.Top && r.Right >= b.Right && r.Bottom >= b.Bottom;
        }

        /// <summary>
        /// True once each time the screen changes noticeably: a different window comes to
        /// the front, or the front window is maximised, restored or resized a lot.
        /// </summary>
        public static bool ScreenChanged()
        {
            IntPtr fg = Native.GetForegroundWindow();
            if (fg == IntPtr.Zero || IsOurs(fg)) return false;
            Native.GetWindowRect(fg, out var r);
            var rect = Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
            bool changed = false;
            if (fg != lastFg) changed = lastFg != IntPtr.Zero;
            else if (Math.Abs(rect.Width - lastFgRect.Width) > 120 || Math.Abs(rect.Height - lastFgRect.Height) > 120) changed = true;
            lastFg = fg;
            lastFgRect = rect;
            return changed;
        }
    }
}
