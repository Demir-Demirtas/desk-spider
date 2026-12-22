using System;
using System.Drawing;
using System.Windows.Forms;

namespace DeskSpider
{
    internal enum Mode { Idle, Walk, Flee, Hunt, HuntCursor, Eat, Spin, Rest, Held, Starve, Attack, Defend, Fight, EatSpider, Wrap, Haul }
    internal enum Goal { None, Spin, RestInWeb, EatStuckPrey, Starve, Larder }

    /// <summary>
    /// One spider seen from above, crawling around on the screen. Behaviour is modelled on
    /// real spiders: long motionless pauses, short bursts of movement, bolting from sudden
    /// movement, stalking prey (and the mouse cursor), building an orb web to rest in when left alone,
    /// and keeping what it can't eat yet in that web, wrapped in silk.
    /// </summary>
    internal sealed class Spider : IDisposable
    {
        const float Pi = (float)Math.PI;
        readonly PetManager mgr;
        public readonly SpiderLook Look;
        public Theme Theme;
        public bool IsMain => mgr.Spiders.Count > 0 && mgr.Spiders[0] == this;
        public float K => k;
        /// <summary>Roughly how far from its centre the spider reaches, in screen pixels.</summary>
        public float Radius => Theme.Reach * k;
        public readonly LayeredWindow Win;
        float k;
        int winSize;
        bool visible = true, dirty = true;

        public float X, Y, Heading;
        float velX, velY;
        public Mode Mode = Mode.Walk;
        float modeTime, modeDuration;

        // walking
        float tx, ty, cruise, burstT, pauseT;
        Goal goal;

        // legs (feet are planted in screen space)
        readonly Legs legs = new Legs();

        float tuck = 1f, tuckTarget = 1f, shadowLift = 1f;

        // reactions
        float startleFreeze, lungeT, palp, lastInteraction;
        bool inWeb;
        public Web MyWeb;
        bool startleNearby;
        float startleX, startleY, nearCooldown;
        readonly ScreenWatcher watcher = new ScreenWatcher();

        // hunting the mouse cursor
        float huntCooldown = M.Rnd(15, 35), aimT, grabT;
        bool backingOff, redEyes;

        // hunger, and what it leads to
        /// <summary>Below WarnAt you are warned; below RageAt it attacks (with violence mode on); at 0 it lies down until it is fed.</summary>
        public const float WarnAt = 15, RageAt = 10;
        const float WarningTime = 60; // there is always this long between the warning and the first attack
        float warnedAt = -1, attackCooldown, preyCheck;
        Spider foe;
        Corpse meal;

        // prey in its jaws, and silk work
        /// <summary>From here on it eats from its larder.</summary>
        public const float HungryAt = 60;
        const float EatRate = 5; // percent a second
        PreyInfo bite;
        float biteFood;
        Bundle work; // what it is wrapping, dragging, eating from or on its way to
        float wrapDir = 1;

        // feelings
        public float Hunger = 80, Energy = 90;
        public string Name { get => Look.Name; set => Look.Name = value; }
        float time;

        // mouse
        bool pressed, dragging;
        Point downPt;
        float grabX, grabY;

        public Spider(PetManager mgr, SpiderLook look, float k)
        {
            this.mgr = mgr;
            Look = look;
            Theme = look.Theme;
            Hunger = look.Hunger; Energy = look.Energy;
            Win = new LayeredWindow(false);
            Win.MouseDown += OnMouseDown;
            Win.MouseMove += OnMouseMove;
            Win.MouseUp += OnMouseUp;
            SetScale(k);

            // crawl in from the edge of the screen
            var b = Screen.PrimaryScreen.Bounds;
            int edge = M.Rng.Next(3); // never from the bottom, where the taskbar is
            float ex = M.Rnd(b.Left + b.Width * 0.2f, b.Right - b.Width * 0.2f);
            float ey = M.Rnd(b.Top + b.Height * 0.2f, b.Bottom - b.Height * 0.2f);
            switch (edge)
            {
                case 0: X = ex; Y = b.Top - 40 * k; break;
                case 1: X = b.Right + 40 * k; Y = ey; break;
                default: X = b.Left - 40 * k; Y = ey; break;
            }
            float cx = b.Left + b.Width / 2f, cy = b.Top + b.Height / 2f;
            Heading = (float)Math.Atan2(cy - Y, cx - X);
            StartWalk(X + (float)Math.Cos(Heading) * M.Rnd(180, 320) * k, Y + (float)Math.Sin(Heading) * M.Rnd(180, 320) * k, 110);
            lastInteraction = 0;
            ResetFeet();
            Win.Show();
        }

        // ------------------------------------------------------------------ public API

        public string StatsLine => $"{Name}: full {Hunger:0}%, energy {Energy:0}%";
        public bool IsResting => Mode == Mode.Rest;
        /// <summary>So hungry that it no longer moves until there is food.</summary>
        public bool Starving => Hunger <= 0;
        public bool Hungry => Hunger < HungryAt;
        public bool Raging => mgr.S.Violence && !Starving && Hunger < RageAt && warnedAt >= 0 && time - warnedAt > WarningTime;
        public bool NeedsWarning => mgr.S.Violence && !Starving && Hunger < WarnAt && warnedAt < 0;
        public void Warned() => warnedAt = time;
        /// <summary>Too weak or too busy to be frightened.</summary>
        bool Fearless => Starving || Raging || Mode == Mode.Attack || Mode == Mode.Defend || Mode == Mode.Fight || Mode == Mode.EatSpider;

