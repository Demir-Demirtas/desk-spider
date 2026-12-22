using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace DeskSpider
{
    /// <summary>Prey seen from above, and the silk that ends up around it.</summary>
    internal static partial class Renderer
    {
        static SolidBrush Paint(int a, int r, int g, int b) => new SolidBrush(Color.FromArgb(a, r, g, b));
        static Pen Line(int a, int r, int g, int b, float w) => new Pen(Color.FromArgb(a, r, g, b), w) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };

        static readonly SolidBrush preyShadow = Paint(40, 0, 0, 0);
        static readonly SolidBrush flyBody = Paint(255, 34, 34, 38), flyThorax = Paint(255, 70, 70, 74), flyWing = Paint(110, 205, 220, 235), flyEye = Paint(255, 140, 40, 30);
        static readonly SolidBrush goldBody = Paint(255, 214, 150, 24), goldThorax = Paint(255, 255, 206, 74), goldWing = Paint(130, 255, 236, 170), goldEye = Paint(255, 120, 40, 20), goldGlow = Paint(15, 255, 205, 60);
        static readonly Pen goldGlint = Line(230, 255, 252, 225, 0.7f);
        static readonly SolidBrush cricketBody = Paint(255, 112, 72, 38), cricketBack = Paint(255, 146, 98, 54), cricketHead = Paint(255, 74, 46, 26), cricketEye = Paint(255, 20, 14, 12);
        static readonly Pen cricketLeg = Line(255, 104, 66, 36, 1.1f), cricketThigh = Line(255, 128, 84, 46, 2.7f), cricketThin = Line(220, 74, 48, 30, 0.45f);
        static readonly SolidBrush mothWing = Paint(255, 188, 168, 138), mothHind = Paint(255, 214, 200, 174), mothBody = Paint(255, 150, 128, 100), mothSpot = Paint(210, 92, 70, 50), mothEye = Paint(255, 30, 22, 18);
        static readonly Pen mothEdge = Line(200, 118, 94, 68, 0.6f), mothFeeler = Line(255, 120, 98, 74, 0.6f);

        /// <summary>Draws prey facing heading. wrapped (0..1) folds in what sticks out while it is wrapped in silk.</summary>
        public static void DrawPrey(Graphics g, float x, float y, float heading, float k, PreyKind kind, bool moving, float time, float shadowDist, float wrapped = 0)
        {
            var st = g.Save();
            g.TranslateTransform(x + shadowDist, y + shadowDist * 1.6f);
            g.RotateTransform(heading * M.Deg);
            g.ScaleTransform(k, k);
            if (kind == PreyKind.Cricket) g.FillEllipse(preyShadow, -12, -4, 23, 8);
            else if (kind == PreyKind.Moth) g.FillEllipse(preyShadow, -8, -9 + 4 * wrapped, 15, 18 - 8 * wrapped);
            else g.FillEllipse(preyShadow, -5f, -3.2f, 10f, 6.4f);
            g.Restore(st);

            st = g.Save();
            g.TranslateTransform(x, y);
            g.RotateTransform(heading * M.Deg);
            g.ScaleTransform(k, k);
            if (kind == PreyKind.Cricket) DrawCricket(g, moving, wrapped);
            else if (kind == PreyKind.Moth) DrawMoth(g, moving ? (float)Math.Abs(Math.Sin(time * 16)) : 0, moving, wrapped);
            else DrawFly(g, kind == PreyKind.GoldenFly, moving ? time * 70 : 0.4f, time);
            g.Restore(st);
        }

        static void DrawFly(Graphics g, bool gold, float wingPhase, float time)
        {
            if (gold) for (float r = 5; r < 13; r++) g.FillEllipse(goldGlow, -r, -r, r * 2, r * 2); // soft enough to look like light
            float spread = 0.55f + 0.45f * (float)Math.Abs(Math.Sin(wingPhase));
            for (int s = -1; s <= 1; s += 2)
            {
                var w = g.Save();
                g.RotateTransform(s * (150 + 22 * spread));
                g.FillEllipse(gold ? goldWing : flyWing, 0, -1.8f, 7.5f, 3.6f);
                g.Restore(w);
            }
            g.FillEllipse(gold ? goldBody : flyBody, -5.5f, -2.3f, 6.5f, 4.6f);
            g.FillEllipse(gold ? goldThorax : flyThorax, -0.8f, -2.2f, 4.6f, 4.4f);
            g.FillEllipse(gold ? goldEye : flyEye, 2.4f, -2.4f, 2.2f, 2.2f);
            g.FillEllipse(gold ? goldEye : flyEye, 2.4f, 0.2f, 2.2f, 2.2f);
            if (!gold) return;
            // a glint that comes and goes
            float ray = 1.4f + 2.2f * (float)Math.Abs(Math.Sin(time * 2.3f));
            g.DrawLine(goldGlint, -2.5f - ray, -1.2f, -2.5f + ray, -1.2f);
            g.DrawLine(goldGlint, -2.5f, -1.2f - ray, -2.5f, -1.2f + ray);
        }

        static void DrawCricket(Graphics g, bool jumping, float wrapped)
        {
            float fold = 1 - 0.6f * wrapped;
            for (int s = -1; s <= 1; s += 2)
            {
                g.DrawLine(cricketLeg, 4, s * 2, 7.5f, s * 7 * fold);
                g.DrawLine(cricketLeg, 7.5f, s * 7 * fold, 11 - 3 * wrapped, s * 8.5f * fold);
                g.DrawLine(cricketLeg, 1.5f, s * 2.5f, -0.5f, s * 8 * fold);
                g.DrawLine(cricketLeg, -0.5f, s * 8 * fold, -3.5f, s * 10.5f * fold);
                // the hind legs are folded when it sits and stretched out behind it in the air
                var hip = new PointF(-1, s * 3);
                var knee = jumping ? new PointF(-11, s * 6) : new PointF(-9.5f, s * 8.5f * fold);
                var foot = jumping ? new PointF(-22, s * 4.5f) : new PointF(-14 + 3 * wrapped, s * 4.5f * fold);
                g.DrawLine(cricketThigh, hip, knee);
                g.DrawLine(cricketLeg, knee, foot);
                g.DrawLine(cricketThin, -10, s * 1.2f, -15.5f + 4 * wrapped, s * 3.2f * fold);
                if (wrapped < 0.5f) g.DrawBezier(cricketThin, 10, s * 1.2f, 15, s * 3, 19, s * 8, 18, s * 14);
            }
            g.FillEllipse(cricketBody, -11.5f, -3.6f, 17, 7.2f);
            g.FillEllipse(cricketBack, -10.5f, -2.7f, 14, 5.4f);
            g.DrawLine(cricketThin, -10, 0, 2.5f, 0);
            g.DrawLine(cricketThin, -7, -1.8f, 1, -0.9f);
            g.DrawLine(cricketThin, -7, 1.8f, 1, 0.9f);
            g.FillEllipse(cricketBody, 2, -3.4f, 5.4f, 6.8f);
            g.FillEllipse(cricketHead, 5.8f, -2.9f, 5, 5.8f);
            g.FillEllipse(cricketEye, 7.6f, -3f, 1.8f, 1.7f);
            g.FillEllipse(cricketEye, 7.6f, 1.3f, 1.8f, 1.7f);
        }

        static readonly PointF[] foreWing = new PointF[4], hindWing = new PointF[4];

        static void DrawMoth(Graphics g, float flap, bool flying, float wrapped)
        {
            // flying: wings out, beating (they look narrower on the way up); sitting: folded back like a roof
            float span = flying ? 1 - 0.55f * flap : 0.62f - 0.3f * wrapped, back = flying ? 0 : 5;
            for (int s = -1; s <= 1; s += 2)
            {
                hindWing[0] = new PointF(0, s * 1.2f); hindWing[1] = new PointF(-3 - back * 0.4f, s * 11 * span);
                hindWing[2] = new PointF(-9, s * 9 * span); hindWing[3] = new PointF(-8, s * 1.5f);
                g.FillClosedCurve(mothHind, hindWing, FillMode.Winding, 0.35f);
                g.DrawClosedCurve(mothEdge, hindWing, 0.35f, FillMode.Winding);
                foreWing[0] = new PointF(3.5f, s * 1.2f); foreWing[1] = new PointF(5.5f - back * 1.5f, s * 15 * span);
                foreWing[2] = new PointF(-0.5f - back * 1.3f, s * 14 * span); foreWing[3] = new PointF(-3 - back * 0.4f, s * 1.5f);
                g.FillClosedCurve(mothWing, foreWing, FillMode.Winding, 0.3f);
                g.DrawClosedCurve(mothEdge, foreWing, 0.3f, FillMode.Winding);
                g.DrawLine(mothEdge, 3 - back * 0.8f, s * 9 * span, -2 - back * 0.6f, s * 8 * span);
                g.FillEllipse(mothSpot, 0.4f - back * 0.5f, s * 7 * span - 1.2f, 2.4f, 2.4f);
                if (wrapped >= 0.5f) continue;
                g.DrawBezier(mothFeeler, 5.5f, s * 0.8f, 7.5f, s * 1.5f, 9, s * 3, 10, s * 5);
                for (int i = 0; i < 4; i++) g.DrawLine(mothFeeler, 7 + i * 0.8f, s * (1.7f + i * 0.8f), 8.4f + i * 0.8f, s * (1.2f + i * 0.8f));
            }
            g.FillEllipse(mothBody, -8, -2, 10, 4);
            g.FillEllipse(mothWing, -1.5f, -2.5f, 6, 5);
            g.FillEllipse(mothBody, 3.5f, -1.7f, 3.4f, 3.4f);
            g.FillEllipse(mothEye, 5, -2f, 1.4f, 1.4f);
            g.FillEllipse(mothEye, 5, 0.6f, 1.4f, 1.4f);
        }

        // ---------------------------------------------------------------- silk

        static readonly SolidBrush silkFill = new SolidBrush(Color.White), silkShine = Paint(70, 255, 255, 255);
        static readonly Pen silkLight = Line(190, 250, 250, 252, 0.55f), silkDark = Line(80, 110, 108, 118, 0.5f), silkTie = Line(200, 214, 218, 226, 0.7f), silkLine = Line(200, 226, 229, 236, 1);

        /// <summary>
        /// The silk around prey, on top of it. More of it covers the prey as wrapped goes from 0 to 1, and as tied
        /// goes from 0 to 1 threads fix it to the web.
        /// </summary>
        public static void DrawSilk(Graphics g, float x, float y, float heading, float k, float halfLength, float halfWidth, float wrapped, float tied, int seed)
        {
            if (wrapped <= 0) return;
            float a = halfLength + 0.8f, b = halfWidth + 0.8f;
            var st = g.Save();
            g.TranslateTransform(x, y);
            g.RotateTransform(heading * M.Deg);
            g.ScaleTransform(k, k);
            if (tied > 0)
                for (int i = 0; i < 9; i++)
                {
                    double t = (i + Noise(seed + i) * 0.7) * Math.PI * 2 / 9;
                    float c = (float)Math.Cos(t), s = (float)Math.Sin(t), len = (6 + 7 * Noise(seed + i + 20)) * tied;
                    g.DrawLine(silkTie, c * a * 0.8f, s * b * 0.8f, c * (a + len), s * (b + len));
                }
            using (var path = new GraphicsPath())
            {
                path.AddEllipse(-a, -b, a * 2, b * 2);
                silkFill.Color = Color.FromArgb((int)(188 * wrapped * wrapped), 228, 226, 219);
                g.FillPath(silkFill, path);
                g.SetClip(path, CombineMode.Intersect);
                int n = (int)(30 * wrapped);
                for (int i = 0; i < n; i++)
                {
                    // threads run around it at an angle, in both directions
                    float at = (Noise(seed + i * 3) * 2.2f - 1.1f) * a, lean = (Noise(seed + i * 3 + 1) - 0.5f) * a * 1.5f, bow = 1.5f + Noise(seed + i * 3 + 2) * 2;
                    g.DrawBezier(i % 3 == 2 ? silkDark : silkLight, at - lean, -b, at - lean * 0.4f + bow, -b * 0.35f, at + lean * 0.4f + bow, b * 0.35f, at + lean, b);
                }
                if (wrapped > 0.7f) g.FillEllipse(silkShine, -a * 0.6f, -b * 0.75f, a * 1.1f, b * 0.7f);
            }
            g.Restore(st);
        }

        /// <summary>The thread between a spider's spinnerets and what it is wrapping or dragging.</summary>
        public static void DrawThread(Graphics g, PointF from, PointF to, float k)
        {
            silkLine.Width = Math.Max(0.7f, 0.8f * k);
            g.DrawLine(silkLine, from, to);
        }
    }
}
