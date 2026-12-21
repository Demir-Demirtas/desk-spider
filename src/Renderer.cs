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
                                bool prey = false, float palp = 0f, float shadowLift = 1f)
        {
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
            g.FillEllipse(shadowSoft, ax - th.AbdW - 1.2f, -th.AbdH - 1.2f, th.AbdW * 2 + 2.4f, th.AbdH * 2 + 2.4f);
            g.FillEllipse(shadowBrush, ax - th.AbdW, -th.AbdH, th.AbdW * 2, th.AbdH * 2);
            g.FillEllipse(shadowBrush, CephX - th.CephW, -th.CephH, th.CephW * 2, th.CephH * 2);
            g.Restore(st);

            // ---- legs
            for (int i = 0; i < 8; i++) DrawLeg(g, th, hips[i], knees[i], feet[i], lw, k);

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
            float r = lw * 0.55f;
            g.FillEllipse(th.LegBandBrush, knee.X - r, knee.Y - r, r * 2, r * 2);
            r = lw * 0.42f;
            g.FillEllipse(th.LegBandBrush, mid.X - r, mid.Y - r, r * 2, r * 2);
        }

        static void DrawBody(Graphics g, Theme th, bool prey, float palp)
        {
            float aw = th.AbdW, ah = th.AbdH, ax = -aw - 1.5f;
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

        static void Eye(Graphics g, Theme th, float x, float y, float r)
        {
            g.FillEllipse(th.EyeBrush, x - r, y - r, r * 2, r * 2);
            float gr = r * 0.4f;
            g.FillEllipse(glint, x - r * 0.45f - gr / 2, y - r * 0.45f - gr / 2, gr, gr);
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
                case Mark.Mirror:
                    // silver plates that catch the light
                    using (var plate = new SolidBrush(Color.FromArgb(235, th.MarkColor)))
                    using (var seam = new Pen(Color.FromArgb(140, 70, 78, 90), 0.5f))
                    using (var shine = new SolidBrush(Color.FromArgb(230, 255, 255, 255)))
                    {
                        float[,] spots = { { -0.6f, 0 }, { -0.25f, -0.45f }, { -0.25f, 0.45f }, { 0.1f, 0 }, { 0.42f, -0.42f }, { 0.42f, 0.42f }, { -0.62f, -0.55f }, { -0.62f, 0.55f }, { 0.65f, 0 } };
                        for (int i = 0; i < spots.GetLength(0); i++)
                        {
                            float x = ax + spots[i, 0] * aw, y = spots[i, 1] * ah, rw = aw * 0.3f, rh = ah * 0.28f;
                            g.FillEllipse(plate, x - rw, y - rh, rw * 2, rh * 2);
                            g.DrawEllipse(seam, x - rw, y - rh, rw * 2, rh * 2);
                            g.FillEllipse(shine, x - rw * 0.2f, y - rh * 0.65f, rw * 0.7f, rh * 0.45f);
                        }
                    }
                    break;
                case Mark.Spiny:
                    // six red spines around a hard, wide shell, and dark pits in rows
                    using (var tip = new SolidBrush(Color.FromArgb(255, 40, 16, 14)))
                    {
                        float[,] spines = { { 0.05f, 1.0f, 0f, 1f }, { 0.55f, 0.78f, 0.45f, 0.9f }, { -0.62f, 0.62f, -0.6f, 0.8f } };
                        for (int i = 0; i < 3; i++)
                            for (int s = -1; s <= 1; s += 2)
                            {
                                float bx = ax + spines[i, 0] * aw, by = s * spines[i, 1] * ah;
                                float dx = spines[i, 2], dy = s * spines[i, 3], dl = M.Len(dx, dy);
                                dx /= dl; dy /= dl;
                                float len = i == 0 ? 6f : 4.6f, half = 1.7f;
                                var tri = new[] { new PointF(bx - dy * half, by + dx * half), new PointF(bx + dx * len, by + dy * len), new PointF(bx + dy * half, by - dx * half) };
                                g.FillPolygon(b, tri);
                                g.FillEllipse(tip, bx + dx * len - 0.6f, by + dy * len - 0.6f, 1.2f, 1.2f);
                            }
                        for (int i = -2; i <= 2; i++)
                        {
                            g.FillEllipse(tip, ax - aw * 0.35f - 0.6f, i * ah * 0.3f - 0.6f, 1.2f, 1.2f);
                            if (i != 0) g.FillEllipse(tip, ax + aw * 0.3f - 0.5f, i * ah * 0.32f - 0.5f, 1f, 1f);
                        }
                    }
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