        /// <summary>What the spider is up to, for the control panel.</summary>
        public string Activity
        {
            get
            {
                switch (Mode)
                {
                    case Mode.Starve: return inWeb ? "Starving in its web, needs food" : "Starving in a corner, needs food";
                    case Mode.Attack: return "Attacking " + (foe?.Name ?? "a spider");
                    case Mode.Defend: return "Defending itself";
                    case Mode.Fight: return "Fighting " + (foe?.Name ?? "a spider");
                    case Mode.EatSpider: return "Eating " + (meal?.PetName ?? "a spider");
                    case Mode.Walk: return goal == Goal.Starve ? "Starving, looking for a place to rest" : Raging ? "Furious with hunger" : goal == Goal.Spin ? "Going to its web" : goal == Goal.RestInWeb ? "Going home to its web" : goal == Goal.EatStuckPrey ? "Going to get trapped prey" : goal == Goal.Larder ? "Going to its wrapped prey" : "Wandering around";
                    case Mode.Flee: return "Running away";
                    case Mode.Hunt: return "Stalking " + (mgr.Prey?.Info.Name ?? "prey");
                    case Mode.HuntCursor: return "Stalking your cursor";
                    case Mode.Eat: return "Eating " + (work?.Contents ?? bite?.Name ?? "prey");
                    case Mode.Wrap: return "Wrapping " + (work?.Contents ?? "prey") + " in silk";
                    case Mode.Haul: return "Dragging " + (work?.Contents ?? "prey") + " to its web";
                    case Mode.Spin: return "Spinning a web";
                    case Mode.Rest: return !inWeb ? "Resting" : MyWeb != null && MyWeb.Larder.Count > 0 ? $"Resting in its web, {MyWeb.Larder.Count} wrapped up" : "Resting in its web";
                    case Mode.Held: return "Being carried";
                    default: return Raging ? "Furious with hunger" : "Sitting still";
                }
            }
        }

        /// <summary>Holding prey in its jaws.</summary>
        public bool HasMouthful => Mode == Mode.Eat && work == null;

        public void SetScale(float newK)
        {
            k = newK;
            // room for the longest legs, plus the shadow and the stride
            winSize = (int)Math.Ceiling(Math.Max(165, 2 * (Theme.Reach + 22)) * k);
            Win.EnsureSurface(winSize, winSize);
            ResetFeet();
            dirty = true;
        }

        /// <summary>Picks up a new species, colour or size from Look.</summary>
        public void ApplyLook(float newK)
        {
            Theme = Look.Theme;
            SetScale(newK);
        }

        public void SetVisible(bool v)
        {
            visible = v;
            watcher.Reset();
            if (!v) Win.Hide(); else { Win.Show(); dirty = true; }
        }

        public void KeepOnTop() => Win.KeepOnTop();
        public void TickStatsOnly(float dt) => UpdateStats(dt);
        public void ForgetWeb() { MyWeb = null; if (inWeb) { inWeb = false; if (Mode == Mode.Rest || Mode == Mode.Spin || Mode == Mode.Starve) EnterIdle(1, 3); } }

        public void Nap()
        {
            if (Mode == Mode.Held || Fearless) return;
            if (MyWeb != null && MyWeb.Done) GoTo(MyWeb.HubScreen, Goal.RestInWeb, 90);
            else StartRest(false);
        }

        public void WakeUp() { if (Mode == Mode.Rest) EnterIdle(0.5f, 2); }

        public void RequestWeb()
        {
            if (Mode == Mode.Held || Fearless) return;
            if (MyWeb == null) MyWeb = mgr.CreateWeb(this);
            if (MyWeb == null) return;
            if (!MyWeb.Done) GoTo(MyWeb.BuildPointScreen, Goal.Spin, 100);
            else GoTo(MyWeb.HubScreen, Goal.RestInWeb, 90);
        }

        /// <summary>Walk over to a spot (used for the break-reminder note).</summary>
        public void Visit(float x, float y)
        {
            if (Mode == Mode.Held || Fearless) return;
            StartWalk(x, y, 130);
            pauseT = 0; burstT = 99;
        }

        /// <summary>Something on screen changed suddenly (another window came up, etc).</summary>
        public void Startle()
        {
            if (Mode == Mode.Held || Mode == Mode.Flee || Fearless || startleFreeze > 0) return;
            lastInteraction = time;
            startleFreeze = M.Rnd(0.08f, 0.3f);
            startleNearby = false;
        }

        /// <summary>Checks whether the picture close to the spider changed a lot, and bolts away from it if so.</summary>
        public void LookAround(bool ignore)
        {
            if (ignore || !visible || Mode == Mode.Held || Mode == Mode.Flee || Fearless) { watcher.Reset(); return; }
            if (!watcher.Look(X, Y, k, mgr.CursorX, mgr.CursorY, mgr.CoveredByUs, out float fx, out float fy)) return;
            if (startleFreeze > 0 || nearCooldown > 0) return;
            lastInteraction = time;
            startleFreeze = M.Rnd(0.05f, 0.15f);
            startleNearby = true;
            startleX = fx; startleY = fy;
            nearCooldown = 1.5f;
        }

        public void KeepInside()
        {
            var b = mgr.ScreenAt(X, Y);
            X = M.Clamp(X, b.Left + 10, b.Right - 10);
            Y = M.Clamp(Y, b.Top + 10, b.Bottom - 10);
            ResetFeet();
            EnterIdle(0.5f, 2);
        }

        // ------------------------------------------------------------------ loop

        public void Update(float dt)
        {
            time += dt;
            modeTime += dt;
            float px = X, py = Y, ph = Heading;
            UpdateStats(dt);
            CheckThreats(dt);
            if (Starving) LieDownOrEat();
            else if (Raging) LookForVictims(dt);

            switch (Mode)
            {
                case Mode.Idle: UpdateIdle(dt); break;
                case Mode.Walk: UpdateWalk(dt); break;
                case Mode.Flee: if (MoveToward(tx, ty, cruise, 16, dt)) EnterIdle(1.5f, 5f); break;
                case Mode.Hunt: UpdateHunt(dt); break;
                case Mode.HuntCursor: UpdateHuntCursor(dt); break;
                case Mode.Eat: UpdateEat(dt); break;
                case Mode.Wrap: UpdateWrap(dt); break;
                case Mode.Haul: UpdateHaul(dt); break;
                case Mode.Spin: UpdateSpin(dt); break;
                case Mode.Rest: UpdateRest(dt); break;
                case Mode.Held: UpdateHeld(); break;
                case Mode.Attack: UpdateAttack(dt); break;
                case Mode.Defend: UpdateDefend(dt); break;
                case Mode.EatSpider: UpdateEatSpider(dt); break;
            }

            mgr.KeepOffTaskbar(ref X, ref Y);

            // never get in the way of a click while playing with the cursor
            if (backingOff && M.Len(mgr.CursorX - X, mgr.CursorY - Y) > 60 * k) backingOff = false;
            Win.SetClickThrough(Mode == Mode.HuntCursor || backingOff);
            bool angry = Raging || Mode == Mode.Attack;
            if (angry != redEyes) { redEyes = angry; dirty = true; }

            velX = (X - px) / dt; velY = (Y - py) / dt;
            tuck = M.Approach(tuck, tuckTarget, dt * 0.6f);
            shadowLift = M.Approach(shadowLift, Mode == Mode.Held ? 4f : 1f, dt * 12f);
            bool feetMoving = UpdateFeet(dt) | RaiseFrontLegs();
            if (X != px || Y != py || Heading != ph || feetMoving || Mode == Mode.Eat || Mode == Mode.EatSpider || Mode == Mode.Wrap || Mode == Mode.Haul || grabT > 0 || Mode == Mode.Held
                || Math.Abs(tuck - tuckTarget) > 0.001f || Math.Abs(shadowLift - 1f) > 0.01f)
                dirty = true;

            if (visible && dirty) { Render(); dirty = false; }
        }

