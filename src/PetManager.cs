using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace DeskSpider
{
    /// <summary>Owns the spiders, webs, the prey, the tray icon, the menu and the single animation timer.</summary>
    internal sealed class PetManager : ApplicationContext
    {
        public readonly Settings S;
        public readonly List<Spider> Spiders = new List<Spider>();
        public Prey Prey;
        readonly List<Web> webs = new List<Web>();
        /// <summary>Everything that is wrapped in silk, or being wrapped.</summary>
        public readonly List<Bundle> Bundles = new List<Bundle>();
        Rectangle[] screens, monitors; // where spiders may walk / the whole monitors
        readonly List<Corpse> corpses = new List<Corpse>();
        readonly List<Fight> fights = new List<Fight>();
        SignWindow sign, notice;
        float noticeTime;
        Spider noticeAbout; // set while the notice is a hunger warning
        Action noticeClick;
        Broom broom;
        ControlPanel panel;

        public float CursorX, CursorY, CursorVX, CursorVY, CursorSpeed;
        public float CursorIdle; // seconds since the mouse last moved

        readonly NotifyIcon tray;
        readonly ContextMenuStrip menu;
        readonly Timer timer;
        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly float dpi;
        double last;
        bool userHidden, fullscreenHidden, menuOpen, quitting;
        float fsCheck, topCheck, saveTimer = 300, trayTimer, breakTimer, changeCheck, nearCheck;

        static readonly string[] BreakNotes =
        {
            "Time to stretch!",
            "Drink some water.",
            "Look away from the screen for 20 seconds.",
            "Stand up and walk around a bit.",
            "Roll your shoulders and relax.",
        };

        public const int MaxSpiders = 6;
        public static readonly (string, float)[] Sizes = { ("Tiny", 0.5f), ("Small", 0.62f), ("Medium", 0.75f), ("Large", 0.95f), ("Huge", 1.25f) };
        public static readonly (string, int)[] QuietChoices = { ("1 min", 1), ("3 min", 3), ("5 min", 5), ("10 min", 10), ("Never", 0) };
        public static readonly (string, int)[] BreakChoices = { ("Off", 0), ("30 min", 30), ("45 min", 45), ("1 hour", 60), ("90 min", 90) };

        public PetManager(System.Threading.WaitHandle showPanel, bool openPanel)
        {
            S = Settings.Load();
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) dpi = g.DpiX / 96f;
            RefreshScreens();

            menu = BuildMenu();
            tray = new NotifyIcon { Icon = AppIcon.Get(SystemInformation.SmallIconSize.Width), Text = "Desk Spider", ContextMenuStrip = menu, Visible = true };
            tray.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) ShowPanel(); };
            if (Settings.StartWithWindows) Settings.StartWithWindows = true; // keeps the path right if the exe was moved

            var p = Control.MousePosition;
            CursorX = p.X; CursorY = p.Y;

            foreach (var look in S.Spiders) AddSpider(look);

            Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
            Desktop.ScreenChanged(); // prime

            timer = new Timer { Interval = 30 };
            timer.Tick += Tick;
            last = clock.Elapsed.TotalSeconds;
            timer.Start();

            // the exe was opened again while we are running
            var ui = System.Threading.SynchronizationContext.Current;
            System.Threading.ThreadPool.RegisterWaitForSingleObject(showPanel, (o, t) => ui.Post(x => ShowPanel(), null), null, -1, false);
            if (openPanel) ShowPanel();
        }

        // ------------------------------------------------------------------ control panel

        public bool UserHidden => userHidden;
        public bool Hidden => userHidden || fullscreenHidden;
        public bool HasRemains => corpses.Count > 0;
        public bool Sweeping => broom != null;
        public bool HasWebs => webs.Count > 0 || Bundles.Count > 0;
        public bool OverPanel(float x, float y) => panel != null && panel.Visible && panel.Bounds.Contains((int)x, (int)y);

        void ShowPanel()
        {
            if (quitting) return;
            if (panel == null)
            {
                panel = new ControlPanel(this);
                panel.FormClosed += (s, e) => { panel.Dispose(); panel = null; };
            }
            panel.Present();
        }

        public void SetScale(Spider sp, float value)
        {
            if (sp == null) return;
            sp.Look.Scale = value;
            sp.ApplyLook(KOf(sp.Look));
            RefreshScreens();
            S.Save();
        }

        public void SetSpecies(Spider sp, string species)
        {
            if (sp == null) return;
            sp.Look.Species = species;
            sp.ApplyLook(KOf(sp.Look));
            RefreshScreens();
            S.Save();
        }

        public void SetTint(Spider sp, string tint)
        {
            if (sp == null) return;
            sp.Look.Tint = tint;
            sp.ApplyLook(KOf(sp.Look));
            S.Save();
        }

        public void SetQuietMinutes(int minutes) { S.QuietMinutes = minutes; S.Save(); }
        public void SetBreakMinutes(int minutes) { S.BreakMinutes = minutes; breakTimer = 0; S.Save(); }

        public void ToggleFullscreenSetting()
        {
            S.HideInFullscreen = !S.HideInFullscreen;
            S.Save();
            if (!S.HideInFullscreen && fullscreenHidden) { fullscreenHidden = false; ApplyVisibility(); }
        }

        public void ToggleViolence() { S.Violence = !S.Violence; S.Save(); }

        public void ToggleRest(Spider t)
        {
            if (t == null) return;
            if (t.IsResting) t.WakeUp(); else t.Nap();
        }

        public Spider AddFriend()
        {
            if (Spiders.Count >= MaxSpiders) return null;
            var look = Settings.RandomFriend(S.Spiders);
            S.Spiders.Add(look);
            var sp = AddSpider(look);
            RefreshScreens();
            S.Save();
            return sp;
        }

        public void Rename(Spider sp, string name)
        {
            if (sp == null) return;
            name = Settings.CleanName(name, "");
            if (name.Length == 0) return;
            sp.Name = name;
            S.Save();
        }

        float KOf(SpiderLook look) => look.Scale * dpi;
        /// <summary>Scale for things that aren't a spider (prey, notes): your first spider's size.</summary>
        float K => KOf(S.Spiders.Count > 0 ? S.Spiders[0] : new SpiderLook());
        public float QuietSecondsBeforeWeb => S.QuietMinutes <= 0 ? float.MaxValue : S.QuietMinutes * 60f;

        // ------------------------------------------------------------------ screens

        /// <summary>Spiders may walk everywhere except the taskbar; legs need a little extra room there.</summary>
        void RefreshScreens()
        {
            var all = Screen.AllScreens;
            monitors = all.Select(s => s.Bounds).ToArray();
            float reach = 58 * K;
            foreach (var sp in Spiders) reach = Math.Max(reach, sp.Radius);
            int legs = (int)(reach * 0.65f);
            screens = all.Select(s =>
            {
                var b = s.Bounds; var w = s.WorkingArea;
                return Rectangle.FromLTRB(
                    w.Left > b.Left ? w.Left + legs : b.Left, w.Top > b.Top ? w.Top + legs : b.Top,
                    w.Right < b.Right ? w.Right - legs : b.Right, w.Bottom < b.Bottom ? w.Bottom - legs : b.Bottom);
            }).ToArray();
        }

        /// <summary>Pushes a point that is over (or almost over) a taskbar back onto the desktop.</summary>
        public void KeepOffTaskbar(ref float x, ref float y)
        {
            for (int i = 0; i < monitors.Length; i++)
            {
                if (!monitors[i].Contains((int)x, (int)y)) continue;
                var r = screens[i]; var b = monitors[i];
                if (r.Left > b.Left && x < r.Left) x = r.Left;
                if (r.Top > b.Top && y < r.Top) y = r.Top;
                if (r.Right < b.Right && x > r.Right) x = r.Right;
                if (r.Bottom < b.Bottom && y > r.Bottom) y = r.Bottom;
                return;
            }
        }

        public Rectangle ScreenAt(float x, float y)
        {
            foreach (var b in screens) if (b.Contains((int)x, (int)y)) return b;
            var best = screens[0]; float bestD = float.MaxValue;
            foreach (var b in screens)
            {
                float d = M.Len(x - M.Clamp(x, b.Left, b.Right), y - M.Clamp(y, b.Top, b.Bottom));
                if (d < bestD) { bestD = d; best = b; }
            }
            return best;
        }

        public bool OnAnyScreen(float x, float y)
        {
            foreach (var b in screens) if (b.Contains((int)x, (int)y)) return true;
            return false;
        }

        // ------------------------------------------------------------------ spiders

        Spider AddSpider(SpiderLook look)
        {
            var sp = new Spider(this, look, KOf(look));
            if (userHidden || fullscreenHidden) sp.SetVisible(false);
            Spiders.Add(sp);
            return sp;
        }

        /// <summary>Sends a spider away (there is always at least one left).</summary>
        public void RemoveSpider(Spider sp)
        {
            if (sp == null || Spiders.Count <= 1 || !Spiders.Contains(sp)) return;
            if (menuTarget == sp) menu.Close(); // its menu would act on another spider
            Spiders.Remove(sp);
            S.Spiders.Remove(sp.Look);
            RemoveWeb(sp.MyWeb);
            foreach (var b in Bundles.Where(b => b.Keeper == sp).ToList()) RemoveBundle(b);
            sp.Dispose();
            RefreshScreens();
            S.Save();
        }

        /// <summary>Copies how hungry and tired each spider is into the settings.</summary>
        void SyncStats()
        {
            foreach (var sp in Spiders) { sp.Look.Hunger = sp.Hunger; sp.Look.Energy = sp.Energy; }
        }

        public Spider Main => Spiders.FirstOrDefault(s => s.IsMain);

        // ------------------------------------------------------------------ loop

        void Tick(object sender, EventArgs e)
        {
            double now = clock.Elapsed.TotalSeconds;
            float dt = (float)Math.Min(0.1, now - last);
            last = now;
            if (dt > 0) Step(dt);
        }

        /// <summary>Moves everything on by dt seconds.</summary>
        void Step(float dt)
        {
            var p = Control.MousePosition;
            float cvx = (p.X - CursorX) / dt, cvy = (p.Y - CursorY) / dt;
            float cdx = p.X - CursorX, cdy = p.Y - CursorY;
            CursorVX += (cvx - CursorVX) * 0.5f;
            CursorVY += (cvy - CursorVY) * 0.5f;
            CursorSpeed = M.Len(CursorVX, CursorVY);
            CursorIdle = CursorSpeed > 12 ? 0 : CursorIdle + dt;
            CursorX = p.X; CursorY = p.Y;

            fsCheck -= dt;
            if (fsCheck <= 0)
            {
                fsCheck = 1f;
                bool fs = S.HideInFullscreen && Desktop.IsFullscreenForeground();
                if (fs != fullscreenHidden) { fullscreenHidden = fs; ApplyVisibility(); }
            }

            if (userHidden || fullscreenHidden)
            {
                foreach (var s in Spiders) s.TickStatsOnly(dt);
                return;
            }

            changeCheck -= dt;
            if (changeCheck <= 0)
            {
                changeCheck = 0.1f;
                if (Desktop.ScreenChanged() && !menuOpen)
                    foreach (var s in Spiders) s.Startle();
            }

            nearCheck -= dt;
            if (nearCheck <= 0)
            {
                nearCheck = 0.3f;
                foreach (var s in Spiders) s.LookAround(menuOpen);
            }

            foreach (var f in fights.ToArray()) f.Update(dt);
            fights.RemoveAll(f => f.Over);
            foreach (var s in Spiders.ToArray()) s.Update(dt);
            UpdateNotice(dt);
            if (broom != null)
            {
                broom.Update(dt, CursorX, CursorY, cdx, cdy, corpses);
                foreach (var c in corpses.Where(c => c.Mess <= 0).ToList()) { corpses.Remove(c); c.Dispose(); }
                if (broom.PutAway) DropBroom();
            }

            if (Prey != null)
            {
                var target = PreyOwner ?? Main ?? Spiders.FirstOrDefault();
                if (target != null)
                {
                    Prey.Update(dt, ScreenAt(target.X, target.Y), target.X, target.Y, webs);
                    if (Prey.Dead) CatchPrey();
                }
            }

            if (sign != null && sign.Dismissed) { sign.Dispose(); sign = null; }
            if (S.BreakMinutes > 0)
            {
                breakTimer += dt;
                if (breakTimer >= S.BreakMinutes * 60f) { breakTimer = 0; ShowBreak(); }
            }

            topCheck -= dt;
            if (topCheck <= 0)
            {
                topCheck = 2f;
                RefreshScreens(); // the taskbar may have moved
                foreach (var c in corpses) c.KeepOnTop();
                foreach (var b in Bundles) b.KeepOnTop();
                foreach (var s in Spiders) s.KeepOnTop();
                Prey?.KeepOnTop();
                notice?.KeepOnTop();
                broom?.KeepOnTop();
            }

            trayTimer -= dt;
            if (trayTimer <= 0)
            {
                trayTimer = 2f;
                var m = Main;
                if (m != null) tray.Text = Trim(Spiders.Count == 1 ? m.StatsLine : $"Desk Spider: {Spiders.Count} spiders", 63);
                SyncStats();
            }

            saveTimer -= dt;
            if (saveTimer <= 0) { saveTimer = 300; SyncStats(); S.Save(); }
        }

        static string Trim(string s, int max) => s.Length <= max ? s : s.Substring(0, max - 1) + "…";

        void OnDisplayChanged(object sender, EventArgs e)
        {
            RefreshScreens();
            ClearWebs();
            foreach (var s in Spiders) { s.KeepInside(); s.Startle(); }
            foreach (var c in corpses)
            {
                var b = ScreenAt(c.X, c.Y);
                c.X = M.Clamp(c.X, b.Left, b.Right); c.Y = M.Clamp(c.Y, b.Top, b.Bottom);
                if (!Hidden) c.Render();
            }
        }

        void ShowBreak()
        {
            sign?.Dispose();
            var m = Main;
            var wa = m != null ? Screen.FromPoint(new Point((int)m.X, (int)m.Y)).WorkingArea : Screen.PrimaryScreen.WorkingArea;
            sign = new SignWindow(BreakNotes[M.Rng.Next(BreakNotes.Length)], wa, K);
            m?.Visit(sign.Left0 + sign.W - 14 * K, sign.Top0 + 8 * K);
        }

        /// <summary>Is there something of ours (other than webs) at this point?</summary>
        public bool CoveredByUs(float x, float y)
        {
            foreach (var s in Spiders)
            {
                float r = s.Radius * 1.1f;
                if (Math.Abs(s.X - x) < r && Math.Abs(s.Y - y) < r) return true;
            }
            if (Prey != null && Math.Abs(Prey.X - x) < 45 * K && Math.Abs(Prey.Y - y) < 45 * K) return true;
            foreach (var b in Bundles) if (Math.Abs(b.X - x) < b.Reach && Math.Abs(b.Y - y) < b.Reach) return true;
            foreach (var c in corpses) if (Math.Abs(c.X - x) < c.Radius && Math.Abs(c.Y - y) < c.Radius) return true;
            foreach (var n in new[] { sign, notice })
                if (n != null && x > n.Left0 - 5 && x < n.Left0 + n.W + 5 && y > n.Top0 - 5 && y < n.Top0 + n.H + 5) return true;
            if (broom != null && Math.Abs(CursorX - x) < 140 * Math.Max(0.7f, K) && Math.Abs(CursorY - y) < 150 * Math.Max(0.7f, K)) return true;
            if (OverPanel(x, y)) return true;
            foreach (var b in monitors) if (b.Contains((int)x, (int)y)) return false;
            return true; // off the edge of the screen
        }

        // ------------------------------------------------------------------ prey

        Spider preyFor;
        /// <summary>The spider the prey was let out for, while it still needs the food.</summary>
        Spider PreyOwner => preyFor != null && preyFor.Hunger < 95 && Spiders.Contains(preyFor) ? preyFor : null;

        /// <summary>
        /// The prey, if this spider may have it. What sticks in a web belongs to the web's owner, unless it was let out
        /// for a spider that is hungry. Only a raging spider takes what was meant for another.
        /// </summary>
        public Prey PreyFor(Spider s)
        {
            if (Prey == null || s.Raging) return Prey;
            var owner = PreyOwner;
            if (Prey.Stuck && (owner == null || !owner.Hungry)) owner = Prey.StuckIn.OwnerSpider;
            return owner == null || owner == s ? Prey : null;
        }

        /// <summary>Lets out prey for one spider, or for the hungriest one. Without a kind it is a surprise.</summary>
        public void SpawnPrey(Spider who = null, PreyKind? kind = null)
        {
            if (Prey != null || Spiders.Count == 0) return;
            var m = who != null && Spiders.Contains(who) ? who : Spiders.OrderBy(s => s.Hunger).First();
            preyFor = m;
            Prey = new Prey(kind ?? PreyInfo.Surprise(), ScreenAt(m.X, m.Y), K);
            if (Hidden) Prey.Hide();
            m.NoticeFood();
        }

        public void CatchPrey()
        {
            Prey?.Dispose();
            Prey = null;
        }

        // ------------------------------------------------------------------ the larder

        /// <summary>Starts wrapping the prey that is stuck in this spider's web.</summary>
        public Bundle WrapPrey(Spider owner)
        {
            var p = Prey;
            var b = new Bundle(owner, p.Info, p.Info.Food, p.X, p.Y, p.Heading, p.K);
            // too close to where the spider sits, or to something else: it gets another place once it is wrapped
            if (p.StuckIn.IsFreeSpot(p.X, p.Y, b.Extent)) b.HangIn(p.StuckIn, new PointF(p.X, p.Y));
            CatchPrey();
            return AddBundle(b);
        }

        /// <summary>Starts wrapping what is left of prey that was too much to eat at once.</summary>
        public Bundle WrapLeftovers(Spider owner, PreyInfo info, float food, float x, float y) =>
            AddBundle(new Bundle(owner, info, food, x, y, owner.Heading + 1.2f, K));

        /// <summary>Starts wrapping what is left of a dead spider.</summary>
        public Bundle WrapCorpse(Spider owner, Corpse c)
        {
            var b = AddBundle(new Bundle(owner, c));
            corpses.Remove(c);
            c.Dispose();
            if (corpses.Count == 0 && noticeClick == TakeBroom) CloseNotice(); // nothing to sweep up any more
            return b;
        }

        Bundle AddBundle(Bundle b)
        {
            Bundles.Add(b);
            b.Render();
            b.Keeper.KeepOnTop();
            return b;
        }

        public void RemoveBundle(Bundle b)
        {
            Bundles.Remove(b);
            b.Dispose();
        }

        // ------------------------------------------------------------------ webs

        // not in corners that touch a taskbar at the bottom: the spider would hang over it
        List<int> FreeCorners(Spider who, out Rectangle wa)
        {
            var screen = Screen.FromPoint(new Point((int)who.X, (int)who.Y));
            var area = wa = screen.WorkingArea;
            var corners = wa.Bottom < screen.Bounds.Bottom ? new[] { 0, 1 } : new[] { 0, 1, 2, 3 };
            return corners.Where(c => !webs.Any(w => w.WorkArea == area && w.Corner == c)).ToList();
        }

        /// <summary>Can this spider hang something up: has it a web with room, or a corner for a new one?</summary>
        public bool CanStore(Spider s) => s.MyWeb != null ? s.MyWeb.HasRoom : FreeCorners(s, out _).Count > 0;

        // ------------------------------------------------------------------ violence, remains and the broom

        /// <summary>The weakest spider that this one dares to attack: never one of a stronger species.</summary>
        public Spider WeakestNear(Spider hunter) => Spiders
            .Where(s => CanBeAttacked(s, hunter) && s.Theme.Strength <= hunter.Theme.Strength)
            .OrderBy(s => s.Theme.Strength).ThenBy(s => M.Len(s.X - hunter.X, s.Y - hunter.Y)).FirstOrDefault();

        public bool CanBeAttacked(Spider s, Spider by) =>
            s != by && Spiders.Contains(s) && s.Mode != Mode.Held && s.Mode != Mode.Fight && !(s.Mode == Mode.Defend && !s.DefendsAgainst(by));

        public void StartFight(Spider attacker, Spider defender) => fights.Add(new Fight(this, attacker, defender));

        public void FinishFight(Spider winner, Spider loser)
        {
            var c = new Corpse(loser, this);
            corpses.Add(c);
            string text = $"{winner.Name} killed {loser.Name}.";
            RemoveSpider(loser);
            c.Render();
            winner.KeepOnTop();
            winner.Feast(c);
            if (broom == null) ShowNotice(text, "click to get the broom", 300, null, TakeBroom);
        }

        /// <summary>Hands over the broom, or puts it away again.</summary>
        public void ToggleBroom() { if (broom != null) DropBroom(); else TakeBroom(); }

        public void TakeBroom()
        {
            if (broom != null || corpses.Count == 0 || Hidden) return;
            broom = new Broom(K);
        }

        void DropBroom() { broom?.Dispose(); broom = null; }

        void ShowNotice(string text, string hint, float seconds, Spider about, Action click)
        {
            CloseNotice();
            var near = about ?? Main;
            var wa = near != null ? Screen.FromPoint(new Point((int)near.X, (int)near.Y)).WorkingArea : Screen.PrimaryScreen.WorkingArea;
            notice = new SignWindow(text, wa, K, hint, 310, true);
            noticeTime = seconds; noticeAbout = about; noticeClick = click;
        }

        void CloseNotice() { notice?.Dispose(); notice = null; noticeAbout = null; noticeClick = null; }

        void UpdateNotice(float dt)
        {
            if (notice != null)
            {
                noticeTime -= dt;
                bool clicked = notice.Dismissed, settled = noticeAbout != null && (!Spiders.Contains(noticeAbout) || noticeAbout.Hunger > Spider.WarnAt || !S.Violence);
                if (clicked || settled || noticeTime <= 0)
                {
                    var act = clicked ? noticeClick : null;
                    CloseNotice();
                    act?.Invoke();
                }
            }
            // a hunger warning may replace the news about a fight, but warnings wait for each other
            if (noticeAbout != null) return;
            var hungry = Spiders.FirstOrDefault(s => s.NeedsWarning);
            if (hungry == null) return;
            hungry.Warned();
            ShowNotice($"{hungry.Name} is getting very hungry! Feed it, or it will attack everything.", "click to release prey", 60, hungry, () => SpawnPrey(hungry));
        }

        /// <summary>Makes a new web for this spider in a free corner of its screen (top corners first).</summary>
        public Web CreateWeb(Spider owner)
        {
            if (owner.MyWeb != null) return owner.MyWeb;
            var free = FreeCorners(owner, out var wa);
            if (free.Count == 0) return null;
            int corner = free
                .OrderBy(c => c >= 2 ? 1 : 0)
                .ThenBy(c => M.Len((c == 1 || c == 3 ? wa.Right : wa.Left) - owner.X, (c >= 2 ? wa.Bottom : wa.Top) - owner.Y))
                .First();
            var web = new Web(wa, corner, owner.K, owner);
            webs.Add(web);
            web.ShowWeb();
            if (userHidden || fullscreenHidden) web.Hide();
            return web;
        }

        void RemoveWeb(Web w)
        {
            if (w == null) return;
            webs.Remove(w);
            w.OwnerSpider?.ForgetWeb();
            if (Prey != null && Prey.StuckIn == w) Prey.BreakFree();
            foreach (var b in w.Larder.ToList()) RemoveBundle(b);
            w.Dispose();
        }

        public void ClearWebs()
        {
            foreach (var w in webs.ToList()) RemoveWeb(w);
            foreach (var b in Bundles.ToList()) RemoveBundle(b); // also what wasn't hung up yet
        }

        // ------------------------------------------------------------------ visibility

        public void ToggleHidden()
        {
            userHidden = !userHidden;
            ApplyVisibility();
        }

        void ApplyVisibility()
        {
            bool vis = !userHidden && !fullscreenHidden;
            foreach (var s in Spiders) s.SetVisible(vis);
            foreach (var w in webs) { if (vis) w.ShowWeb(); else w.Hide(); }
            foreach (var b in Bundles) { if (vis) b.Render(); else b.Hide(); }
            if (Prey != null) { if (vis) Prey.Show(); else Prey.Hide(); }
            if (sign != null) { if (vis) sign.Show(); else sign.Hide(); }
            if (notice != null) { if (vis) notice.Show(); else notice.Hide(); }
            foreach (var c in corpses) { if (vis) c.Render(); else c.Hide(); }
            if (!vis) DropBroom();
        }

        // ------------------------------------------------------------------ menu

        ToolStripMenuItem statsItem, napItem, hideItem, removeFriendItem, addFriendItem, startupItem, fullscreenItem, broomItem, violenceItem;
        ToolStripMenuItem preyMenu, sizeMenu, lookMenu, tintMenu, breakMenu, webMenu, renameItem;
        Spider menuTarget;

        public void ShowMenu(Control owner, Spider who)
        {
            menuTarget = who;
            Native.SetForegroundWindow(owner.Handle);
            menu.Show(Control.MousePosition);
        }

        ContextMenuStrip BuildMenu()
        {
            var m = new ContextMenuStrip { ShowImageMargin = false, ShowCheckMargin = true };
            statsItem = new ToolStripMenuItem("…") { Enabled = false };
            m.Items.Add(statsItem);
            m.Items.Add(new ToolStripSeparator());

            var open = new ToolStripMenuItem("Open control panel", null, (s, e) => ShowPanel());
            open.Font = new Font(open.Font, FontStyle.Bold);
            m.Items.Add(open);
            m.Items.Add(new ToolStripSeparator());
            preyMenu = new ToolStripMenuItem("Release prey");
            preyMenu.DropDownItems.Add(new ToolStripMenuItem("Surprise", null, (s, e) => SpawnPrey(menuTarget)));
            foreach (var info in PreyInfo.Choices)
                preyMenu.DropDownItems.Add(new ToolStripMenuItem(info.Label, null, (s, e) => SpawnPrey(menuTarget, info.Kind)));
            m.Items.Add(preyMenu);
            m.Items.Add(new ToolStripMenuItem("Spin a web now", null, (s, e) => (menuTarget ?? Main)?.RequestWeb()));
            napItem = new ToolStripMenuItem("Rest", null, (s, e) => ToggleRest(menuTarget ?? Main));
            m.Items.Add(napItem);
            broomItem = new ToolStripMenuItem("Sweep up remains", null, (s, e) => ToggleBroom());
            m.Items.Add(broomItem);
            m.Items.Add(new ToolStripSeparator());

            addFriendItem = new ToolStripMenuItem("Add another spider", null, (s, e) => AddFriend());
            removeFriendItem = new ToolStripMenuItem("Send this spider away", null, (s, e) => RemoveSpider(menuTarget ?? Spiders.LastOrDefault()));
            m.Items.Add(addFriendItem);
            m.Items.Add(removeFriendItem);
            m.Items.Add(new ToolStripSeparator());

            sizeMenu = new ToolStripMenuItem("Size");
            foreach (var (label, value) in Sizes)
            {
                var item = new ToolStripMenuItem(label) { Tag = value };
                item.Click += (s, e) => SetScale(menuTarget ?? Main, value);
                sizeMenu.DropDownItems.Add(item);
            }
            m.Items.Add(sizeMenu);

            lookMenu = new ToolStripMenuItem("Species");
            foreach (var th in Theme.All)
            {
                var item = new ToolStripMenuItem(th.Name) { Tag = th.Name };
                item.Click += (s, e) => SetSpecies(menuTarget ?? Main, th.Name);
                lookMenu.DropDownItems.Add(item);
            }
            m.Items.Add(lookMenu);

            tintMenu = new ToolStripMenuItem("Colour");
            foreach (var tint in Theme.Tints)
            {
                var item = new ToolStripMenuItem(tint.Name) { Tag = tint.Name };
                item.Click += (s, e) => SetTint(menuTarget ?? Main, tint.Name);
                tintMenu.DropDownItems.Add(item);
            }
            m.Items.Add(tintMenu);

            webMenu = new ToolStripMenuItem("Build a web when left alone for");
            foreach (var (label, minutes) in QuietChoices)
            {
                var item = new ToolStripMenuItem(label) { Tag = minutes };
                item.Click += (s, e) => SetQuietMinutes(minutes);
                webMenu.DropDownItems.Add(item);
            }
            m.Items.Add(webMenu);

            breakMenu = new ToolStripMenuItem("Break reminders every");
            foreach (var (label, minutes) in BreakChoices)
            {
                var item = new ToolStripMenuItem(label) { Tag = minutes };
                item.Click += (s, e) => SetBreakMinutes(minutes);
                breakMenu.DropDownItems.Add(item);
            }
            m.Items.Add(breakMenu);

            fullscreenItem = new ToolStripMenuItem("Hide during full-screen apps", null, (s, e) => ToggleFullscreenSetting());
            startupItem = new ToolStripMenuItem("Start with Windows", null, (s, e) => Settings.StartWithWindows = !Settings.StartWithWindows);
            violenceItem = new ToolStripMenuItem("Violence mode", null, (s, e) => ToggleViolence());
            m.Items.Add(violenceItem);
            m.Items.Add(fullscreenItem);
            m.Items.Add(startupItem);
            m.Items.Add(new ToolStripMenuItem("Clear webs", null, (s, e) => ClearWebs()));
            renameItem = new ToolStripMenuItem("Rename…", null, (s, e) => AskName(menuTarget ?? Main));
            m.Items.Add(renameItem);
            m.Items.Add(new ToolStripSeparator());

            hideItem = new ToolStripMenuItem("Hide spiders", null, (s, e) => ToggleHidden());
            m.Items.Add(hideItem);
            m.Items.Add(new ToolStripMenuItem("Quit", null, (s, e) => Quit()));

            m.Opening += (s, e) => { menuOpen = true; RefreshMenu(); };
            m.Closed += (s, e) => { menuTarget = null; menuOpen = false; Desktop.ScreenChanged(); };
            return m;
        }

        void RefreshMenu()
        {
            var t = menuTarget ?? Main;
            statsItem.Text = t != null ? t.StatsLine : "Desk Spider";
            if (Spiders.Count == 1 && S.FliesEaten > 0) statsItem.Text += $" ({S.FliesEaten} prey eaten)";
            napItem.Text = t != null && t.IsResting ? "Wake up" : "Rest";
            addFriendItem.Enabled = Spiders.Count < MaxSpiders;
            removeFriendItem.Enabled = Spiders.Count > 1;
            removeFriendItem.Text = Spiders.Count > 1 && t != null ? $"Send {t.Name} away" : "Send this spider away";
            renameItem.Text = t != null ? $"Rename {t.Name}…" : "Rename…";
            hideItem.Text = userHidden ? "Show spiders" : "Hide spiders";
            preyMenu.Enabled = Prey == null;
            napItem.Enabled = t == null || !t.Starving;
            broomItem.Enabled = HasRemains;
            broomItem.Text = Sweeping ? "Put the broom away" : "Sweep up remains";
            violenceItem.Checked = S.Violence;
            fullscreenItem.Checked = S.HideInFullscreen;
            startupItem.Checked = Settings.StartWithWindows;
            foreach (ToolStripMenuItem i in sizeMenu.DropDownItems) i.Checked = t != null && Math.Abs((float)i.Tag - t.Look.Scale) < 0.01f;
            foreach (ToolStripMenuItem i in lookMenu.DropDownItems) i.Checked = t != null && (string)i.Tag == t.Look.Species;
            foreach (ToolStripMenuItem i in tintMenu.DropDownItems) i.Checked = t != null && (string)i.Tag == t.Look.Tint;
            foreach (ToolStripMenuItem i in webMenu.DropDownItems) i.Checked = (int)i.Tag == S.QuietMinutes;
            foreach (var o in breakMenu.DropDownItems)
                if (o is ToolStripMenuItem i && i.Tag is int min) i.Checked = min == S.BreakMinutes;
        }

        void AskName(Spider sp)
        {
            if (sp == null) return;
            string name = Microsoft.VisualBasic.Interaction.InputBox("What should this spider be called?", "Desk Spider", sp.Name);
            Rename(sp, name);
        }

        // ------------------------------------------------------------------ icon & shutdown

        public void Quit()
        {
            if (quitting) return;
            quitting = true;
            panel?.Close();
            timer.Stop();
            SyncStats();
            S.Save();
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
            ClearWebs();
            foreach (var s in Spiders) s.Dispose();
            Spiders.Clear();
            CatchPrey();
            CloseNotice();
            DropBroom();
            foreach (var c in corpses) c.Dispose();
            corpses.Clear();
            sign?.Dispose();
            tray.Visible = false;
            tray.Dispose();
            ExitThread();
        }
    }
}
