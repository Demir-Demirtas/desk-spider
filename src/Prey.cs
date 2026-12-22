using System;
using System.Collections.Generic;
using System.Drawing;

namespace DeskSpider
{
    internal enum PreyKind { Fly, Cricket, Moth, GoldenFly }

    /// <summary>What there is to know about one kind of prey.</summary>
    internal sealed class PreyInfo
    {
        public readonly PreyKind Kind;
        /// <summary>Label is for buttons, Name goes into a sentence.</summary>
        public readonly string Label, Name;
        /// <summary>How many percent it feeds a spider.</summary>
        public readonly float Food;
        /// <summary>Too much for one meal: a spider that is full wraps the rest and keeps it.</summary>
        public readonly bool Big;
        /// <summary>Half its length and half its width when it is wrapped up, in spider units.</summary>
        public readonly float HalfLength, HalfWidth;
        readonly int weight; // how often it comes as a surprise

        PreyInfo(PreyKind kind, string label, string name, float food, bool big, float halfLength, float halfWidth, int weight)
        {
            Kind = kind; Label = label; Name = name; Food = food; Big = big; HalfLength = halfLength; HalfWidth = halfWidth; this.weight = weight;
        }

        static readonly PreyInfo[] all =
        {
            new PreyInfo(PreyKind.Fly, "Fly", "a fly", 45, false, 7, 4.2f, 38),
            new PreyInfo(PreyKind.Cricket, "Cricket", "a cricket", 80, true, 13, 6, 27),
            new PreyInfo(PreyKind.Moth, "Moth", "a moth", 60, true, 9.5f, 6.5f, 27),
            new PreyInfo(PreyKind.GoldenFly, "Golden fly", "a golden fly", 100, false, 7.5f, 4.6f, 8),
        };

        /// <summary>What you can pick yourself. A golden fly only comes as a surprise.</summary>
        public static readonly PreyInfo[] Choices = { all[0], all[1], all[2] };

        public static PreyInfo Of(PreyKind kind) => all[(int)kind];

        public static PreyKind Surprise()
        {
            int total = 0;
            foreach (var p in all) total += p.weight;
            int n = M.Rng.Next(total);
            foreach (var p in all) if ((n -= p.weight) < 0) return p.Kind;
            return PreyKind.Fly;
        }
    }

    /// <summary>
    /// Something to hunt. Flies buzz around and land now and then, moths flutter slowly and sit for longer, crickets
    /// hop across the screen. All of them get stuck in webs. Click-through.
    /// </summary>
    internal sealed class Prey : LayeredWindow
    {
        public readonly PreyInfo Info;
        public readonly float K;
        public float X, Y, Heading;
        /// <summary>Landed: it sits still, so a spider can stalk it.</summary>
        public bool Escaping, Dead, Landed, Stuck;
        public Web StuckIn;
        readonly int size;
        readonly bool hops;
        readonly float speed, wobble, sitMin, sitMax;
        float vx, vy, tx, ty, retarget, life, t, landT, nextLand = 6;
        float hopT, hopTime, hopX, hopY, hopDist, height; // a cricket in the air
        int hopsLeft;
        float drawnX = float.NaN, drawnY, drawnHeading;

        public Prey(PreyKind kind, Rectangle wa, float k) : base(true)
        {
            Info = PreyInfo.Of(kind);
            K = k;
            hops = kind == PreyKind.Cricket;
            switch (kind)
            {
                case PreyKind.Moth: speed = 150; wobble = 1700; sitMin = 4; sitMax = 9; life = 75; break;
                case PreyKind.GoldenFly: speed = 330; wobble = 1300; sitMin = 2; sitMax = 5; life = 60; break;
                case PreyKind.Cricket: sitMin = 2.5f; sitMax = 6; life = 90; break;
                default: speed = 240; wobble = 1100; sitMin = 2.5f; sitMax = 7; life = 60; break;
            }
            size = (int)Math.Ceiling((hops ? 76 : kind == PreyKind.Moth ? 58 : 34) * k);
            bool l = M.Chance(0.5f);
            X = l ? wa.Left - 20 : wa.Right + 20;
            Y = wa.Top + M.Rnd(0.15f, 0.7f) * wa.Height;
            Heading = l ? 0 : (float)Math.PI;
            EnsureSurface(size, size);
        }

        public void Update(float dt, Rectangle wa, float sx, float sy, IList<Web> webs)
        {
            t += dt;
            if (Stuck)
            {
                // struggle in the web
                float jx = (float)Math.Sin(t * 37) * 0.8f * K, jy = (float)Math.Cos(t * 29) * 0.8f * K;
                Render(X + jx, Y + jy, (float)Math.Abs(Math.Sin(t * 3)) > 0.5f, 0.8f * K);
                return;
            }

            life -= dt;
            if (life <= 0 && !Escaping) { Escaping = true; TakeOff(); }
            if (hops) UpdateHopping(dt, wa, sx, sy, webs); else UpdateFlying(dt, wa, sx, sy, webs);

            if (Escaping && (X < wa.Left - 120 || X > wa.Right + 120 || Y < wa.Top - 80)) { Dead = true; return; }
            foreach (var w in webs)
                if (w.Catches(X, Y)) { Stuck = true; StuckIn = w; Landed = false; hopT = 0; height = 0; break; }
        }