        void UpdateStats(float dt)
        {
            Hunger = Math.Max(0, Hunger - dt * 100f / 14400f);
            if (Hunger > WarnAt + 5) warnedAt = -1;
            if (Mode == Mode.Rest || Mode == Mode.Starve) Energy = Math.Min(100, Energy + dt * 100f / 240f);
            else if (Mode == Mode.Idle) Energy = Math.Max(0, Energy - dt * 100f / 14400f);
            else Energy = Math.Max(0, Energy - dt * 100f / 2400f);
        }

        // ------------------------------------------------------------------ threats

        void CheckThreats(float dt)
        {
            huntCooldown -= dt;
            nearCooldown -= dt;
            attackCooldown -= dt;
            if (Mode == Mode.Held) return;
            if (Fearless) { startleFreeze = 0; return; }
            float d = M.Len(mgr.CursorX - X, mgr.CursorY - Y);
            if (d < 240 * k && mgr.CursorSpeed > 40) lastInteraction = time;

            if (startleFreeze > 0)
            {
                startleFreeze -= dt;
                if (startleFreeze <= 0)
                {
                    if (startleNearby) Flee(startleX, startleY, true);
                    else if (M.Chance(0.7f))
                    {
                        float a = M.Rnd(0, 2 * Pi);
                        Flee(X - (float)Math.Cos(a) * 10, Y - (float)Math.Sin(a) * 10, false);
                    }
                    else EnterIdle(2, 5); // froze in place instead
                }
                return;
            }

            // A slow cursor is fine (it may even be prey). Only one that rushes towards the spider
            // scares it off, so it gets out of the way when you go to click something near it.
            if (mgr.CursorSpeed > 650 * k && !(Mode == Mode.Flee && modeTime < 0.35f))
            {
                // judge from where the cursor was a moment ago: a quick flick can jump past the spider in one tick
                float ox = X - (mgr.CursorX - mgr.CursorVX * 0.04f), oy = Y - (mgr.CursorY - mgr.CursorVY * 0.04f);
                float od = Math.Max(1, M.Len(ox, oy));
                float approach = (mgr.CursorVX * ox + mgr.CursorVY * oy) / od;
                if (Math.Min(d, od) < 220 * k && (approach > 600 * k || d < 45 * k))
                    Flee(mgr.CursorX, mgr.CursorY, true);
            }
        }

        void Flee(float fromX, float fromY, bool strong)
        {
            lastInteraction = time;
            float dx = X - fromX, dy = Y - fromY, d = M.Len(dx, dy);
            float a = d < 1 ? M.Rnd(0, 2 * Pi) : (float)Math.Atan2(dy, dx);
            a += M.Rnd(-0.45f, 0.45f);
            float dist = (strong ? M.Rnd(220, 420) : M.Rnd(120, 260)) * k;
            var b = mgr.ScreenAt(X, Y);
            float margin = 14 * k;
            for (int attempt = 0; attempt < 6; attempt++)
            {
                tx = M.Clamp(X + (float)Math.Cos(a) * dist, b.Left + margin, b.Right - margin);
                ty = M.Clamp(Y + (float)Math.Sin(a) * dist, b.Top + margin, b.Bottom - margin);
                if (M.Len(tx - X, ty - Y) > dist * 0.5f) break;
                a += (attempt % 2 == 0 ? 1 : -1) * (Pi / 2.5f) * (attempt + 1); // cornered: try another way
            }
            inWeb = false;
            goal = Goal.None;
            SetMode(Mode.Flee);
            cruise = (strong ? M.Rnd(430, 580) : M.Rnd(260, 360)) * k;
            tuckTarget = 1f;
        }

        // ------------------------------------------------------------------ starving

        /// <summary>At 0% it goes to its web, or to a corner without one, and stays there until there is food.</summary>
        void LieDownOrEat()
        {
            if (Mode == Mode.Held || Mode == Mode.Eat || Mode == Mode.EatSpider || Mode == Mode.Fight || Mode == Mode.Defend || Mode == Mode.Wrap) return;
            if (Mode == Mode.Walk && goal == Goal.Larder) return;
            if (TendLarder(false)) return;
            var f = mgr.PreyFor(this);
            if (f != null && !f.Escaping)
            {
                if (!f.Stuck) { if (Mode != Mode.Hunt) { inWeb = false; SetMode(Mode.Hunt); } }
                else if (Mode != Mode.Walk || goal != Goal.EatStuckPrey) GoToStuck(f, 90);
                return;
            }
            if (Mode == Mode.Starve || (Mode == Mode.Walk && goal == Goal.Starve)) return;
            GoTo(StarvePlace(), Goal.Starve, 60);
        }

        PointF StarvePlace()
        {
            if (MyWeb != null && MyWeb.Done) return MyWeb.HubScreen;
            var b = mgr.ScreenAt(X, Y);
            float inset = 45 * k;
            return new PointF(X < b.Left + b.Width / 2f ? b.Left + inset : b.Right - inset, Y < b.Top + b.Height / 2f ? b.Top + inset : b.Bottom - inset);
        }

        void StartStarving()
        {
            SetMode(Mode.Starve);
            inWeb = MyWeb != null && MyWeb.Done && M.Len(MyWeb.HubScreen.X - X, MyWeb.HubScreen.Y - Y) < 10 * k;
            tuckTarget = 0.72f;
        }

