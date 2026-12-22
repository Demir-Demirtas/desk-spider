using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace DeskSpider
{
    /// <summary>
    /// A realistic orb web in a corner of the screen. It is built thread by thread,
    /// in the same order a real orb weaver works: frame and anchor lines, radii, hub, then the
    /// sticky spiral from the outside in. The spider follows the point being laid. Click-through.
    /// </summary>
    internal sealed class Web : LayeredWindow
    {
        struct Stroke { public PointF A, B; public bool Draw, Sticky; public float Speed, Len; }

        public readonly Rectangle WorkArea;
        public readonly int Corner; // 0 top-left, 1 top-right, 2 bottom-left, 3 bottom-right
        public readonly Spider OwnerSpider;
        const float Pace = 2.4f; // how briskly the spider spins
        readonly float k, size;
        readonly int left, top;
        readonly PointF hub;
        readonly float stickyOuter;
        readonly List<Stroke> strokes = new List<Stroke>();
        int strokeIndex;
        float strokePos, pauseT, nextPause = 3;
        PointF lastPoint;
        public bool Done { get; private set; }
        public float SpiralBuilt { get; private set; } // 0..1 of the sticky spiral

        static readonly Pen shadowPen = new Pen(Color.FromArgb(50, 0, 0, 0), 1f);
        static readonly Pen silkPen = new Pen(Color.FromArgb(190, 196, 201, 210), 1f);
        static readonly Pen stickyPen = new Pen(Color.FromArgb(205, 214, 218, 226), 1f);
        static readonly SolidBrush glue = new SolidBrush(Color.FromArgb(170, 255, 255, 255));
        static readonly SolidBrush glueShadow = new SolidBrush(Color.FromArgb(30, 0, 0, 0));

        public Web(Rectangle wa, int corner, float k, Spider owner) : base(true)
        {
            WorkArea = wa; Corner = corner; this.k = k; OwnerSpider = owner;
            var rng = new Random(Environment.TickCount ^ corner * 7919);
            float R = (float)(95 + rng.NextDouble() * 35) * k;
            size = (float)Math.Ceiling(R * 2.5f);
            bool right = corner == 1 || corner == 3, bottom = corner >= 2;
            left = (int)(right ? wa.Right - size : wa.Left);
            top = (int)(bottom ? wa.Bottom - size : wa.Top);

            // local coordinates: (0,0) is the window's top-left; edges we can anchor to:
            float edgeX = right ? size : 0, edgeY = bottom ? size : 0;
            float sxDir = right ? -1 : 1, syDir = bottom ? -1 : 1; // direction from the corner into the screen
            hub = new PointF(edgeX + sxDir * R * 1.12f, edgeY + syDir * R * 1.08f);

            // ---- frame: an irregular polygon around the hub
            int nFrame = 6;
            var frame = new PointF[nFrame];
            double rot = rng.NextDouble() * Math.PI;
            for (int i = 0; i < nFrame; i++)
            {
                double a = rot + i * Math.PI * 2 / nFrame + (rng.NextDouble() - 0.5) * 0.35;
                float d = R * (float)(1.0 + rng.NextDouble() * 0.22);
                var p = new PointF(hub.X + (float)Math.Cos(a) * d, hub.Y + (float)Math.Sin(a) * d);
                frame[i] = new PointF(M.Clamp(p.X, 3, size - 3), M.Clamp(p.Y, 3, size - 3));
            }

            // anchor lines from the frame corners nearest the two screen edges
            int nearX = 0, nearY = 0;
            for (int i = 1; i < nFrame; i++)
            {
                if (Math.Abs(frame[i].X - edgeX) < Math.Abs(frame[nearX].X - edgeX)) nearX = i;
                if (Math.Abs(frame[i].Y - edgeY) < Math.Abs(frame[nearY].Y - edgeY)) nearY = i;
            }
            var anchorX = new PointF(edgeX - sxDir * 1, frame[nearX].Y + syDir * R * 0.15f);
            var anchorY = new PointF(frame[nearY].X + sxDir * R * 0.2f, edgeY - syDir * 1);
            var bridgeA = new PointF(edgeX - sxDir, edgeY + syDir * R * 0.35f);
            var bridgeB = new PointF(edgeX + sxDir * R * 0.4f, edgeY - syDir);

            PointF at = anchorY;
            Draw(ref at, anchorY, frame[nearY], 45);
            for (int i = 0; i < nFrame; i++)
                Draw(ref at, frame[(nearY + i) % nFrame], frame[(nearY + i + 1) % nFrame], 45);
            Travel(ref at, frame[nearX]);
            Draw(ref at, frame[nearX], anchorX, 45);
            Travel(ref at, bridgeA);
            Draw(ref at, bridgeA, bridgeB, 40);

            // ---- radii
            int nRad = 15 + rng.Next(4);
            var ends = new PointF[nRad];
            var lens = new float[nRad];
            for (int n = 0; n < nRad; n++)
            {
                double a = n * Math.PI * 2 / nRad + (rng.NextDouble() - 0.5) * 0.12;
                var dir = new PointF((float)Math.Cos(a), (float)Math.Sin(a));
                lens[n] = RayToPolygon(hub, dir, frame);
                ends[n] = new PointF(hub.X + dir.X * lens[n], hub.Y + dir.Y * lens[n]);
            }
            Travel(ref at, hub);
            int stride = 7;
            while (Gcd(stride, nRad) != 1) stride++;
            for (int n = 0; n < nRad; n++)
            {
                // walk out along an existing thread, across the frame, then lay the new radius back to the hub
                int m = (n * stride) % nRad; // spread the work around like a real spider
                Travel(ref at, ends[m]);
                Draw(ref at, ends[m], hub, 50);
            }

            // ---- hub: a small dense tangle
            float hr = 7 * k;
            PointF prev = hub;
            for (int i = 1; i <= nRad * 2; i++)
            {
                int n = i % nRad;
                float f = 0.25f + 0.75f * i / (nRad * 2f);
                var p = new PointF(hub.X + (ends[n].X - hub.X) / lens[n] * hr * f, hub.Y + (ends[n].Y - hub.Y) / lens[n] * hr * f);
                Draw(ref at, prev, p, 22);
                prev = p;
            }

            // ---- sticky spiral, outside in, after a free zone around the hub
            float spacing = (float)(8.0 + rng.NextDouble() * 1.5) * k;
            float inner = 17 * k;
            stickyOuter = 0.9f;
            var spiral = new List<PointF>();
            for (int q = 0; ; q++)
            {
                bool any = false;
                for (int n = 0; n < nRad; n++)
                {
                    float outer = Math.Min(lens[n] * stickyOuter, R * 0.92f);
                    float r = outer - spacing * (q + n / (float)nRad) + (float)(rng.NextDouble() - 0.5) * spacing * 0.3f;
                    if (r < inner) continue;
                    any = true;
                    spiral.Add(new PointF(hub.X + (ends[n].X - hub.X) / lens[n] * r, hub.Y + (ends[n].Y - hub.Y) / lens[n] * r));
                }
                if (!any) break;
            }
            if (spiral.Count > 1)
            {
                Travel(ref at, spiral[0]);
                for (int i = 1; i < spiral.Count; i++)
                {
                    // skip the jump where a turn ends near the hub and the next starts farther out
                    if (M.Len(spiral[i].X - spiral[i - 1].X, spiral[i].Y - spiral[i - 1].Y) > R * 0.6f) { Travel(ref at, spiral[i]); continue; }
                    var s = new Stroke { A = spiral[i - 1], B = spiral[i], Draw = true, Sticky = true, Speed = 36 * Pace * k };
                    s.Len = M.Len(s.B.X - s.A.X, s.B.Y - s.A.Y);
                    strokes.Add(s);
                    at = s.B;
                }
            }
            Travel(ref at, hub);

            EnsureSurface((int)size, (int)size);
            Clear();
            lastPoint = strokes.Count > 0 ? strokes[0].A : hub;
        }

        void Draw(ref PointF at, PointF a, PointF b, float speed)
        {
            if (M.Len(a.X - at.X, a.Y - at.Y) > 0.5f) Travel(ref at, a);
            var s = new Stroke { A = a, B = b, Draw = true, Speed = speed * Pace * k };
            s.Len = M.Len(b.X - a.X, b.Y - a.Y);
            if (s.Len > 0.1f) strokes.Add(s);
            at = b;
        }

        void Travel(ref PointF at, PointF to)
        {
            var s = new Stroke { A = at, B = to, Draw = false, Speed = 65 * Pace * k };
            s.Len = M.Len(to.X - at.X, to.Y - at.Y);
            if (s.Len > 0.1f) strokes.Add(s);
            at = to;
        }

        static int Gcd(int a, int b) => b == 0 ? a : Gcd(b, a % b);

        static float RayToPolygon(PointF o, PointF d, PointF[] poly)
        {
            float best = float.MaxValue;
            for (int i = 0; i < poly.Length; i++)
            {
                var a = poly[i]; var b = poly[(i + 1) % poly.Length];
                float ex = b.X - a.X, ey = b.Y - a.Y;
                float den = d.X * ey - d.Y * ex;
                if (Math.Abs(den) < 1e-5f) continue;
                float t = ((a.X - o.X) * ey - (a.Y - o.Y) * ex) / den;
                float u = ((a.X - o.X) * d.Y - (a.Y - o.Y) * d.X) / den;
                if (t > 0 && u >= 0 && u <= 1 && t < best) best = t;
            }
            return best == float.MaxValue ? 40 : best;
        }

        PointF ToScreen(PointF p) => new PointF(left + p.X, top + p.Y);
        public PointF HubScreen => ToScreen(hub);
        public PointF BuildPointScreen => ToScreen(strokeIndex < strokes.Count ? Lerp(strokes[strokeIndex], strokePos) : hub);

        static PointF Lerp(Stroke s, float pos)
        {
            float t = s.Len > 0 ? M.Clamp(pos / s.Len, 0, 1) : 1;
            return new PointF(s.A.X + (s.B.X - s.A.X) * t, s.A.Y + (s.B.Y - s.A.Y) * t);
        }

        /// <summary>Lays more silk. Returns where the spider is and which way it faces; speed is 0 while it pauses.</summary>
        public PointF Advance(float dt, out float heading, out bool moving)
        {
            heading = 0; moving = false;
            if (Done || strokes.Count == 0) { Done = true; return HubScreen; }

            if (pauseT > 0) pauseT -= dt;
            else
            {
                nextPause -= dt;
                if (nextPause <= 0) { pauseT = M.Rnd(0.2f, 0.7f); nextPause = M.Rnd(4f, 10f); }
                float budget = dt;
                var g = G;
                while (budget > 0 && strokeIndex < strokes.Count)
                {
                    var s = strokes[strokeIndex];
                    float step = s.Speed * budget;
                    float remaining = s.Len - strokePos;
                    if (step >= remaining)
                    {
                        budget -= remaining / s.Speed;
                        strokePos = s.Len;
                    }
                    else { strokePos += step; budget = 0; }
                    var p = Lerp(s, strokePos);
                    if (s.Draw) Lay(g, lastPoint, p, s.Sticky);
                    lastPoint = p;
                    if (strokePos >= s.Len)
                    {
                        strokeIndex++;
                        strokePos = 0;
                        if (strokeIndex < strokes.Count) lastPoint = strokes[strokeIndex].A;
                    }
                }
                moving = true;
                Present(left, top);
            }

            int si = Math.Min(strokeIndex, strokes.Count - 1);
            var cur = strokes[si];
            heading = (float)Math.Atan2(cur.B.Y - cur.A.Y, cur.B.X - cur.A.X);
            int sticky = 0, stickyDone = 0;
            for (int i = 0; i < strokes.Count; i++) if (strokes[i].Sticky) { sticky++; if (i < strokeIndex) stickyDone++; }
            SpiralBuilt = sticky == 0 ? 1 : stickyDone / (float)sticky;
            if (strokeIndex >= strokes.Count) Done = true;
            return ToScreen(Lerp(cur, strokeIndex >= strokes.Count ? cur.Len : strokePos));
        }

        int glueCounter;
        void Lay(Graphics g, PointF a, PointF b, bool sticky)
        {
            float w = Math.Max(0.6f, 0.75f * k);
            shadowPen.Width = w * 1.4f;
            g.DrawLine(shadowPen, a.X + 0.9f * k, a.Y + 1.5f * k, b.X + 0.9f * k, b.Y + 1.5f * k);
            var pen = sticky ? stickyPen : silkPen;
            pen.Width = w;
            g.DrawLine(pen, a, b);
            if (sticky && ++glueCounter % 3 == 0)
            {
                float r = Math.Max(0.45f, 0.55f * k);
                g.FillEllipse(glueShadow, b.X - r + 0.8f * k, b.Y - r + 1.3f * k, r * 2, r * 2);
                g.FillEllipse(glue, b.X - r, b.Y - r, r * 2, r * 2);
            }
        }

        /// <summary>True if a point is on the built part of the sticky spiral (flies get caught here).</summary>
        public bool Catches(float x, float y)
        {
            if (SpiralBuilt < 0.25f) return false;
            float dx = x - (left + hub.X), dy = y - (top + hub.Y);
            float d = M.Len(dx, dy);
            return d > 14 * k && d < size * 0.33f;
        }

        public void ShowWeb()
        {
            if (!Visible) Show();
            Present(left, top);
        }
    }

    /// <summary>A house fly. It buzzes around, lands now and then, and gets stuck in webs. Click-through.</summary>
    internal sealed class Fly : LayeredWindow
    {
        public float X, Y, VX, VY, Heading;
        public bool Escaping, Dead, Landed, Stuck;
        public Web StuckIn;
        float tx, ty, retarget, life = 60, t, landT, nextLand = 6, buzz;
        readonly float k;
        readonly int size;

        public Fly(Rectangle wa, float k) : base(true)
        {
            this.k = k;
            size = (int)Math.Ceiling(34 * k);
            bool l = M.Chance(0.5f);
            X = l ? wa.Left - 20 : wa.Right + 20;
            Y = wa.Top + M.Rnd(0.15f, 0.7f) * wa.Height;
            EnsureSurface(size, size);
        }

        public void Update(float dt, Rectangle wa, float sx, float sy, IList<Web> webs)
        {
            t += dt;
            if (!Stuck) life -= dt;
            if (life <= 0 && !Escaping) { Escaping = true; Landed = false; }

            if (Stuck)
            {
                // struggle in the web
                buzz += dt;
                float jx = (float)Math.Sin(t * 37) * 0.8f * k, jy = (float)Math.Cos(t * 29) * 0.8f * k;
                Render(X + jx, Y + jy, (float)Math.Abs(Math.Sin(t * 3)) > 0.5f, 0.8f * k);
                return;
            }

            if (Landed)
            {
                landT -= dt;
                if (landT <= 0) { Landed = false; retarget = 0; }
                else
                {
                    if (M.Chance(dt * 0.8f)) Heading += M.Rnd(-0.8f, 0.8f); // turns around on the spot
                    Render(X, Y, false, 1.2f * k);
                    return;
                }
            }

            retarget -= dt;
            if (retarget <= 0)
            {
                retarget = M.Rnd(0.4f, 1.3f);
                if (Escaping) { tx = X < wa.Left + wa.Width / 2 ? wa.Left - 200 : wa.Right + 200; ty = wa.Top - 100; }
                else if (webs.Count > 0 && M.Chance(0.25f))
                {
                    var w = webs[M.Rng.Next(webs.Count)];
                    tx = w.HubScreen.X + M.Rnd(-60, 60) * k; ty = w.HubScreen.Y + M.Rnd(-60, 60) * k;
                }
                else
                {
                    tx = M.Clamp(sx + M.Rnd(-320, 320) * k, wa.Left + 20, wa.Right - 20);
                    ty = M.Clamp(sy + M.Rnd(-260, 260) * k, wa.Top + 20, wa.Bottom - 20);
                }
            }

            float dx = tx - X, dy = ty - Y, d = Math.Max(1, M.Len(dx, dy));
            float spd = (Escaping ? 420 : 240) * k;
            VX += ((dx / d * spd) - VX) * Math.Min(1, 2.5f * dt) + M.Rnd(-1, 1) * 1100 * k * dt;
            VY += ((dy / d * spd) - VY) * Math.Min(1, 2.5f * dt) + M.Rnd(-1, 1) * 1100 * k * dt;
            X += VX * dt; Y += VY * dt;
            if (M.Len(VX, VY) > 5) Heading = (float)Math.Atan2(VY, VX);

            if (Escaping && (X < wa.Left - 120 || X > wa.Right + 120 || Y < wa.Top - 80)) { Dead = true; return; }

            foreach (var w in webs)
                if (w.Catches(X, Y)) { Stuck = true; StuckIn = w; Landed = false; break; }

            nextLand -= dt;
            if (!Escaping && !Stuck && nextLand <= 0 && X > wa.Left + 30 && X < wa.Right - 30 && Y > wa.Top + 30 && Y < wa.Bottom - 30)
            {
                Landed = true; landT = M.Rnd(2.5f, 7f); nextLand = M.Rnd(4f, 10f); VX = VY = 0;
            }
            Render(X, Y, true, 6 * k);
        }

        /// <summary>The fly takes off in a hurry (e.g. when a spider lunges and misses).</summary>
        public void Spook()
        {
            if (Stuck) return;
            Landed = false;
            retarget = 0;
            nextLand = M.Rnd(3f, 6f);
        }

        void Render(float x, float y, bool flying, float shadow)
        {
            Clear();
            Renderer.DrawFly(G, size / 2f, size / 2f, Heading, k, flying ? t * 70 : 0.4f, shadow);
            if (!Visible) Show();
            Present((int)(x - size / 2f), (int)(y - size / 2f));
        }
    }

    /// <summary>A small note: a break reminder or news about a spider. Click to dismiss.</summary>
    internal sealed class SignWindow : LayeredWindow
    {
        public bool Dismissed;
        public readonly int Left0, Top0, W, H;
        static readonly SolidBrush paper = new SolidBrush(Color.FromArgb(246, 255, 252, 240));
        static readonly SolidBrush ink = new SolidBrush(Color.FromArgb(255, 60, 52, 44));
        static readonly SolidBrush hint = new SolidBrush(Color.FromArgb(190, 130, 120, 105));
        static readonly Pen border = new Pen(Color.FromArgb(120, 140, 120, 90), 1f);
        static readonly SolidBrush shadow = new SolidBrush(Color.FromArgb(40, 0, 0, 0));

        public SignWindow(string text, Rectangle wa, float k, string hintText = "click to dismiss", int width = 210, bool second = false) : base(false)
        {
            float s = Math.Max(1f, k * 1.3f);
            W = (int)(width * s); H = (int)(74 * s);
            Left0 = wa.Left + (wa.Width - W) / 2; Top0 = wa.Top + (int)((second ? 122 : 40) * s); // below a break reminder
            EnsureSurface(W, H);
            Cursor = System.Windows.Forms.Cursors.Hand;
            MouseUp += (o, e) => Dismissed = true;
            Clear();
            var g = G;
            g.FillRectangle(shadow, 4 * s, 5 * s, W - 7 * s, H - 7 * s);
            var rect = new RectangleF(1, 1, W - 6 * s, H - 6 * s);
            g.FillRectangle(paper, rect);
            g.DrawRectangle(border, rect.X, rect.Y, rect.Width, rect.Height);
            using (var f = new Font("Segoe UI", 13f * s, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var f2 = new Font("Segoe UI", 9.5f * s, FontStyle.Regular, GraphicsUnit.Pixel))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                g.DrawString(text, f, ink, new RectangleF(rect.X + 8, rect.Y + 2, rect.Width - 16, rect.Height - 16 * s), sf);
                g.DrawString(hintText, f2, hint, new RectangleF(rect.X, rect.Bottom - 16 * s, rect.Width, 14 * s), sf);
            }
            Show();
            Present(Left0, Top0);
        }
    }
}
