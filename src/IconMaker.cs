using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace DeskSpider
{
    /// <summary>
    /// Draws assets/spider.ico with the app's own renderer. Only used while developing:
    /// DeskSpider.exe --make-icon assets\spider.ico
    /// </summary>
    internal static class IconMaker
    {
        static readonly int[] Sizes = { 16, 20, 24, 32, 40, 48, 64, 256 };

        public static Bitmap Draw(int size)
        {
            // legs get relatively thicker as the icon gets smaller, or they would vanish
            float leg = size <= 16 ? 4.6f : size <= 20 ? 4.3f : size <= 24 ? 4f : size <= 32 ? 3.6f : size <= 48 ? 3.2f : size <= 64 ? 2.9f : 2.5f;
            float edge = size <= 24 ? 0.9f : size <= 64 ? 1.1f : 0.8f;
            int ss = size > 64 ? 4 : 8, big = size * ss;
            float k = big / (80f + leg + edge * 2);
            using (var b = new Bitmap(big, big, PixelFormat.Format32bppPArgb))
            {
                using (var g = Graphics.FromImage(b))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    // a thin dark edge first, then the spider itself
                    foreach (float grow in new[] { edge, 0f })
                        Renderer.DrawStill(g, big / 2f, big / 2f + 1.5f * k, -(float)Math.PI / 2, k, Theme.ForIcon(leg, grow, size >= 64), 0);
                }
                var r = new Bitmap(size, size, PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(r))
                using (var ia = new ImageAttributes())
                {
                    ia.SetWrapMode(WrapMode.TileFlipXY);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(b, new Rectangle(0, 0, size, size), 0, 0, big, big, GraphicsUnit.Pixel, ia);
                }
                return r;
            }
        }

        public static void Save(string path)
        {
            var images = new List<byte[]>();
            foreach (int s in Sizes)
                using (var b = Draw(s)) images.Add(s >= 256 ? Png(b) : Dib(b));
            using (var w = new BinaryWriter(File.Create(path)))
            {
                w.Write((short)0); w.Write((short)1); w.Write((short)Sizes.Length);
                int offset = 6 + 16 * Sizes.Length;
                for (int i = 0; i < Sizes.Length; i++)
                {
                    byte dim = (byte)(Sizes[i] >= 256 ? 0 : Sizes[i]);
                    w.Write(dim); w.Write(dim); w.Write((byte)0); w.Write((byte)0);
                    w.Write((short)1); w.Write((short)32);
                    w.Write(images[i].Length); w.Write(offset);
                    offset += images[i].Length;
                }
                foreach (var d in images) w.Write(d);
            }
        }

        static byte[] Png(Bitmap b)
        {
            using (var m = new MemoryStream()) { b.Save(m, ImageFormat.Png); return m.ToArray(); }
        }

        static byte[] Dib(Bitmap b)
        {
            int n = b.Width;
            using (var m = new MemoryStream())
            using (var w = new BinaryWriter(m))
            {
                w.Write(40); w.Write(n); w.Write(n * 2); w.Write((short)1); w.Write((short)32);
                for (int i = 0; i < 6; i++) w.Write(0);
                for (int y = n - 1; y >= 0; y--)
                    for (int x = 0; x < n; x++) w.Write(b.GetPixel(x, y).ToArgb());
                int stride = (n + 31) / 32 * 4; // 1-bit mask for very old programs
                for (int y = n - 1; y >= 0; y--)
                {
                    var row = new byte[stride];
                    for (int x = 0; x < n; x++) if (b.GetPixel(x, y).A == 0) row[x / 8] |= (byte)(0x80 >> (x & 7));
                    w.Write(row);
                }
                w.Flush();
                return m.ToArray();
            }
        }
    }

    /// <summary>The exe's own icon at exactly the size asked for.</summary>
    internal static class AppIcon
    {
        public static Icon Get(int size)
        {
            try
            {
                var h = new IntPtr[1];
                if (Native.PrivateExtractIcons(Application.ExecutablePath, 0, size, size, h, null, 1, 0) > 0 && h[0] != IntPtr.Zero)
                {
                    try { using (var borrowed = Icon.FromHandle(h[0])) return (Icon)borrowed.Clone(); }
                    finally { Native.DestroyIcon(h[0]); }
                }
            }
            catch { }
            return SystemIcons.Application;
        }
    }
}