        /// <summary>Prey was let out for this spider: get up for it if it is hungry.</summary>
        public void NoticeFood()
        {
            if ((Mode == Mode.Rest || Mode == Mode.Spin) && Hungry) { inWeb = false; SetMode(Mode.Hunt); }
        }

        // ------------------------------------------------------------------ violence

        /// <summary>Raging with hunger it drops what it is doing for prey or a spider that isn't stronger than itself.</summary>
        void LookForVictims(float dt)
        {
            if (Mode == Mode.Rest || Mode == Mode.Spin) { inWeb = false; EnterIdle(0.2f, 0.6f); }
            preyCheck -= dt;
            if (preyCheck > 0 || (Mode != Mode.Idle && Mode != Mode.Walk && Mode != Mode.HuntCursor)) return;
            preyCheck = 0.5f;
            if (Mode == Mode.Walk && (goal == Goal.EatStuckPrey || goal == Goal.Larder)) return;
            if (TendLarder(false)) return;
            var f = mgr.PreyFor(this);
            if (f != null && !f.Escaping)
            {
                if (f.Stuck) GoToStuck(f, 160); else SetMode(Mode.Hunt);
                return;
            }
            if (attackCooldown > 0) return;
            var victim = mgr.WeakestNear(this);
            if (victim == null) return;
            foe = victim;
            inWeb = false; goal = Goal.None;
            SetMode(Mode.Attack);
        }

        void UpdateAttack(float dt)
        {
            if (!Raging || foe == null || !mgr.CanBeAttacked(foe, this) || modeTime > 40)
            {
                attackCooldown = M.Rnd(8, 15);
                EnterIdle(1, 3);
                return;
            }
            float d = M.Len(foe.X - X, foe.Y - Y);
            if (d < 170 * k) foe.FaceAttacker(this);
            if (d < 24 * (k + foe.k)) { mgr.StartFight(this, foe); return; }
            // stalk first, then charge
            MoveToward(foe.X, foe.Y, (d > 230 * k ? 130 : 300) * k, 9, dt);
        }

        /// <summary>Another spider is coming at it: turn around and stand its ground.</summary>
        void FaceAttacker(Spider attacker)
        {
            if (Mode == Mode.Defend || Mode == Mode.Fight || Mode == Mode.Held) return;
            foe = attacker;
            inWeb = false; goal = Goal.None;
            startleFreeze = 0;
            SetMode(Mode.Defend);
        }

        void UpdateDefend(float dt)
        {
            if (foe == null || foe.Mode != Mode.Attack || foe.foe != this || modeTime > 12) { EnterIdle(1, 3); return; }
            float diff = Wrap((float)Math.Atan2(foe.Y - Y, foe.X - X) - Heading);
            Heading = Wrap(Heading + M.Clamp(diff, -7 * dt, 7 * dt));
        }

        public bool DefendsAgainst(Spider s) => Mode == Mode.Defend && foe == s;

        public void BeginFight(Spider other)
        {
            foe = other;
            inWeb = false; goal = Goal.None;
            SetMode(Mode.Fight);
        }

        public bool IsFighting(Spider other) => Mode == Mode.Fight && foe == other;

        /// <summary>The fight says where to stand and which way to face.</summary>
        public void FightAt(float x, float y, float heading, float dt)
        {
            float dx = x - X, dy = y - Y, d = M.Len(dx, dy), move = Math.Min(d, 260 * k * dt);
            if (d > 0.01f) { X += dx / d * move; Y += dy / d * move; }
            Heading = Wrap(Heading + M.Clamp(Wrap(heading - Heading), -8 * dt, 8 * dt));
        }

        /// <summary>The fight was broken up.</summary>
        public void EndFight()
        {
            attackCooldown = M.Rnd(15, 25);
            if (Mode == Mode.Fight) EnterIdle(1, 3);
        }

        /// <summary>It won: eat as much of the other one as it is hungry for.</summary>
        public void Feast(Corpse c)
        {
            meal = c;
            Energy = Math.Max(5, Energy - 20);
            SetMode(Mode.EatSpider);
        }

        void UpdateEatSpider(float dt)
        {
            if (meal == null || meal.IsDisposed) { meal = null; EnterIdle(2, 5); return; }
            float d = M.Len(meal.X - X, meal.Y - Y), reach = 17 * k + 7 * meal.K;
            if (d > reach && modeTime < 6) { MoveToward(meal.X, meal.Y, 70 * k, 6, dt); return; }
            palp = (float)Math.Sin(time * 9) * 0.6f;
            if (M.Chance(dt * 0.8f)) Heading = Wrap(Heading + M.Rnd(-0.2f, 0.2f));
            float amount = Math.Min(EatRate * dt, 100 - Hunger);
            Hunger += amount;
            meal.Bite(amount / 100);
            if (Hunger < 99.9f && meal.HasMeat) return;
            // full: the rest is for later
            if (meal.Eaten < 0.9f && mgr.CanStore(this)) StartWrap(mgr.WrapCorpse(this, meal));
            else { meal = null; EnterIdle(4, 10); }
        }

        /// <summary>The front legs go up as a threat, before and during a fight.</summary>
        bool RaiseFrontLegs()
        {
            if (Mode != Mode.Defend && Mode != Mode.Fight) return false;
            float reach = Math.Min(1.25f, Theme.LegScale * Theme.LegLen[0]);
            for (int s = -1; s <= 1; s += 2)
            {
                float wave = (float)Math.Sin(time * 11 + s) * 3;
                legs.Place(s < 0 ? 0 : 4, Renderer.ToWorld(new PointF((36 + wave) * reach, s * (15 - wave) * reach), X, Y, Heading, k));
            }
            return true;
        }

        // ------------------------------------------------------------------ decisions

        void SetMode(Mode m)
        {
            Mode = m;
            modeTime = 0;
            if (m != Mode.Attack && m != Mode.Defend && m != Mode.Fight) foe = null;
            if (m != Mode.EatSpider) meal = null;
            work = null; // whoever needs it sets it again
            if (m != Mode.Rest) tuckTarget = 1f;
            lungeT = aimT = grabT = palp = 0;
            backingOff = false;
        }

        void EnterIdle(float min, float max)
        {
            SetMode(Mode.Idle);
            modeDuration = M.Rnd(min, max);
        }

