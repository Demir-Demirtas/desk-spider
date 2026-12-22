using System;
using System.Drawing;
using System.Windows.Forms;

namespace DeskSpider
{
    /// <summary>What is left of a spider that lost a fight. It stays until you sweep it up; clicking it hands you the broom.</summary>
    internal sealed class Corpse : LayeredWindow
    {
        public readonly string PetName;
        public readonly float K;
        public float X, Y;
        /// <summary>How much has been eaten, and how much is still to be swept away (both 0..1).</summary>
        public float Eaten { get; private set; }
        public float Mess { get; private set; } = 1;
        public bool HasMeat => Eaten < 0.97f;
        public float Radius => size / 2f;
        public readonly Theme Theme;
        public readonly float Heading;
        readonly int size;
        float drawnEaten = -1;

        public Corpse(Spider dead, PetManager mgr) : base(false)
        {
            PetName = dead.Name; Theme = dead.Theme; K = dead.K; X = dead.X; Y = dead.Y; Heading = dead.Heading;
            size = (int)Math.Ceiling(Math.Max(130, Theme.Reach * 2.1f) * K);
            EnsureSurface(size, size);
            Cursor = Cursors.Hand;
            MouseUp += (s, e) => { if (e.Button == MouseButtons.Left) mgr.TakeBroom(); else if (e.Button == MouseButtons.Right) mgr.ShowMenu(this, null); };
        }

        public void Bite(float amount)
        {
            Eaten = Math.Min(1, Eaten + amount);
            if (Eaten - drawnEaten > 0.012f) Render();
        }

        /// <summary>The broom moved over it by (dx, dy).</summary>
        public void Sweep(float dx, float dy)
        {
            X += dx * 0.3f; Y += dy * 0.3f;
            Mess = Math.Max(0, Mess - M.Len(dx, dy) / (420 * K));
            Render();
        }

        public void Render()
        {
            drawnEaten = Eaten;
            Clear();
            Renderer.DrawRemains(G, size / 2f, size / 2f, Heading, K, Theme, Eaten, 1 - Mess);
            if (!Visible) Show();
            Present((int)(X - size / 2f), (int)(Y - size / 2f), (byte)(255 * Math.Min(1, Mess * 1.6f)));
        }
    }

    /// <summary>
    /// The broom hangs on the mouse cursor. Moving it over remains sweeps them up. Clicks go through it,
    /// and it puts itself away when everything is clean or when it isn't used for a while.
    /// </summary>
    internal sealed class Broom : LayeredWindow
    {
        readonly float k;
        readonly int w, h;
        float lean, unused, done;
        int lastX = int.MinValue, lastY;
        float lastLean;
        public bool PutAway { get; private set; }

        public Broom(float k) : base(true)
        {
            this.k = k = Math.Max(0.7f, k);
            w = (int)(190 * k); h = (int)(150 * k);
            EnsureSurface(w, h);
        }

        public void Update(float dt, float x, float y, float dx, float dy, System.Collections.Generic.List<Corpse> corpses)
        {
            lean += (M.Clamp(dx / dt * 0.03f, -32, 32) - lean) * Math.Min(1, 10 * dt);
            unused += dt;
            foreach (var c in corpses)
            {
                if ((dx == 0 && dy == 0) || Distance(c.X, c.Y, x - dx, y - dy, x, y) > 26 * c.K + 16 * k) continue;
                c.Sweep(dx, dy);
                unused = 0;
            }
            if (corpses.Count == 0) done += dt;
            if (done > 0.7f || unused > 25) { PutAway = true; return; }
            int ix = (int)x, iy = (int)y;
            if (ix == lastX && iy == lastY && Math.Abs(lean - lastLean) < 0.3f) return;
            lastX = ix; lastY = iy;
            if (Math.Abs(lean - lastLean) >= 0.3f || !Visible)
            {
                lastLean = lean;
                Clear();
                Renderer.DrawBroom(G, w * 0.35f, h - 14 * k, k, lean);
            }
            if (!Visible) Show();
            Present((int)(x - w * 0.35f), (int)(y - (h - 14 * k)));
        }

        /// <summary>From a point to the line the broom moved along since the last tick.</summary>
        static float Distance(float px, float py, float ax, float ay, float bx, float by)
        {
            float vx = bx - ax, vy = by - ay, l = vx * vx + vy * vy;
            float t = l > 0 ? M.Clamp(((px - ax) * vx + (py - ay) * vy) / l, 0, 1) : 0;
            return M.Len(px - ax - vx * t, py - ay - vy * t);
        }
    }
}
