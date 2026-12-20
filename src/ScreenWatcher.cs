using System;
using System.Drawing;

namespace DeskSpider
{
    /// <summary>
    /// Notices when the picture around one spider changes a lot (a page, popup, video cut...).
    /// It looks at a coarse grid of about 700 pixels from the area around the spider, compares it
    /// with the previous look and throws it away. Nothing is stored or sent anywhere.
    /// </summary>
    internal sealed class ScreenWatcher : IDisposable
    {
        const int N = 26;
        const int ColourDelta = 70;        // summed RGB difference that counts as "changed"
        const float ChangedShare = 0.33f;  // share of the visible area that must change

        IntPtr dc, bmp, old, bits;
        readonly int[] now = new int[N * N], before = new int[N * N];
        bool primed;
        int left, top, cell;
        float lastX, lastY, lastCurX, lastCurY;

        public ScreenWatcher()
        {
            var bmi = new Native.BITMAPINFOHEADER
            {
                biSize = System.Runtime.InteropServices.Marshal.SizeOf(typeof(Native.BITMAPINFOHEADER)),
                biWidth = N, biHeight = -N, biPlanes = 1, biBitCount = 32,
            };
            dc = Native.CreateCompatibleDC(IntPtr.Zero);
            bmp = Native.CreateDIBSection(dc, ref bmi, 0, out bits, IntPtr.Zero, 0);
            old = Native.SelectObject(dc, bmp);
            Native.SetStretchBltMode(dc, Native.COLORONCOLOR);
        }

        /// <summary>Forget the last look, so the next one only sets a new baseline.</summary>
        public void Reset() => primed = false;

        /// <summary>
        /// Takes a look around (x, y). True if much of it changed since the last look; (fromX, fromY)
        /// is then the middle of the change. ignore(px, py) masks our own windows.
        /// </summary>
        public bool Look(float x, float y, float k, float curX, float curY, Func<float, float, bool> ignore, out float fromX, out float fromY)
        {
            fromX = x; fromY = y;
            bool changed = false;
            if (primed && Grab())
            {
                int valid = 0, diff = 0;
                float sx = 0, sy = 0, body = 64 * k, body2 = body * body;
                for (int i = 0; i < N * N; i++)
                {
                    float px = left + (i % N + 0.5f) * cell, py = top + (i / N + 0.5f) * cell;
                    if (Near(px, py, x, y, body2) || Near(px, py, lastX, lastY, body2)) continue;
                    if (Near(px, py, curX, curY, 1600) || Near(px, py, lastCurX, lastCurY, 1600)) continue;
                    if (ignore(px, py)) continue;
                    valid++;
                    int a = now[i], b = before[i];
                    int d = Math.Abs((a & 255) - (b & 255)) + Math.Abs((a >> 8 & 255) - (b >> 8 & 255)) + Math.Abs((a >> 16 & 255) - (b >> 16 & 255));
                    if (d > ColourDelta) { diff++; sx += px; sy += py; }
                }
                changed = valid > 60 && diff > valid * ChangedShare;
                if (changed) { fromX = sx / diff; fromY = sy / diff; }
            }

            // keep looking at the same spot unless the spider has walked off
            int c = Math.Max(6, (int)(14 * k)), half = c * N / 2;
            bool moved = !primed || c != cell || M.Len(left + half - x, top + half - y) > 45 * k;
            if (moved)
            {
                cell = c; left = (int)x - half; top = (int)y - half;
                primed = Grab();
            }
            if (primed) Array.Copy(now, before, now.Length);
            lastX = x; lastY = y; lastCurX = curX; lastCurY = curY;
            return changed;
        }

        static bool Near(float ax, float ay, float bx, float by, float r2) => (ax - bx) * (ax - bx) + (ay - by) * (ay - by) < r2;

        bool Grab()
        {
            IntPtr screen = Native.GetDC(IntPtr.Zero);
            if (screen == IntPtr.Zero) return false;
            bool ok = Native.StretchBlt(dc, 0, 0, N, N, screen, left, top, cell * N, cell * N, Native.SRCCOPY);
            Native.ReleaseDC(IntPtr.Zero, screen);
            if (!ok) return false; // e.g. the lock screen
            Native.GdiFlush();
            System.Runtime.InteropServices.Marshal.Copy(bits, now, 0, now.Length);
            return true;
        }

        public void Dispose()
        {
            if (dc == IntPtr.Zero) return;
            Native.SelectObject(dc, old);
            Native.DeleteObject(bmp);
            Native.DeleteDC(dc);
            dc = IntPtr.Zero;
        }
    }
}