        void StartWalk(float x, float y, float speed)
        {
            SetMode(Mode.Walk);
            var b = mgr.ScreenAt(X, Y);
            float m = 12 * k;
            tx = x; ty = y;
            if (!mgr.OnAnyScreen(tx, ty)) { tx = M.Clamp(tx, b.Left + m, b.Right - m); ty = M.Clamp(ty, b.Top + m, b.Bottom - m); }
            cruise = speed * k;
            burstT = M.Rnd(0.6f, 2f);
            pauseT = 0;
            goal = Goal.None;
        }

        void GoTo(PointF p, Goal g, float speed)
        {
            StartWalk(p.X, p.Y, speed);
            goal = g;
            inWeb = false;
        }

        void StartRest(bool web)
        {
            SetMode(Mode.Rest);
            inWeb = web;
            tuckTarget = 0.8f;
            modeDuration = web ? 1e9f : M.Rnd(25, 70);
        }

        void ChooseNext()
        {
            if (Raging)
            {
                // victims are looked for all the time; nothing about, so go for the cursor or storm around
                if (CanHuntCursor()) StartCursorHunt();
                else { Wander(); cruise = M.Rnd(130, 190) * k; }
                return;
            }
            if (TendLarder(true)) return;
            var prey = mgr.PreyFor(this);
            if (prey != null && !prey.Escaping)
            {
                if (prey.Stuck) { GoToStuck(prey, 140); return; }
                if (Hunger < 95 && M.Len(prey.X - X, prey.Y - Y) < 700 * k) { SetMode(Mode.Hunt); return; }
            }

            if (CanHuntCursor() && M.Chance(0.6f)) { StartCursorHunt(); return; }

            float quiet = time - lastInteraction;
            // frightened off a half-built web: go back and finish it soon
            if (MyWeb != null && !MyWeb.Done && quiet > 8) { GoTo(MyWeb.BuildPointScreen, Goal.Spin, 110); return; }
            if (Energy < 25 || quiet > mgr.QuietSecondsBeforeWeb)
            {
                if (MyWeb == null && quiet > mgr.QuietSecondsBeforeWeb) MyWeb = mgr.CreateWeb(this);
                if (MyWeb != null && !MyWeb.Done) { GoTo(MyWeb.BuildPointScreen, Goal.Spin, 90); return; }
                if (MyWeb != null) { GoTo(MyWeb.HubScreen, Goal.RestInWeb, 80); return; }
                StartRest(false);
                return;
            }

            float r = M.Rnd(0, 1);
            if (r < 0.55f) Wander();
            else if (r < 0.9f) EnterIdle(3, 14);
            else
            {
                // small repositioning
                float a = Heading + M.Rnd(-1.5f, 1.5f), d = M.Rnd(25, 80) * k;
                StartWalk(X + (float)Math.Cos(a) * d, Y + (float)Math.Sin(a) * d, M.Rnd(40, 80));
            }
        }

        void Wander()
        {
            var b = mgr.ScreenAt(X, Y);
            float x, y;
            if (M.Chance(0.55f))
            {
                // spiders like to follow edges
                float inset = M.Rnd(14, 60) * k;
                switch (M.Rng.Next(4))
                {
                    case 0: x = M.Rnd(b.Left, b.Right); y = b.Top + inset; break;
                    case 1: x = b.Right - inset; y = M.Rnd(b.Top, b.Bottom); break;
                    case 2: x = M.Rnd(b.Left, b.Right); y = b.Bottom - inset; break;
                    default: x = b.Left + inset; y = M.Rnd(b.Top, b.Bottom); break;
                }
            }
            else
            {
                x = M.Rnd(b.Left + 40 * k, b.Right - 40 * k);
                y = M.Rnd(b.Top + 40 * k, b.Bottom - 40 * k);
            }
            float dx = x - X, dy = y - Y, d = M.Len(dx, dy), max = 650 * k;
            if (d > max) { x = X + dx / d * max; y = Y + dy / d * max; }
            StartWalk(x, y, M.Rnd(50, 120));
        }

        // ------------------------------------------------------------------ movement

        /// <summary>Turns toward the target and walks forward. Returns true on arrival.</summary>
        bool MoveToward(float x, float y, float speed, float turnRate, float dt)
        {
            float dx = x - X, dy = y - Y, d = M.Len(dx, dy);
            if (d < 2.5f * k) return true;
            float want = (float)Math.Atan2(dy, dx);
            float diff = Wrap(want - Heading);
            Heading = Wrap(Heading + M.Clamp(diff, -turnRate * dt, turnRate * dt));
            float align = Math.Max(0, (float)Math.Cos(diff));
            float move = Math.Min(d, speed * dt * align * align);
            X += (float)Math.Cos(Heading) * move;
            Y += (float)Math.Sin(Heading) * move;
            return false;
        }

        static float Wrap(float a)
        {
            while (a > Pi) a -= 2 * Pi;
            while (a < -Pi) a += 2 * Pi;
            return a;
        }

        void UpdateIdle(float dt)
        {
            // the occasional small turn while waiting
            if (M.Chance(dt * 0.08f)) Heading = Wrap(Heading + M.Rnd(-0.5f, 0.5f));
            if (modeTime > 1 && M.Chance(dt * 0.15f) && CanHuntCursor()) { StartCursorHunt(); return; }
            if (modeTime > modeDuration) ChooseNext();
        }

        void UpdateWalk(float dt)
        {
            if (pauseT > 0) { pauseT -= dt; return; }
            burstT -= dt;
            if (burstT <= 0)
            {
                // real spiders move in bursts
                pauseT = goal == Goal.None ? M.Rnd(0.15f, 1.4f) : M.Rnd(0.1f, 0.6f);
                burstT = M.Rnd(0.5f, 2.4f);
                cruise = (goal == Goal.None ? M.Rnd(45, 125) : M.Rnd(80, 130)) * k;
            }
            if (!MoveToward(tx, ty, cruise, 7, dt)) return;

            switch (goal)
            {
                case Goal.Spin:
                    if (MyWeb != null) { SetMode(Mode.Spin); return; }
                    break;
                case Goal.RestInWeb:
                    if (MyWeb != null) { StartRest(true); return; }
                    break;
                case Goal.Starve: StartStarving(); return;
                case Goal.EatStuckPrey:
                    var f = mgr.PreyFor(this);
                    if (f == null || !f.Stuck) break;
                    if (M.Len(f.X - X, f.Y - Y) > 28 * k) GoToStuck(f, 140);
                    else if (f.StuckIn == MyWeb) StartWrap(mgr.WrapPrey(this));
                    else Catch(f); // in someone else's web: grab it and eat
                    return;
                case Goal.Larder:
                    var b = work;
                    if (b == null || b.IsDisposed) break;
                    if (b.Unfinished) StartWrap(b);
                    else if (Hungry) { SetMode(Mode.Eat); work = b; }
                    else if (b.In == null && MyWeb != null && MyWeb.Done && MyWeb.HasRoom) StartHaul(b);
                    else break;
                    return;
            }
            goal = Goal.None;
            EnterIdle(3, 12);
        }