        void UpdateFlying(float dt, Rectangle wa, float sx, float sy, IList<Web> webs)
        {
            if (Landed)
            {
                landT -= dt;
                if (landT > 0)
                {
                    if (M.Chance(dt * 0.8f)) Heading += M.Rnd(-0.8f, 0.8f); // turns around on the spot
                    Render(X, Y, false, 1.2f * K);
                    return;
                }
                TakeOff();
            }

            retarget -= dt;
            if (retarget <= 0)
            {
                retarget = M.Rnd(0.4f, 1.3f);
                PickTarget(wa, sx, sy, webs, 0.3f);
            }

            float dx = tx - X, dy = ty - Y, d = Math.Max(1, M.Len(dx, dy));
            float spd = (Escaping ? Math.Max(speed, 420) : speed) * K;
            vx += ((dx / d * spd) - vx) * Math.Min(1, 2.5f * dt) + M.Rnd(-1, 1) * wobble * K * dt;
            vy += ((dy / d * spd) - vy) * Math.Min(1, 2.5f * dt) + M.Rnd(-1, 1) * wobble * K * dt;
            X += vx * dt; Y += vy * dt;
            if (M.Len(vx, vy) > 5) Heading = (float)Math.Atan2(vy, vx);

            nextLand -= dt;
            if (!Escaping && nextLand <= 0 && X > wa.Left + 30 && X < wa.Right - 30 && Y > wa.Top + 30 && Y < wa.Bottom - 30)
            {
                Landed = true; landT = M.Rnd(sitMin, sitMax); nextLand = M.Rnd(4f, 10f); vx = vy = 0;
            }
            Render(X, Y, true, 6 * K);
        }

        void UpdateHopping(float dt, Rectangle wa, float sx, float sy, IList<Web> webs)
        {
            if (hopT > 0)
            {
                hopT -= dt;
                float step = Math.Min(dt, dt + hopT) / hopTime;
                X += hopX * step; Y += hopY * step;
                height = 4 * hopDist * 0.13f * M.Clamp(hopT / hopTime, 0, 1) * (1 - M.Clamp(hopT / hopTime, 0, 1));
                if (hopT <= 0)
                {
                    height = 0;
                    landT = Escaping ? 0.12f : hopsLeft > 0 ? M.Rnd(0.3f, 0.9f) : M.Rnd(sitMin, sitMax);
                    Landed = !Escaping;
                }
                Render(X, Y, height > 0, K + height);
                return;
            }

            landT -= dt;
            if (landT <= 0)
            {
                // a few hops in a row, then a rest
                if (Escaping || hopsLeft <= 0 || M.Len(tx - X, ty - Y) < 50 * K) { PickTarget(wa, sx, sy, webs, 0.4f); hopsLeft = M.Rng.Next(2, 5); }
                hopsLeft--;
                float dx = tx - X, dy = ty - Y, d = Math.Max(1, M.Len(dx, dy));
                hopDist = Escaping ? 190 * K : Math.Min(d, M.Rnd(70, 150) * K);
                Heading = (float)Math.Atan2(dy, dx) + (Escaping ? 0 : M.Rnd(-0.35f, 0.35f));
                hopX = (float)Math.Cos(Heading) * hopDist; hopY = (float)Math.Sin(Heading) * hopDist;
                hopT = hopTime = 0.22f + hopDist / K / 700;
                Landed = false;
                return;
            }
            if (M.Chance(dt * 0.4f)) Heading += M.Rnd(-0.6f, 0.6f);
            Render(X, Y, false, K);
        }

        /// <summary>Somewhere near the spider, or a web.</summary>
        void PickTarget(Rectangle wa, float sx, float sy, IList<Web> webs, float webChance)
        {
            if (Escaping) { tx = X < wa.Left + wa.Width / 2 ? wa.Left - 200 : wa.Right + 200; ty = hops ? Y : wa.Top - 100; }
            else if (webs.Count > 0 && M.Chance(webChance))
            {
                var hub = webs[M.Rng.Next(webs.Count)].HubScreen;
                tx = hub.X + M.Rnd(-60, 60) * K; ty = hub.Y + M.Rnd(-60, 60) * K;
            }
            else
            {
                tx = M.Clamp(sx + M.Rnd(-320, 320) * K, wa.Left + 20, wa.Right - 20);
                ty = M.Clamp(sy + M.Rnd(-260, 260) * K, wa.Top + 20, wa.Bottom - 20);
            }
        }

        void TakeOff() { Landed = false; retarget = 0; landT = 0; }

        /// <summary>It gets away in a hurry (e.g. when a spider lunges and misses).</summary>
        public void Spook()
        {
            if (Stuck) return;
            if (hopT <= 0) TakeOff();
            nextLand = M.Rnd(3f, 6f);
        }

        /// <summary>The web it was stuck in is gone.</summary>
        public void BreakFree()
        {
            Stuck = false;
            StuckIn = null;
            Spook();
        }

        void Render(float x, float y, bool moving, float shadow)
        {
            if (!moving && x == drawnX && y == drawnY && Heading == drawnHeading && Visible) return; // it sits still
            drawnX = moving ? float.NaN : x; drawnY = y; drawnHeading = Heading;
            Clear();
            Renderer.DrawPrey(G, size / 2f, size / 2f, Heading, K, Info.Kind, moving, t, shadow);
            if (!Visible) Show();
            Present((int)(x - size / 2f), (int)(y - size / 2f));
        }
    }
}
