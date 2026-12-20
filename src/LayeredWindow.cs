using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace DeskSpider
{
    /// <summary>
    /// A borderless, always-on-top window with real per-pixel transparency.
    /// We draw with GDI+ straight into a DIB section (no per-frame allocations)
    /// and hand it to UpdateLayeredWindow. Fully transparent pixels let clicks
    /// fall through to whatever is underneath.
    /// </summary>
    internal class LayeredWindow : Form
    {
        bool clickThrough;
        IntPtr memDC, hBitmap, oldBitmap, bits;
        Bitmap surface;
        int capW, capH;

        public Graphics G { get; private set; }
        public int SurfaceW { get; private set; }
        public int SurfaceH { get; private set; }

        public LayeredWindow(bool clickThrough)
        {
            this.clickThrough = clickThrough;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Text = "Desk Spider";
            Bounds = new Rectangle(-32000, -32000, 1, 1);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= Native.WS_EX_LAYERED | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOPMOST;
                if (clickThrough) cp.ExStyle |= Native.WS_EX_TRANSPARENT;
                return cp;
            }
        }

        protected override bool ShowWithoutActivation => true;

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_MOUSEACTIVATE)
            {
                m.Result = (IntPtr)Native.MA_NOACTIVATE;
                return;
            }
            base.WndProc(ref m);
        }

        // Layered windows are painted only through UpdateLayeredWindow.
        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e) { }

        /// <summary>Makes sure the drawing surface is at least w x h. Reuses memory when it can.</summary>
        public void EnsureSurface(int w, int h)
        {
            w = Math.Max(1, w); h = Math.Max(1, h);
            SurfaceW = w; SurfaceH = h;
            if (G != null && w <= capW && h <= capH) return;
            FreeSurface();
            capW = (w + 31) & ~31;
            capH = (h + 31) & ~31;

            var bmi = new Native.BITMAPINFOHEADER
            {
                biSize = System.Runtime.InteropServices.Marshal.SizeOf(typeof(Native.BITMAPINFOHEADER)),
                biWidth = capW,
                biHeight = -capH, // top-down rows, matching System.Drawing.Bitmap layout
                biPlanes = 1,
                biBitCount = 32,
            };
            memDC = Native.CreateCompatibleDC(IntPtr.Zero);
            hBitmap = Native.CreateDIBSection(memDC, ref bmi, 0, out bits, IntPtr.Zero, 0);
            oldBitmap = Native.SelectObject(memDC, hBitmap);
            surface = new Bitmap(capW, capH, capW * 4, PixelFormat.Format32bppPArgb, bits);
            G = Graphics.FromImage(surface);
            G.SmoothingMode = SmoothingMode.AntiAlias;
            G.PixelOffsetMode = PixelOffsetMode.HighQuality;
            G.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            G.CompositingQuality = CompositingQuality.HighSpeed;
        }

        public void Clear()
        {
            G.ResetTransform();
            G.ResetClip();
            G.SetClip(new Rectangle(0, 0, SurfaceW, SurfaceH));
            G.Clear(Color.Transparent);
            G.ResetClip();
        }

        /// <summary>Pushes the current drawing to the screen at (x, y).</summary>
        public void Present(int x, int y, byte opacity = 255)
        {
            if (G == null) return;
            if (!IsHandleCreated) CreateHandle();
            G.Flush(FlushIntention.Sync);
            var dst = new Native.POINT(x, y);
            var size = new Native.SIZE(SurfaceW, SurfaceH);
            var src = new Native.POINT(0, 0);
            var blend = new Native.BLENDFUNCTION
            {
                BlendOp = Native.AC_SRC_OVER,
                SourceConstantAlpha = opacity,
                AlphaFormat = Native.AC_SRC_ALPHA,
            };
            Native.UpdateLayeredWindow(Handle, IntPtr.Zero, ref dst, ref size, memDC, ref src, 0, ref blend, Native.ULW_ALPHA);
        }

        /// <summary>Lets mouse clicks pass through to whatever is underneath (or stops doing so).</summary>
        public void SetClickThrough(bool on)
        {
            if (on == clickThrough) return;
            clickThrough = on;
            if (!IsHandleCreated) return;
            int ex = Native.GetWindowLong(Handle, Native.GWL_EXSTYLE);
            Native.SetWindowLong(Handle, Native.GWL_EXSTYLE, on ? ex | Native.WS_EX_TRANSPARENT : ex & ~Native.WS_EX_TRANSPARENT);
        }

        public void KeepOnTop()
        {
            if (IsHandleCreated && Visible)
                Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0,
                    Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        }

        void FreeSurface()
        {
            G?.Dispose(); G = null;
            surface?.Dispose(); surface = null;
            if (memDC != IntPtr.Zero)
            {
                Native.SelectObject(memDC, oldBitmap);
                Native.DeleteObject(hBitmap);
                Native.DeleteDC(memDC);
                memDC = IntPtr.Zero; hBitmap = IntPtr.Zero;
            }
            capW = capH = 0;
        }

        protected override void Dispose(bool disposing)
        {
            FreeSurface();
            base.Dispose(disposing);
        }
    }
}