        void UpdateHunt(float dt)
        {
            var f = mgr.PreyFor(this);
            if (f == null || f.Escaping || f.Stuck) { EnterIdle(1, 3); return; }
            float dx = f.X - X, dy = f.Y - Y, d = M.Len(dx, dy);

            if (lungeT > 0)
            {
                lungeT -= dt;
                MoveToward(f.X, f.Y, 700 * k, 25, dt);
                if (M.Len(f.X - X, f.Y - Y) < 10 * k) { Catch(f); return; }
                if (lungeT <= 0) { f.Spook(); EnterIdle(1, 3); }
                return;
            }

            if (!f.Landed)
            {
                // watch it buzz around: turn to face it, stay put
                float diff = Wrap((float)Math.Atan2(dy, dx) - Heading);
                if (Math.Abs(diff) > 0.4f) Heading = Wrap(Heading + M.Clamp(diff, -3 * dt, 3 * dt));
                if (modeTime > 30) EnterIdle(2, 6);
                return;
            }

            if (d > 55 * k)
            {
                // stalk: slow creep with little freezes
                if (pauseT > 0) { pauseT -= dt; return; }
                if (M.Chance(dt * 0.9f)) pauseT = M.Rnd(0.2f, 0.8f);
                MoveToward(f.X, f.Y, 45 * k, 5, dt);
            }
            else
            {
                float diff = Wrap((float)Math.Atan2(dy, dx) - Heading);
                if (Math.Abs(diff) > 0.25f) Heading = Wrap(Heading + M.Clamp(diff, -6 * dt, 6 * dt));
                else lungeT = 0.25f;
            }
        }

        // ------------------------------------------------------------------ hunting the cursor

        /// <summary>The cursor looks like prey when it is close, moved lately and isn't rushing about or clicking.</summary>
        bool CanHuntCursor()
        {
            return huntCooldown <= 0 && mgr.CursorIdle < 12 && CursorIsPrey(Raging ? 900 : 420);
        }

        bool CursorIsPrey(float range)
        {
            return mgr.CursorSpeed < 600 * k && Control.MouseButtons == MouseButtons.None
                && mgr.OnAnyScreen(mgr.CursorX, mgr.CursorY) // not over the taskbar
                && !mgr.OverPanel(mgr.CursorX, mgr.CursorY)
                && mgr.ScreenAt(X, Y) == mgr.ScreenAt(mgr.CursorX, mgr.CursorY)
                && M.Len(mgr.CursorX - X, mgr.CursorY - Y) < range * k;
        }

        void StartCursorHunt()
        {
            SetMode(Mode.HuntCursor);
            inWeb = false;
            goal = Goal.None;
            pauseT = M.Rnd(0.2f, 0.6f);
        }

        void UpdateHuntCursor(float dt)
        {
            float cx = mgr.CursorX, cy = mgr.CursorY, dx = cx - X, dy = cy - Y, d = Math.Max(0.01f, M.Len(dx, dy));

            if (grabT > 0)
            {
                // got it: hold on and nibble for a moment, then let go
                grabT -= dt;
                palp = (float)Math.Sin(time * 14) * 0.8f;
                if (grabT <= 0 || d > 45 * k) BackOff(dx / d, dy / d);
                return;
            }

            if (!CursorIsPrey(Raging ? 1100 : 560) || modeTime > 25)
            {
                huntCooldown = M.Rnd(15, 40);
                EnterIdle(1, 4);
                return;
            }

            const float reach = 17; // body centre to just in front of the jaws
            if (lungeT > 0)
            {
                lungeT -= dt;
                if (d > reach * k) MoveToward(cx - dx / d * (reach - 3) * k, cy - dy / d * (reach - 3) * k, 560 * k, 25, dt);
                if (M.Len(cx - X, cy - Y) <= (reach + 3) * k) { lungeT = 0; grabT = M.Rnd(0.7f, 1.4f); }
                else if (lungeT <= 0) { huntCooldown = M.Rnd(4, 12); EnterIdle(1, 3); } // missed, maybe try again soon
                return;
            }

            float diff = Wrap((float)Math.Atan2(dy, dx) - Heading);
            if (d > 95 * k)
            {
                // stalk: creep closer, freeze, creep again
                if (pauseT > 0) { pauseT -= dt; return; }
                if (M.Chance(dt * 0.8f)) pauseT = M.Rnd(0.2f, 0.8f);
                MoveToward(cx, cy, (d > 250 * k ? 95 : 55) * k, 5, dt);
            }
            else if (Math.Abs(diff) > 0.2f) Heading = Wrap(Heading + M.Clamp(diff, -6 * dt, 6 * dt));
            else
            {
                // crouch, then pounce
                tuckTarget = 0.86f;
                aimT += dt;
                if (aimT > 0.45f) { aimT = 0; tuckTarget = 1f; lungeT = 0.3f; }
            }
        }

        /// <summary>Walks away from the cursor again so it never stays parked on top of your work.</summary>
        void BackOff(float ux, float uy)
        {
            huntCooldown = Raging ? M.Rnd(5, 10) : M.Rnd(40, 110);
            float a = (float)Math.Atan2(-uy, -ux) + M.Rnd(-0.7f, 0.7f), dist = M.Rnd(110, 190) * k;
            var b = mgr.ScreenAt(X, Y);
            float bx = X + (float)Math.Cos(a) * dist, by = Y + (float)Math.Sin(a) * dist;
            if (!b.Contains((int)bx, (int)by))
            {
                // cornered: head for the middle of the screen instead
                a = (float)Math.Atan2(b.Top + b.Height / 2f - Y, b.Left + b.Width / 2f - X);
                bx = X + (float)Math.Cos(a) * dist; by = Y + (float)Math.Sin(a) * dist;
            }
            StartWalk(bx, by, 120);
            burstT = 99;
            backingOff = true;
        }

