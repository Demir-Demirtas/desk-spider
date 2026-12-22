using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace DeskSpider
{
    /// <summary>
    /// Draws a realistic spider seen from above, as if it were sitting on the glass of
    /// the monitor. Body parts are drawn in spider-local units (x = forward, y = right),
    /// legs are two-segment chains in screen space so feet can stay planted.
    /// Leg index i: 0..3 left side front→back, 4..7 right side front→back.
    /// </summary>
    internal static class Renderer
    {
        static readonly float[] HipAngle = { 30, 62, 100, 135 };
        static readonly float[] FootDist = { 44, 39, 32, 40 };
        internal static readonly float[] L1 = { 20, 17, 15, 19 };
        internal static readonly float[] L2 = { 26, 22, 19, 27 };
        const float CephX = 6f;

        public static int Side(int i) => i < 4 ? -1 : 1;

        public static PointF HipLocal(int i, Theme th)
        {
            int j = i & 3; float a = HipAngle[j] / M.Deg;
            return new PointF(CephX + (float)Math.Cos(a) * th.CephW * 0.85f, Side(i) * (float)Math.Sin(a) * th.CephH * 0.85f);
        }

        /// <summary>Where a relaxed foot sits, in local units. tuck &lt; 1 pulls legs in (resting).</summary>
        public static PointF RestFootLocal(int i, Theme th, float tuck = 1f)
        {
            int j = i & 3; float a = th.FootAngle[j] / M.Deg;
            float d = FootDist[j] * th.LegScale * th.LegLen[j] * tuck;
            return new PointF((float)Math.Cos(a) * d, Side(i) * (float)Math.Sin(a) * d);
        }

        public static PointF ToWorld(PointF local, float x, float y, float heading, float k)
        {
            float c = (float)Math.Cos(heading), s = (float)Math.Sin(heading);
            return new PointF(x + (local.X * c - local.Y * s) * k, y + (local.X * s + local.Y * c) * k);
        }

        // How far each knee bows towards the front, as a share of the leg's visible length (negative: to the back).
        // The four knees spread out like a fan instead of crowding together.
        static readonly float[] Bow = { -0.06f, -0.03f, 0.07f, 0.17f };

        /// <summary>
        /// Knee position for leg i. From above, a leg that is pulled in also arches towards the viewer,
        /// so it looks shorter rather than folding sharply sideways.
        /// </summary>
        static PointF Knee(int i, PointF hip, ref PointF foot, float l1, float l2)
        {
            float dx = foot.X - hip.X, dy = foot.Y - hip.Y;
            float d = (float)Math.Sqrt(dx * dx + dy * dy), max = l1 + l2;
            if (d > max) { dx *= max / d; dy *= max / d; d = max; foot = new PointF(hip.X + dx, hip.Y + dy); }
            float bow = Bow[i & 3];
            bow += Math.Sign(bow) * (1 - d / max) * 0.3f;
            float t = l1 / max, s = Side(i);
            return new PointF(hip.X + dx * t + dy * s * bow, hip.Y + dy * t - dx * s * bow);
        }
        static readonly Pen shadowPen = new Pen(Color.FromArgb(46, 0, 0, 0), 1f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        static readonly SolidBrush shadowBrush = new SolidBrush(Color.FromArgb(58, 0, 0, 0));
        static readonly SolidBrush shadowSoft = new SolidBrush(Color.FromArgb(26, 0, 0, 0));
        static readonly SolidBrush glint = new SolidBrush(Color.FromArgb(220, 255, 255, 255));
        static readonly SolidBrush preyBrush = new SolidBrush(Color.FromArgb(240, 233, 229, 220));
        static readonly Pen preyLines = new Pen(Color.FromArgb(120, 150, 145, 135), 0.4f);
        static readonly SolidBrush fovea = new SolidBrush(Color.FromArgb(110, 0, 0, 0));
        static readonly PointF[] knees = new PointF[8], hips = new PointF[8], feet = new PointF[8];

        /// <summary>
        /// Draws the spider. (cx, cy) is the body centre in window pixels, feetWin are the
        /// eight feet in window pixels. palp animates the mouthparts (0..1).
        /// </summary>
        public static void Draw(Graphics g, float cx, float cy, float heading, float k, Theme th, PointF[] feetWin,
                                bool prey = false, float palp = 0f, float shadowLift = 1f, bool angry = false)
        {
            redEyes = angry;
            float ls = th.LegScale;
            for (int i = 0; i < 8; i++)
            {
                hips[i] = ToWorld(HipLocal(i, th), cx, cy, heading, k);
                feet[i] = feetWin[i];
                float ll = ls * th.LegLen[i & 3] * k;
                knees[i] = Knee(i, hips[i], ref feet[i], L1[i & 3] * ll, L2[i & 3] * ll);
            }

            // ---- shadow on the "glass" (light from the top-left)
            float sx = 1.5f * k * shadowLift, sy = 2.6f * k * shadowLift;
            float lw = th.LegWidth * k;
            for (int i = 0; i < 8; i++)
            {
                shadowPen.Width = lw * 1.1f;
                g.DrawLine(shadowPen, hips[i].X + sx, hips[i].Y + sy, knees[i].X + sx * 1.6f, knees[i].Y + sy * 1.6f);
                shadowPen.Width = lw * 0.75f;
                g.DrawLine(shadowPen, knees[i].X + sx * 1.6f, knees[i].Y + sy * 1.6f, feet[i].X + sx * 0.3f, feet[i].Y + sy * 0.3f);
            }
            var st = g.Save();
            g.TranslateTransform(cx + sx * 1.3f, cy + sy * 1.3f);
            g.RotateTransform(heading * M.Deg);
            g.ScaleTransform(k, k);
            float ax = -th.AbdW - 1.5f;
            if (th.Blocky)
            {
                g.FillRectangle(shadowBrush, ax - th.AbdW, -th.AbdH, th.AbdW * 2, th.AbdH * 2);
                g.FillRectangle(shadowBrush, CephX - th.CephW, -th.CephH, th.CephW * 2, th.CephH * 2);
                g.Restore(st);
            }
            else
            {
                g.FillEllipse(shadowSoft, ax - th.AbdW - 1.2f, -th.AbdH - 1.2f, th.AbdW * 2 + 2.4f, th.AbdH * 2 + 2.4f);
                g.FillEllipse(shadowBrush, ax - th.AbdW, -th.AbdH, th.AbdW * 2, th.AbdH * 2);
                g.FillEllipse(shadowBrush, CephX - th.CephW, -th.CephH, th.CephW * 2, th.CephH * 2);
                g.Restore(st);
            }

            // ---- legs
            for (int i = 0; i < 8; i++) DrawLeg(g, th, hips[i], knees[i], feet[i], lw, k);
            if (th.Fur > 0) DrawLegFur(g, th, k);

            // ---- body
            st = g.Save();
            g.TranslateTransform(cx, cy);
            g.RotateTransform(heading * M.Deg);
            g.ScaleTransform(k, k);
            DrawBody(g, th, prey, palp);
            g.Restore(st);
        }

        /// <summary>Draws a spider standing still, for pictures and icons.</summary>
        public static void DrawStill(Graphics g, float cx, float cy, float heading, float k, Theme th, float shadowLift = 1f)
        {
            for (int i = 0; i < 8; i++) still[i] = ToWorld(RestFootLocal(i, th), cx, cy, heading, k);
            Draw(g, cx, cy, heading, k, th, still, false, 0, shadowLift);
        }
        static readonly PointF[] still = new PointF[8];

        static void DrawLeg(Graphics g, Theme th, PointF hip, PointF knee, PointF foot, float lw, float k)
        {
            var mid = new PointF(knee.X + (foot.X - knee.X) * 0.52f, knee.Y + (foot.Y - knee.Y) * 0.52f);
            var pen = th.LegPen;
            if (th.Blocky) { DrawBlockLeg(g, th, hip, knee, foot, lw); return; }
            if (th.Hairy)
            {
                var f = th.FuzzPen;
                f.Width = lw * 1.0f + 1.5f * k; g.DrawLine(f, hip, knee);
                f.Width = lw * 0.8f + 1.3f * k; g.DrawLine(f, knee, mid);
                f.Width = lw * 0.55f + 1.0f * k; g.DrawLine(f, mid, foot);
            }
            pen.Width = lw; g.DrawLine(pen, hip, knee);
            pen.Width = lw * 0.8f; g.DrawLine(pen, knee, mid);
            pen.Width = lw * 0.52f; g.DrawLine(pen, mid, foot);
            if (th.LegStyle != LegStyle.Rings)
            {
                var band = th.BandPen;
                if (th.LegStyle == LegStyle.Toes)
                {
                    band.Width = lw * 0.75f;
                    g.DrawLine(band, knee.X + (foot.X - knee.X) * 0.72f, knee.Y + (foot.Y - knee.Y) * 0.72f, foot.X, foot.Y);
                    return;
                }
                band.Width = lw * 1.02f;
                g.DrawLine(band, knee.X + (hip.X - knee.X) * 0.22f, knee.Y + (hip.Y - knee.Y) * 0.22f, knee.X, knee.Y);
                g.DrawLine(band, knee.X, knee.Y, knee.X + (foot.X - knee.X) * 0.2f, knee.Y + (foot.Y - knee.Y) * 0.2f);
                return;
            }
            float r = lw * 0.55f;
            g.FillEllipse(th.LegBandBrush, knee.X - r, knee.Y - r, r * 2, r * 2);
            r = lw * 0.42f;
            g.FillEllipse(th.LegBandBrush, mid.X - r, mid.Y - r, r * 2, r * 2);
        }

        /// <summary>Draws the body in local units. belly &lt; 1 shrinks the abdomen (a half-eaten spider).</summary>
        static void DrawBody(Graphics g, Theme th, bool prey, float palp, float belly = 1f)
        {
            if (th.Blocky) { DrawBlockBody(g, th, prey, belly); return; }
            float aw = th.AbdW * belly, ah = th.AbdH * belly, ax = -aw - 1.5f;
            float cw = th.CephW, ch = th.CephH, front = CephX + cw;

            // pedipalps and jaws (under the carapace edge)
            var lp = th.LegPen;
            lp.Width = th.LegWidth * 0.7f;
            for (int s = -1; s <= 1; s += 2)
            {
                float wig = palp * 0.8f * s;
                g.DrawLine(lp, CephX + cw * 0.7f, s * ch * 0.45f, front + 2.6f, s * (3.6f + wig));
                g.DrawLine(lp, front + 2.6f, s * (3.6f + wig), front + 4.6f, s * (2.6f + wig));
            }
            g.FillEllipse(th.ChelBrush, front - 1.2f, -2.9f, 3.4f, 2.6f);
            g.FillEllipse(th.ChelBrush, front - 1.2f, 0.3f, 3.4f, 2.6f);

            if (prey)
            {
                g.FillEllipse(preyBrush, front + 1.5f, -2.6f, 6.5f, 5.2f);
                g.DrawLine(preyLines, front + 2.5f, -2f, front + 6.5f, 1.8f);
                g.DrawLine(preyLines, front + 2.2f, 1.2f, front + 7f, -1.2f);
            }

            // abdomen
            using (var path = new GraphicsPath())
            {
                path.AddEllipse(ax - aw, -ah, aw * 2, ah * 2);
                using (var pg = new PathGradientBrush(path))
                {
                    pg.CenterPoint = new PointF(ax + aw * 0.15f, -ah * 0.25f);
                    pg.CenterColor = th.AbdomenLight;
                    pg.SurroundColors = new[] { th.Abdomen };
                    pg.FocusScales = new PointF(0.35f, 0.3f);
                    g.FillPath(pg, path);
                }
            }
            DrawMarks(g, th, ax, aw, ah);
            if (th.Gloss > 0)
            {
                using (var gb = new SolidBrush(Color.FromArgb((int)(th.Gloss * 150), 255, 255, 255)))
                    g.FillEllipse(gb, ax - aw * 0.1f, -ah * 0.72f, aw * 0.75f, ah * 0.32f);
            }

            if (th.Fur > 0) DrawFur(g, th, ax, aw, ah, 90, 1);

            // waist
            using (var wb = new SolidBrush(th.Carapace)) g.FillEllipse(wb, -2.4f, -1.8f, 4.2f, 3.6f);

            // carapace
            using (var path = new GraphicsPath())
            {
                path.AddEllipse(CephX - cw, -ch, cw * 2, ch * 2);
                using (var pg = new PathGradientBrush(path))
                {
                    pg.CenterPoint = new PointF(CephX + cw * 0.1f, -ch * 0.2f);
                    pg.CenterColor = th.CarapaceLight;
                    pg.SurroundColors = new[] { th.Carapace };
                    pg.FocusScales = new PointF(0.3f, 0.3f);
                    g.FillPath(pg, path);
                }
            }
            if (th.Mark == Mark.Chevrons || th.Mark == Mark.Sapphire)
            {
                th.StripePen.Width = 1.5f;
                g.DrawLine(th.StripePen, CephX - cw * 0.75f, -ch * 0.38f, CephX + cw * 0.55f, -ch * 0.32f);
                g.DrawLine(th.StripePen, CephX - cw * 0.75f, ch * 0.38f, CephX + cw * 0.55f, ch * 0.32f);
            }
            g.FillEllipse(fovea, CephX - 1.6f, -0.5f, 2.2f, 1f);
            if (th.Gloss > 0.3f)
                using (var gb = new SolidBrush(Color.FromArgb((int)(th.Gloss * 120), 255, 255, 255)))
                    g.FillEllipse(gb, CephX - cw * 0.3f, -ch * 0.7f, cw * 0.8f, ch * 0.35f);

            if (th.Fur > 0) DrawFur(g, th, CephX - cw * 0.12f, cw * 0.88f, ch, 50, 2);

            // eyes
            float ex = front - 1.4f;
            if (th.BigEyes)
            {
                Eye(g, th, ex - 0.4f, -1.5f, 1.45f);
                Eye(g, th, ex - 0.4f, 1.5f, 1.45f);
                Eye(g, th, ex - 1.4f, -3.5f, 0.7f);
                Eye(g, th, ex - 1.4f, 3.5f, 0.7f);
                Eye(g, th, ex - 5.0f, -3.6f, 0.6f);
                Eye(g, th, ex - 5.0f, 3.6f, 0.6f);
            }
            else
            {
                Eye(g, th, ex, -0.9f, 0.55f); Eye(g, th, ex, 0.9f, 0.55f);
                Eye(g, th, ex - 0.4f, -2.3f, 0.5f); Eye(g, th, ex - 0.4f, 2.3f, 0.5f);
                Eye(g, th, ex - 1.9f, -1.3f, 0.5f); Eye(g, th, ex - 1.9f, 1.3f, 0.5f);
                Eye(g, th, ex - 2.3f, -2.8f, 0.45f); Eye(g, th, ex - 2.3f, 2.8f, 0.45f);
            }
        }

        static bool redEyes; // while it is out for blood
        static readonly SolidBrush angryEye = new SolidBrush(Color.FromArgb(255, 235, 30, 20));

        static void Eye(Graphics g, Theme th, float x, float y, float r)
        {
            if (redEyes) r *= 1.25f;
            g.FillEllipse(redEyes ? angryEye : th.EyeBrush, x - r, y - r, r * 2, r * 2);
            float gr = r * 0.4f;
            g.FillEllipse(glint, x - r * 0.45f - gr / 2, y - r * 0.45f - gr / 2, gr, gr);
        }

        // ---------------------------------------------------------------- fur

        static readonly GraphicsPath fur = new GraphicsPath();

        /// <summary>A repeatable "random" number from 0 to 1, so that hairs stay put between frames.</summary>
        static float Noise(int n)
        {
            unchecked
            {
                uint h = (uint)n * 2654435761u;
                h ^= h >> 15; h *= 2246822519u; h ^= h >> 13;
                return (h & 0xFFFF) / 65535f;
            }
        }

        /// <summary>A pen for hairs. No line is thinner than a pixel, so finer hairs are made fainter instead.</summary>
        static Pen HairPen(Graphics g, Theme th, float width, int alpha)
        {
            float scale;
            using (var m = g.Transform) { var e = m.Elements; scale = M.Len(e[0], e[1]); }
            float px = width * scale;
            var pen = th.FurPen;
            pen.Width = px < 1 ? 1 / scale : width;
            pen.Color = Color.FromArgb((int)(alpha * M.Clamp(px, 0.3f, 1)), th.FurColor);
            return pen;
        }

        /// <summary>Hairs on an oval body part: faint ones combed back over it, and a longer fringe all around.</summary>
        static void DrawFur(Graphics g, Theme th, float x, float rw, float rh, int count, int seed)
        {
            fur.Reset();
            for (int i = 0; i < count; i++)
            {
                double a = i * 2.39996; // golden angle: evenly spread
                float r = (float)Math.Sqrt((i + 0.5f) / count) * 0.92f;
                Hair(x + (float)Math.Cos(a) * rw * r, (float)Math.Sin(a) * rh * r,
                    (float)Math.Cos(a) * r - 0.9f, (float)Math.Sin(a) * r, th.Fur * 0.7f, seed * 1000 + i * 3);
            }
            g.DrawPath(HairPen(g, th, 0.35f, 120), fur);

            fur.Reset();
            int rim = (int)((rw + rh) * 5);
            for (int i = 0; i < rim; i++)
            {
                double a = i * Math.PI * 2 / rim;
                float c = (float)Math.Cos(a), s = (float)Math.Sin(a);
                Hair(x + c * rw * 0.9f, s * rh * 0.9f, c - 0.35f, s, th.Fur * 1.15f, seed * 2000 + i * 3);
            }
            g.DrawPath(HairPen(g, th, 0.4f, 230), fur);
        }

        static void Hair(float x, float y, float dx, float dy, float length, int seed)
        {
            dx += (Noise(seed) - 0.5f) * 0.6f; dy += (Noise(seed + 1) - 0.5f) * 0.6f;
            float d = Math.Max(0.2f, M.Len(dx, dy)), len = length * (0.6f + 0.6f * Noise(seed + 2));
            fur.StartFigure();
            fur.AddLine(x, y, x + dx / d * len, y + dy / d * len);
        }

        /// <summary>Hairs sticking out along both sides of every leg.</summary>
        static void DrawLegFur(Graphics g, Theme th, float k)
        {
            fur.Reset();
            for (int i = 0; i < 8; i++)
            {
                LegHairs(hips[i], knees[i], th.Fur * k, th.LegWidth * 0.4f * k, k, i * 200);
                LegHairs(knees[i], feet[i], th.Fur * 0.75f * k, th.LegWidth * 0.3f * k, k, i * 200 + 100);
            }
            g.DrawPath(HairPen(g, th, 0.36f * k, 210), fur);
        }

        static void LegHairs(PointF a, PointF b, float len, float half, float k, int seed)
        {
            float dx = b.X - a.X, dy = b.Y - a.Y, d = M.Len(dx, dy);
            if (d < 1) return;
            dx /= d; dy /= d;
            int n = Math.Min(18, (int)(d / (1.6f * k)));
            for (int i = 1; i < n; i++)
                for (int s = -1; s <= 1; s += 2)
                {
                    float t = d * (i + Noise(seed + i * 4 + s) * 0.6f) / n, l = len * (0.6f + 0.6f * Noise(seed + i * 4 + s + 1));
                    float x = a.X + dx * t - dy * s * half, y = a.Y + dy * t + dx * s * half; // from the edge of the leg
                    fur.StartFigure();
                    fur.AddLine(x, y, x + (dx * 0.45f - dy * s * 0.9f) * l, y + (dy * 0.45f + dx * s * 0.9f) * l);
                }
        }

        // ---------------------------------------------------------------- cubes

        static readonly SolidBrush cell = new SolidBrush(Color.Black);
        static readonly Pen blockPen = new Pen(Color.Black);

        static void DrawBlockLeg(Graphics g, Theme th, PointF hip, PointF knee, PointF foot, float lw)
        {
            void Beam(PointF a, PointF b, float w, Color top)
            {
                float dx = b.X - a.X, dy = b.Y - a.Y, d = Math.Max(0.01f, M.Len(dx, dy)), e = w * 0.35f / d;
                var from = new PointF(a.X - dx * e, a.Y - dy * e);
                var to = new PointF(b.X + dx * e, b.Y + dy * e);
                blockPen.Color = Theme.Darken(top, 0.6f); blockPen.Width = w;
                g.DrawLine(blockPen, from, to);
                blockPen.Color = top; blockPen.Width = w * 0.62f;
                g.DrawLine(blockPen, a, b);
            }
            Beam(knee, foot, lw * 0.85f, th.Leg);
            Beam(hip, knee, lw, th.LegBand);
        }

        /// <summary>The top of a box: a grid of cells in slightly different shades, darker along the edge.</summary>
        static void Block(Graphics g, float x, float y, float w, float h, int cols, int rows, Color dark, Color light, int seed)
        {
            // whole cells without smoothing, or thin gaps show between them
            var old = g.SmoothingMode;
            cell.Color = Theme.Darken(dark, 0.62f);
            g.FillRectangle(cell, x, y, w, h);
            const float edge = 0.7f;
            float cw = (w - edge * 2) / cols, ch = (h - edge * 2) / rows;
            g.SmoothingMode = SmoothingMode.None;
            for (int i = 0; i < cols; i++)
                for (int j = 0; j < rows; j++)
                {
                    float t = Noise(seed + i * 31 + j * 7);
                    cell.Color = Color.FromArgb(255, (int)M.Lerp(dark.R, light.R, t), (int)M.Lerp(dark.G, light.G, t), (int)M.Lerp(dark.B, light.B, t));
                    g.FillRectangle(cell, x + edge + i * cw, y + edge + j * ch, cw, ch);
                }
            g.SmoothingMode = old;
        }

        static void DrawBlockBody(Graphics g, Theme th, bool prey, float belly)
        {
            float aw = th.AbdW * belly, ah = th.AbdH * belly, cw = th.CephW, ch = th.CephH, front = CephX + cw;
            if (prey) g.FillRectangle(preyBrush, front + 1.5f, -2.6f, 5.5f, 5.2f);
            Block(g, -3f, -3.4f, 5f, 6.8f, 2, 3, th.Leg, th.LegBand, 5);
            if (belly > 0.1f)
            {
                Block(g, -aw * 2 - 1.5f, -ah, aw * 2, ah * 2, 6, 5, th.Abdomen, th.AbdomenLight, 11);
                // a zigzag of bright cells down the back
                float s = aw * 2 / 7;
                for (int i = 0; i < 4; i++)
                    g.FillRectangle(th.MarkBrush, -aw * 2 - 1.5f + s * (i * 1.5f + 0.9f), (i % 2 == 0 ? -s : 0), s, s);
            }
            Block(g, CephX - cw, -ch, cw * 2, ch * 2, 4, 4, th.Carapace, th.CarapaceLight, 23);
            var eye = redEyes ? angryEye : th.MarkBrush;
            for (int s = -1; s <= 1; s += 2)
            {
                g.FillRectangle(eye, front - 2.6f, s * 2.4f - 1.1f, 2.2f, 2.2f);
                g.FillRectangle(eye, front - 5.2f, s * 4.6f - 0.7f, 1.4f, 1.4f);
                g.FillRectangle(th.ChelBrush, front, s * 1.7f - 1f, 2.2f, 2f);
            }
        }

        // ---------------------------------------------------------------- remains

        // the order in which legs are torn off; the last two are left over as scraps
        static readonly int[] TornOrder = { 2, 5, 0, 7, 3, 6, 1, 4 };

        /// <summary>A dead spider with its legs curled in. eaten (0..1) is how much of it is gone:
        /// legs are torn off, lie about and vanish one by one while the abdomen shrinks. scatter spreads the pieces.</summary>
        public static void DrawRemains(Graphics g, float cx, float cy, float heading, float k, Theme th, float eaten, float scatter)
        {
            redEyes = false;
            float lw = th.LegWidth * k;
            for (int n = 0; n < 8; n++)
            {
                int i = TornOrder[n];
                float torn = 0.02f + n * 0.1f; // torn off here, eaten a little later
                if (n < 6 && eaten > torn + 0.16f) continue;
                float ll = th.LegScale * th.LegLen[i & 3] * k;
                var hip = ToWorld(HipLocal(i, th), cx, cy, heading, k);
                var foot = ToWorld(RestFootLocal(i, th, 0.5f), cx, cy, heading, k);
                var knee = Knee(i, hip, ref foot, L1[i & 3] * ll, L2[i & 3] * ll);
                var st = g.Save();
                if (eaten > torn || scatter > 0)
                {
                    float off = (eaten > torn ? 9f : 0f) + scatter * 16f;
                    float ox = knee.X - cx, oy = knee.Y - cy, od = Math.Max(0.01f, M.Len(ox, oy));
                    g.TranslateTransform(knee.X + ox / od * off * k, knee.Y + oy / od * off * k);
                    g.RotateTransform((Noise(i + 40) - 0.5f) * (eaten > torn ? 150 : 80 * scatter));
                    g.TranslateTransform(-knee.X, -knee.Y);
                }
                shadowPen.Width = lw;
                g.DrawLine(shadowPen, hip.X + k, hip.Y + 1.6f * k, knee.X + k, knee.Y + 1.6f * k);
                g.DrawLine(shadowPen, knee.X + k, knee.Y + 1.6f * k, foot.X + k, foot.Y + 1.6f * k);
                DrawLeg(g, th, hip, knee, foot, lw, k);
                g.Restore(st);
            }
            float belly = 1 - 0.75f * M.Clamp((eaten - 0.25f) / 0.7f, 0, 1);
            var body = g.Save();
            g.TranslateTransform(cx, cy);
            g.RotateTransform(heading * M.Deg);
            g.ScaleTransform(k, k);
            g.FillEllipse(shadowBrush, -th.AbdW * 2 * belly, -th.AbdH * belly + 1.6f, th.AbdW * 2 * belly, th.AbdH * 2 * belly);
            g.FillEllipse(shadowBrush, CephX - th.CephW + 1, -th.CephH + 1.6f, th.CephW * 2, th.CephH * 2);
            DrawBody(g, th, false, 0, belly);
            g.Restore(body);
        }

        // ---------------------------------------------------------------- broom

        /// <summary>A straw broom. (x, y) is the middle of the bristle tips; lean tilts it, in degrees.</summary>
        public static void DrawBroom(Graphics g, float x, float y, float k, float lean)
        {
            var st = g.Save();
            g.TranslateTransform(x, y);
            g.RotateTransform(28 + lean);
            g.ScaleTransform(k, k);
            using (var wood = new Pen(Color.FromArgb(255, 150, 98, 52), 4.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            using (var shine = new Pen(Color.FromArgb(255, 192, 138, 84), 1.3f))
            using (var straw = new SolidBrush(Color.FromArgb(255, 214, 170, 84)))
            using (var strand = new Pen(Color.FromArgb(255, 166, 120, 48), 0.8f))
            using (var cord = new Pen(Color.FromArgb(255, 176, 48, 40), 2f))
            {
                g.DrawLine(wood, 0, -34, 0, -104);
                g.DrawLine(shine, -0.8f, -36, -0.8f, -103);
                float bend = -lean * 0.18f; // the tips drag behind
                g.FillPolygon(straw, new[] { new PointF(-5, -38), new PointF(5, -38), new PointF(10, -24), new PointF(17 + bend, 0), new PointF(-17 + bend, 0), new PointF(-10, -24) });
                for (int i = -4; i <= 4; i++) g.DrawLine(strand, i * 1.1f, -36, i * 3.9f + bend, i % 2 == 0 ? 1.5f : -1);
                g.DrawLine(cord, -6.6f, -33, 6.6f, -33);
                g.DrawLine(cord, -8.2f, -28.5f, 8.2f, -28.5f);
            }
            g.Restore(st);
        }

        static void DrawMarks(Graphics g, Theme th, float ax, float aw, float ah)
        {
            var b = th.MarkBrush;
            switch (th.Mark)
            {
                case Mark.Chevrons:
                    th.MarkPen.Width = 1.1f;
                    using (var dark = new SolidBrush(Color.FromArgb(120, Theme.Darken(th.Abdomen, 0.6f))))
                        g.FillEllipse(dark, ax - aw * 0.15f, -ah * 0.22f, aw * 0.95f, ah * 0.44f);
                    for (int i = 0; i < 4; i++)
                    {
                        float x = ax - aw * 0.75f + i * aw * 0.36f, w = ah * (0.55f - i * 0.06f);
                        g.DrawLine(th.MarkPen, x - 1.6f, -w, x, -w * 0.25f);
                        g.DrawLine(th.MarkPen, x - 1.6f, w, x, w * 0.25f);
                    }
                    break;
                case Mark.RedSpots:
                    g.FillEllipse(b, ax - aw * 0.85f, -0.9f, 2.4f, 1.8f);
                    g.FillEllipse(b, ax - aw * 0.45f, -0.7f, 1.6f, 1.4f);
                    g.FillEllipse(b, ax + aw * 0.05f, -0.6f, 1.3f, 1.2f);
                    break;
                case Mark.WhiteSpots:
                    using (var band = new Pen(th.MarkColor, 1.3f))
                        g.DrawArc(band, ax - aw * 0.2f, -ah * 0.85f, aw * 1.0f, ah * 1.7f, -70, 140);
                    for (int s = -1; s <= 1; s += 2)
                    {
                        g.FillEllipse(b, ax - aw * 0.35f, s * ah * 0.45f - 0.9f, 1.9f, 1.8f);
                        g.FillEllipse(b, ax - aw * 0.75f, s * ah * 0.3f - 0.7f, 1.4f, 1.4f);
                    }
                    break;
                case Mark.Cross:
                    for (int i = 0; i < 5; i++) g.FillEllipse(b, ax - aw * 0.75f + i * aw * 0.33f - 0.8f, -0.8f, 1.6f, 1.6f);
                    for (int s = -1; s <= 1; s += 2)
                    {
                        g.FillEllipse(b, ax + aw * 0.08f - 0.8f, s * ah * 0.33f - 0.8f, 1.6f, 1.6f);
                        g.FillEllipse(b, ax + aw * 0.12f - 0.7f, s * ah * 0.62f - 0.7f, 1.4f, 1.4f);
                    }
                    using (var dark = new Pen(Color.FromArgb(90, Theme.Darken(th.Abdomen, 0.5f)), 0.8f))
                    {
                        g.DrawArc(dark, ax - aw * 0.95f, -ah * 0.9f, aw * 1.6f, ah * 1.8f, 120, 120);
                    }
                    break;
                case Mark.Peacock:
                    // the fan: rings of orange and red over iridescent blue, with a pale fringe at the back
                    using (var clip = new GraphicsPath())
                    {
                        clip.AddEllipse(ax - aw, -ah, aw * 2, ah * 2);
                        var st = g.Save();
                        g.SetClip(clip, CombineMode.Intersect);
                        float fx = ax + aw * 1.05f;
                        using (var red = new Pen(Color.FromArgb(235, 214, 40, 30), 1.5f))
                        for (int i = 0; i < 4; i++)
                        {
                            float r = aw * (0.55f + i * 0.42f);
                            th.MarkPen.Width = 1.5f;
                            g.DrawEllipse(i % 2 == 0 ? th.MarkPen : red, fx - r, -r * 0.95f, r * 2, r * 1.9f);
                        }
                        g.FillEllipse(b, ax + aw * 0.25f, -1.1f, aw * 0.8f, 2.2f);
                        g.Restore(st);
                    }
                    using (var fringe = new Pen(Color.FromArgb(200, 240, 236, 226), 0.9f))
                        g.DrawArc(fringe, ax - aw, -ah, aw * 2, ah * 2, 115, 130);
                    break;
                case Mark.Smiley:
                    // the famous red "happy face"
                    g.FillEllipse(b, ax + aw * 0.28f - 1.6f, -ah * 0.4f - 1.4f, 3.2f, 2.8f);
                    g.FillEllipse(b, ax + aw * 0.28f - 1.6f, ah * 0.4f - 1.4f, 3.2f, 2.8f);
                    th.MarkPen.Width = 1.4f;
                    g.DrawArc(th.MarkPen, ax - aw * 0.55f, -ah * 0.6f, aw * 1.1f, ah * 1.2f, 125, 110);
                    using (var cheek = new SolidBrush(Color.FromArgb(90, th.MarkColor)))
                        g.FillEllipse(cheek, ax - aw * 0.9f, -1.5f, 3f, 3f);
                    break;
                case Mark.Sapphire:
                    th.MarkPen.Width = 0.9f;
                    using (var dark = new SolidBrush(Color.FromArgb(150, Theme.Darken(th.Abdomen, 0.5f))))
                        g.FillEllipse(dark, ax - aw * 0.85f, -ah * 0.2f, aw * 1.7f, ah * 0.4f);
                    for (int i = 0; i < 5; i++)
                    {
                        float x = ax - aw * 0.7f + i * aw * 0.34f, w = ah * (0.75f - Math.Abs(i - 2) * 0.08f);
                        g.DrawLine(th.MarkPen, x, -ah * 0.25f, x - 1.4f, -w);
                        g.DrawLine(th.MarkPen, x, ah * 0.25f, x - 1.4f, w);
                    }
                    break;
                case Mark.Saddle:
                    using (var dark = new SolidBrush(Color.FromArgb(130, th.MarkColor)))
                    {
                        g.FillEllipse(dark, ax - aw * 0.55f, -ah * 0.45f, aw * 1.2f, ah * 0.9f);
                        g.FillEllipse(dark, ax - aw * 0.85f, -ah * 0.25f, aw * 0.5f, ah * 0.5f);
                    }
                    break;
                case Mark.Crab:
                    th.MarkPen.Width = 1.6f;
                    g.DrawArc(th.MarkPen, ax - aw * 0.85f, -ah * 0.85f, aw * 1.7f, ah * 1.7f, 200, 120);
                    g.DrawArc(th.MarkPen, ax - aw * 0.85f, -ah * 0.85f, aw * 1.7f, ah * 1.7f, 40, 120);
                    for (int s = -1; s <= 1; s += 2) g.FillEllipse(b, ax - aw * 0.3f - 0.7f, s * ah * 0.25f - 0.7f, 1.4f, 1.4f);
                    break;
            }
        }

        // ---------------------------------------------------------------- fly

        static readonly SolidBrush flyBody = new SolidBrush(Color.FromArgb(255, 34, 34, 38));
        static readonly SolidBrush flyThorax = new SolidBrush(Color.FromArgb(255, 70, 70, 74));
        static readonly SolidBrush flyWing = new SolidBrush(Color.FromArgb(110, 205, 220, 235));
        static readonly SolidBrush flyEye = new SolidBrush(Color.FromArgb(255, 140, 40, 30));
        static readonly SolidBrush flyShadow = new SolidBrush(Color.FromArgb(40, 0, 0, 0));

        /// <summary>House fly seen from above, facing heading.</summary>
        public static void DrawFly(Graphics g, float x, float y, float heading, float k, float wingPhase, float shadowDist)
        {
            var st = g.Save();
            g.TranslateTransform(x + shadowDist, y + shadowDist * 1.6f);
            g.RotateTransform(heading * M.Deg);
            g.ScaleTransform(k, k);
            g.FillEllipse(flyShadow, -5f, -3.2f, 10f, 6.4f);
            g.Restore(st);

            st = g.Save();
            g.TranslateTransform(x, y);
            g.RotateTransform(heading * M.Deg);
            g.ScaleTransform(k, k);
            float spread = 0.55f + 0.45f * (float)Math.Abs(Math.Sin(wingPhase));
            for (int s = -1; s <= 1; s += 2)
            {
                var w = g.Save();
                g.RotateTransform(s * (150 + 22 * spread));
                g.FillEllipse(flyWing, 0, -1.8f, 7.5f, 3.6f);
                g.Restore(w);
            }
            g.FillEllipse(flyBody, -5.5f, -2.3f, 6.5f, 4.6f);
            g.FillEllipse(flyThorax, -0.8f, -2.2f, 4.6f, 4.4f);
            g.FillEllipse(flyEye, 2.4f, -2.4f, 2.2f, 2.2f);
            g.FillEllipse(flyEye, 2.4f, 0.2f, 2.2f, 2.2f);
            g.Restore(st);
        }
    }
}