        // ------------------------------------------------------------------ eating

        void Catch(Prey p)
        {
            bite = p.Info;
            biteFood = bite.Food;
            mgr.CatchPrey();
            SetMode(Mode.Eat);
        }

        void UpdateEat(float dt)
        {
            palp = (float)Math.Sin(time * 9) * 0.6f;
            var b = work;
            if (b != null)
            {
                // at something wrapped: turn to it and suck it empty
                if (b.IsDisposed) { EnterIdle(1, 3); return; }
                float diff = Wrap((float)Math.Atan2(b.Y - Y, b.X - X) - Heading);
                Heading = Wrap(Heading + M.Clamp(diff, -4 * dt, 4 * dt));
            }
            else if (M.Chance(dt * 0.6f)) Heading = Wrap(Heading + M.Rnd(-0.25f, 0.25f));

            float left = b?.Food ?? biteFood, amount = Math.Min(EatRate * dt, left);
            Hunger = Math.Min(100, Hunger + amount);
            left -= amount;
            if (b != null) b.Eat(amount); else biteFood = left;

            // a small rest is finished anyway; a big one is for later
            if (Hunger >= 99.9f && left > 10 && (b != null || (bite.Big && mgr.CanStore(this))))
            {
                if (b != null) { AfterWork(); return; }
                float reach = 19 * k;
                StartWrap(mgr.WrapLeftovers(this, bite, left, X + (float)Math.Cos(Heading) * reach, Y + (float)Math.Sin(Heading) * reach));
                return;
            }
            if (left > 0.01f && Hunger < 99.9f) return;
            palp = 0;
            mgr.S.FliesEaten++;
            if (b != null ? b.Golden : bite.Kind == PreyKind.GoldenFly) Energy = 100;
            if (b != null) mgr.RemoveBundle(b);
            AfterWork();
        }

        // ------------------------------------------------------------------ silk and the larder

        /// <summary>
        /// Looks after what it has wrapped: finishes what it was disturbed at, eats when it is hungry and, with chores,
        /// brings the rest to its web (it makes one if it has none). Returns false if there is nothing to do.
        /// </summary>
        bool TendLarder(bool chores)
        {
            Bundle unfinished = null, food = null, loose = null;
            float nearest = float.MaxValue;
            foreach (var b in mgr.Bundles)
            {
                if (b.Keeper != this) continue;
                if (b.Unfinished) { unfinished = b; continue; }
                if (b.In == null) loose = b;
                float d = M.Len(b.X - X, b.Y - Y);
                if (d < nearest) { nearest = d; food = b; }
            }
            var next = unfinished ?? (Hungry ? food : null);
            if (next == null && chores && loose != null)
            {
                if (MyWeb == null) MyWeb = mgr.CreateWeb(this);
                if (MyWeb != null && !MyWeb.Done) { GoTo(MyWeb.BuildPointScreen, Goal.Spin, 110); return true; }
                if (MyWeb != null && MyWeb.HasRoom) next = loose;
            }
            if (next == null) return false;
            GoTo(Beside(next.X, next.Y, 14 * k + next.Extent * 0.7f), Goal.Larder, Starving ? 60 : Raging ? 160 : 100);
            work = next;
            return true;
        }

        void GoToStuck(Prey p, float speed) => GoTo(Beside(p.X, p.Y, 20 * k), Goal.EatStuckPrey, speed);

        /// <summary>The nearest place from where it can reach something with its jaws.</summary>
        PointF Beside(float x, float y, float reach)
        {
            float dx = X - x, dy = Y - y, d = M.Len(dx, dy);
            if (d <= reach) return new PointF(X, Y);
            return new PointF(x + dx / d * reach, y + dy / d * reach);
        }

        void StartWrap(Bundle b)
        {
            inWeb = false; goal = Goal.None;
            SetMode(Mode.Wrap);
            work = b;
            wrapDir = M.Chance(0.5f) ? 1 : -1;
        }

        /// <summary>Walks around it, tail inwards, and winds silk around it.</summary>
        void UpdateWrap(float dt)
        {
            var b = work;
            if (b == null || b.IsDisposed) { EnterIdle(1, 3); return; }
            float dx = X - b.X, dy = Y - b.Y, d = M.Len(dx, dy), r = 22 * k + b.Extent * 0.7f;
            float a = d < 1 ? Heading + Pi : (float)Math.Atan2(dy, dx);
            if (M.Chance(dt * 0.12f)) wrapDir = -wrapDir;
            a += wrapDir * 1.5f * dt;
            float wx = b.X + (float)Math.Cos(a) * r - X, wy = b.Y + (float)Math.Sin(a) * r - Y, w = M.Len(wx, wy), move = Math.Min(w, 90 * k * dt);
            if (w > 0.01f) { X += wx / w * move; Y += wy / w * move; }
            float diff = Wrap(a + wrapDir * (Pi / 2 - 0.55f) - Heading);
            Heading = Wrap(Heading + M.Clamp(diff, -6 * dt, 6 * dt));
            if (M.Len(X - b.X, Y - b.Y) > r + 12 * k && modeTime < 4) return; // still walking up to it
            if (b.Wrap(dt)) AfterWork();
        }

        void StartHaul(Bundle b)
        {
            SetMode(Mode.Haul);
            work = b;
            var spot = MyWeb.FreeSpot();
            // walk on a little past the spot, so that what it drags ends up there
            float dx = spot.X - X, dy = spot.Y - Y, d = Math.Max(1, M.Len(dx, dy)), leash = Leash(b);
            tx = spot.X + dx / d * leash; ty = spot.Y + dy / d * leash;
            haulTo = spot;
        }

        PointF haulTo;
        float Leash(Bundle b) => (Theme.AbdW * 2 + 8) * k + b.Extent;

        void UpdateHaul(float dt)
        {
            var b = work;
            if (b == null || b.IsDisposed || MyWeb == null || !MyWeb.HasRoom || modeTime > 120) { EnterIdle(1, 3); return; }
            bool there = MoveToward(tx, ty, 65 * k, 5, dt);
            b.Drag(X, Y, Leash(b));
            if (!there && M.Len(b.X - haulTo.X, b.Y - haulTo.Y) > 4 * k) return;
            b.HangIn(MyWeb, haulTo);
            StartWrap(b); // tie it down
        }

        /// <summary>Done eating or wrapping: on to the next bit of work, home, or just a rest.</summary>
        void AfterWork()
        {
            if (TendLarder(!Raging && !Starving)) return;
            if (MyWeb != null && MyWeb.Done && !Raging && M.Len(MyWeb.HubScreen.X - X, MyWeb.HubScreen.Y - Y) < 200 * k)
                GoTo(MyWeb.HubScreen, Goal.RestInWeb, 70);
            else EnterIdle(4, 10);
        }

        void UpdateSpin(float dt)
        {
            if (MyWeb == null || MyWeb.IsDisposed) { MyWeb = null; EnterIdle(1, 3); return; }
            var at = MyWeb.BuildPointScreen;
            if (M.Len(at.X - X, at.Y - Y) > 6 * k) { MoveToward(at.X, at.Y, 110 * k, 10, dt); return; }
            var p = MyWeb.Advance(dt, out float h, out bool moving);
            float d = M.Len(p.X - X, p.Y - Y);
            X = p.X; Y = p.Y;
            if (moving && d > 0.01f) Heading = Wrap(Heading + M.Clamp(Wrap(h - Heading), -8 * dt, 8 * dt));
            if (MyWeb.Done)
            {
                StartRest(true);
                modeTime = 0;
            }
        }

        void UpdateRest(float dt)
        {
            tuckTarget = 0.8f;
            if (inWeb)
            {
                // orb weavers wait at the hub head-down
                float diff = Wrap(Pi / 2 - Heading);
                if (Math.Abs(diff) > 0.02f) Heading = Wrap(Heading + M.Clamp(diff, -1.5f * dt, 1.5f * dt));
                if (TendLarder(true)) return;
                var f = mgr.PreyFor(this);
                if (f != null && f.Stuck) { GoToStuck(f, 160); return; }
                // when you are back and it has rested, it sometimes heads out to explore
                if (time - lastInteraction < 20 && Energy > 80 && modeTime > 40 && M.Chance(dt * 0.03f)) { inWeb = false; Wander(); }
                return;
            }
            if (Hungry && TendLarder(false)) return;
            if (modeTime > modeDuration && Energy > 60) EnterIdle(1, 4);
        }

        // ------------------------------------------------------------------ legs

        bool UpdateFeet(float dt)
        {
            if (Mode == Mode.Held)
            {
                for (int i = 0; i < 8; i++)
                {
                    var r = Renderer.RestFootLocal(i, Theme, 0.85f);
                    var w = new PointF(r.X + (float)Math.Sin(time * 24 + i * 1.3f) * 4f, r.Y + (float)Math.Cos(time * 21 + i * 2.1f) * 4f);
                    legs.Place(i, Renderer.ToWorld(w, X, Y, Heading, k));
                }
                return true;
            }

            return legs.Update(X, Y, Heading, velX, velY, k, Theme, tuck, dt);
        }

        void ResetFeet() => legs.Reset(X, Y, Heading, k, Theme, tuck);
        // ------------------------------------------------------------------ mouse

        void OnMouseDown(object s, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            pressed = true;
            downPt = Control.MousePosition;
        }

        void OnMouseMove(object s, MouseEventArgs e)
        {
            var p = Control.MousePosition;
            if (pressed && !dragging && (Math.Abs(p.X - downPt.X) > 4 || Math.Abs(p.Y - downPt.Y) > 4))
            {
                dragging = true;
                grabX = downPt.X - X;
                grabY = downPt.Y - Y;
                inWeb = false;
                goal = Goal.None;
                SetMode(Mode.Held);
            }
        }

        void OnMouseUp(object s, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                bool wasDrag = dragging;
                pressed = dragging = false;
                if (Starving) { if (wasDrag) { ResetFeet(); EnterIdle(0.5f, 1); } } // too weak to run
                else if (wasDrag)
                {
                    ResetFeet();
                    Flee(mgr.CursorX + M.Rnd(-5, 5), mgr.CursorY + M.Rnd(-5, 5), true);
                }
                else { attackCooldown = Math.Max(attackCooldown, 12); Flee(mgr.CursorX, mgr.CursorY, true); } // a poke sends it running
            }
            else if (e.Button == MouseButtons.Right) mgr.ShowMenu(Win, this);
        }

        void UpdateHeld()
        {
            X = mgr.CursorX - grabX;
            Y = mgr.CursorY - grabY; // Update() keeps it off the taskbar
            lastInteraction = time;
        }

        // ------------------------------------------------------------------ drawing

        static readonly PointF[] feetWin = new PointF[8];

        void Render()
        {
            int wx = (int)Math.Round(X) - winSize / 2, wy = (int)Math.Round(Y) - winSize / 2;
            Win.Clear();
            for (int i = 0; i < 8; i++) feetWin[i] = new PointF(legs.Feet[i].X - wx, legs.Feet[i].Y - wy);
            if (work != null && (Mode == Mode.Wrap || Mode == Mode.Haul))
            {
                // the thread runs from the tail to the near side of what it is working on
                float tail = (Theme.AbdW * 2 + 1) * k, ax = X - (float)Math.Cos(Heading) * tail, ay = Y - (float)Math.Sin(Heading) * tail;
                float dx = ax - work.X, dy = ay - work.Y, d = Math.Max(1, M.Len(dx, dy)), edge = Math.Min(d, work.Extent * 0.6f);
                if (d - edge < 40 * k) Renderer.DrawThread(Win.G, new PointF(ax - wx, ay - wy), new PointF(work.X + dx / d * edge - wx, work.Y + dy / d * edge - wy), k);
            }
            Renderer.Draw(Win.G, X - wx, Y - wy, Heading, k, Theme, feetWin, HasMouthful, palp, shadowLift, redEyes);
            if (!Win.Visible) Win.Show();
            Win.Present(wx, wy);
        }

        public void Dispose() { watcher.Dispose(); Win.Dispose(); }
    }
}
