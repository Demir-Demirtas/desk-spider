using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace DeskSpider
{
    /// <summary>
    /// The control panel: everything the right-click menu does, in one window. It is drawn by hand in
    /// 96-dpi units and scaled. It is created when opened and thrown away when closed, so it costs
    /// nothing while it isn't on screen.
    /// </summary>
    internal sealed class ControlPanel : Form
    {
        enum Kind { Button, Segment, Toggle, Card, Swatch, Tab, Minimise, Close }
        const int AnyTab = -1, SpiderTab = 0, GeneralTab = 1;

        sealed class Item
        {
            public Kind Kind;
            public RectangleF R;
            public int Tab = AnyTab;
            public Func<string> Text;
            public Action Click;
            public Func<bool> On, Enabled, Shown;
            public Func<Theme> Pic;
            public Func<Color> Colour;
            public string Spoken; // for screen readers, when the text alone isn't clear
            public bool IsOn => On != null && On();
            public bool IsEnabled => Enabled == null || Enabled();
        }

        const int W = 780, H = 692, TitleH = 44;
        const float RX = 304, RW = 452; // the settings column
        const float TabY = 50, TabH = 38, TopY = 102;
        const float CardY = TopY + 22, CardW = 107, CardH = 84, TintY = 510, SizeY = 570;
        const float WebY = TopY + 22, BreakY = TopY + 84, ToggleY = TopY + 140;
        const float ButtonY = TopY + 338; // the buttons on the left, 42 apart

        static readonly Color Bg = Hex(0x16151A), Surface = Hex(0x211F27), SurfaceHot = Hex(0x2C2934), Line = Hex(0x3B3744),
            Silk = Hex(0xEEEAE2), Dim = Hex(0xA39DAB), Amber = Hex(0xE3A038), AmberHot = Hex(0xF0B45A), Ink = Hex(0x1D1406), Alarm = Hex(0xE0483A);
        static readonly RectangleF PreviewR = new RectangleF(24, TopY, 252, 190), StatsR = new RectangleF(24, TopY + 196, 252, 128);

        readonly PetManager mgr;
        readonly List<Item> items = new List<Item>();
        readonly Item[] spiderTabs = new Item[PetManager.MaxSpiders];
        Item addTab;
        readonly Timer timer = new Timer { Interval = 33 };
        readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
        readonly Font body = Px(12.5f), small = Px(11.5f), strong = Px(12.5f, true), title = Px(14, true), nameFont = Px(20, true);
        readonly Theme titleSpider = Theme.ForIcon(3.4f, 0, false);
        float z = 1;
        Item hot, pressed, renameItem;
        int focus = -1, tab = SpiderTab, laidOut = -1;
        bool showFocus, startup = Settings.StartWithWindows;
        Spider picked, renaming;
        TextBox nameBox;
        double last;
        float statsT;
        string lastState = "";

        // the spider in the preview
        readonly Legs legs = new Legs();
        float px, py, ph = -0.6f, ptx, pty, pauseT = 1, tuck = 1, pk = 1.4f;
        Theme shown;
        Spider shownSpider;

        public ControlPanel(PetManager mgr)
        {
            this.mgr = mgr;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            Text = "Desk Spider";
            AccessibleName = "Desk Spider control panel";
            BackColor = Bg;
            Icon = AppIcon.Get(48);
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Opaque, true);
            BuildItems();
            LayoutTabs();

            var wa = Screen.FromPoint(MousePosition).WorkingArea;
            Location = new Point(wa.Left + wa.Width / 2, wa.Top + wa.Height / 2); // so the window belongs to that monitor
            z = Math.Min(Native.DpiOf(Handle) / 96f, Math.Min(wa.Width / (float)W, wa.Height / (float)H));
            Size = new Size((int)(W * z), (int)(H * z));
            Location = new Point(wa.Left + (wa.Width - Width) / 2, wa.Top + (wa.Height - Height) / 2);

            px = ptx = PreviewR.X + PreviewR.Width / 2;
            py = pty = PreviewR.Y + PreviewR.Height / 2;
            ShowSpider(Picked);
            timer.Tick += (s, e) => Animate();
            timer.Start();
        }

        static Color Hex(int rgb) => Color.FromArgb(255, rgb >> 16 & 255, rgb >> 8 & 255, rgb & 255);
        static Font Px(float px, bool semibold = false) => new Font(semibold ? "Segoe UI Semibold" : "Segoe UI", px, GraphicsUnit.Pixel);

        /// <summary>The spider whose tab is open (your first spider if that one has gone).</summary>
        Spider Picked
        {
            get
            {
                if (picked == null || !mgr.Spiders.Contains(picked)) picked = mgr.Main;
                return picked;
            }
        }

        /// <summary>Spiders with long legs are drawn a little smaller so that they fit.</summary>
        static float Fit(Theme th, float k, float legs = 1.1f) => k * Math.Min(1f, legs / th.LegScale / Math.Max(1f, th.LegLen[0] * 0.9f));

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.Style |= 0x00020000 | 0x00080000; // minimise box and system menu, so the taskbar button behaves
                cp.ClassStyle |= 0x00020000;         // drop shadow
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.RoundCorners(Handle);
        }

        /// <summary>Brings the panel to the front, also when it was minimised.</summary>
        public void Present()
        {
            if (!Visible) Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
            Native.SetForegroundWindow(Handle);
        }

        // ------------------------------------------------------------------ contents

        void BuildItems()
        {
            var S = mgr.S;
            items.Add(new Item { Kind = Kind.Minimise, R = new RectangleF(W - 88, 6, 40, 32), Text = () => "Minimise", Click = () => WindowState = FormWindowState.Minimized });
            items.Add(new Item { Kind = Kind.Close, R = new RectangleF(W - 46, 6, 40, 32), Text = () => "Close", Click = Close });

            // tabs: one per spider, a + to add one, and the settings for all of them
            for (int i = 0; i < spiderTabs.Length; i++)
            {
                int n = i;
                Spider SpiderAt() => n < mgr.Spiders.Count ? mgr.Spiders[n] : null;
                spiderTabs[i] = new Item
                {
                    Kind = Kind.Tab, Text = () => SpiderAt()?.Name ?? "", Pic = () => SpiderAt()?.Theme, Shown = () => SpiderAt() != null,
                    On = () => tab == SpiderTab && SpiderAt() == Picked, Click = () => Pick(SpiderAt()),
                };
                items.Add(spiderTabs[i]);
            }
            addTab = new Item
            {
                Kind = Kind.Tab, Text = () => "+", Spoken = "Add a spider", Shown = () => mgr.Spiders.Count < PetManager.MaxSpiders,
                Click = () => { var sp = mgr.AddFriend(); if (sp != null) Pick(sp); },
            };
            items.Add(addTab);
            items.Add(new Item
            {
                Kind = Kind.Tab, R = new RectangleF(W - 24 - 92, TabY, 92, TabH), Text = () => "Settings", Spoken = "Settings for all spiders",
                On = () => tab == GeneralTab, Click = () => { EndRename(true); tab = GeneralTab; Invalidate(); },
            });

            // ---- a spider's tab: left, the spider
            int t = SpiderTab;
            renameItem = Button(t, 202, TopY + 200, 74, 28, () => "Rename", BeginRename);
            PreyButton(0, "Surprise", null);
            for (int i = 0; i < PreyInfo.Choices.Length; i++) PreyButton(i + 1, PreyInfo.Choices[i].Label, PreyInfo.Choices[i].Kind);
            Button(t, 24, ButtonY + 58, 80, 34, () => "Spin a web", () => Picked?.RequestWeb(), () => !mgr.Hidden && Picked != null && !Picked.Starving);
            Button(t, 110, ButtonY + 58, 80, 34, () => Picked != null && Picked.IsResting ? "Wake up" : "Rest", () => mgr.ToggleRest(Picked), () => !mgr.Hidden && Picked != null && !Picked.Starving);
            Button(t, 196, ButtonY + 58, 80, 34, () => "Send away", () => { EndRename(false); mgr.RemoveSpider(Picked); ShowSpider(Picked); },
                () => mgr.Spiders.Count > 1, "Send this spider away");
            BroomButton(t, ButtonY + 100);

            // right: how it looks
            for (int i = 0; i < Theme.All.Length; i++)
            {
                var th = Theme.All[i];
                items.Add(new Item
                {
                    Kind = Kind.Card, Tab = t, Pic = () => Theme.Get(th.Name, Picked?.Look.Tint ?? "Natural"), Text = () => th.Name, Spoken = "Species: " + th.Name,
                    R = new RectangleF(RX + i % 4 * (CardW + 8), CardY + i / 4 * (CardH + 8), CardW, CardH),
                    On = () => Picked?.Look.Species == th.Name, Click = () => mgr.SetSpecies(Picked, th.Name),
                });
            }
            float sw = RW / Theme.Tints.Length;
            for (int i = 0; i < Theme.Tints.Length; i++)
            {
                var tint = Theme.Tints[i];
                items.Add(new Item
                {
                    Kind = Kind.Swatch, Tab = t, R = new RectangleF(RX + i * sw, TintY, sw, 32), Text = () => tint.Name, Spoken = "Colour: " + tint.Name,
                    Colour = () => tint.Swatch.IsEmpty ? Theme.Get(Picked?.Look.Species ?? "", "Natural").AbdomenLight : tint.Swatch,
                    On = () => Picked?.Look.Tint == tint.Name, Click = () => mgr.SetTint(Picked, tint.Name),
                });
            }
            Segments(t, SizeY, "Size", PetManager.Sizes, v => Picked != null && Math.Abs(v - Picked.Look.Scale) < 0.01f, v => mgr.SetScale(Picked, v));

            // ---- settings for all spiders
            t = GeneralTab;
            Button(t, 24, ButtonY, 122, 34, () => "Add a spider", () => { var sp = mgr.AddFriend(); if (sp != null) Pick(sp); },
                () => mgr.Spiders.Count < PetManager.MaxSpiders);
            Button(t, 154, ButtonY, 122, 34, () => "Clear webs", mgr.ClearWebs, () => mgr.HasWebs);
            BroomButton(t, ButtonY + 42);
            Segments(t, WebY, "Build a web when left alone for", PetManager.QuietChoices, v => v == S.QuietMinutes, mgr.SetQuietMinutes);
            Segments(t, BreakY, "Break reminders every", PetManager.BreakChoices, v => v == S.BreakMinutes, mgr.SetBreakMinutes);
            items.Add(new Item { Kind = Kind.Toggle, Tab = t, R = new RectangleF(RX, ToggleY, RW, 30), Text = () => "Hide during full-screen apps", On = () => S.HideInFullscreen, Click = mgr.ToggleFullscreenSetting });
            items.Add(new Item { Kind = Kind.Toggle, Tab = t, R = new RectangleF(RX, ToggleY + 36, RW, 30), Text = () => "Start with Windows", On = () => startup, Click = ToggleStartup });
            items.Add(new Item { Kind = Kind.Toggle, Tab = t, R = new RectangleF(RX, ToggleY + 72, RW, 30), Text = () => "Violence mode", On = () => S.Violence, Click = mgr.ToggleViolence });

            Button(AnyTab, RX + RW - 246, H - 50, 130, 34, () => mgr.UserHidden ? "Show spiders" : "Hide spiders", mgr.ToggleHidden);
            Button(AnyTab, RX + RW - 108, H - 50, 108, 34, () => "Quit", () => BeginInvoke(new Action(mgr.Quit)));
        }

        void PreyButton(int n, string label, PreyKind? kind) =>
            Button(SpiderTab, 24 + n * 64, ButtonY + 16, 60, 34, () => label, () => mgr.SpawnPrey(Picked, kind), () => mgr.Prey == null && !mgr.Hidden, "Release prey: " + label);

        void BroomButton(int onTab, float y) =>
            Button(onTab, 24, y, 252, 34, () => mgr.Sweeping ? "Put the broom away" : "Sweep up remains", mgr.ToggleBroom, () => mgr.HasRemains && !mgr.Hidden);

        /// <summary>Places the spider tabs and the + after them; called when spiders come or go.</summary>
        void LayoutTabs()
        {
            int n = mgr.Spiders.Count;
            if (n == laidOut) return;
            laidOut = n;
            const float tw = 98, gap = 4;
            for (int i = 0; i < spiderTabs.Length; i++) spiderTabs[i].R = new RectangleF(24 + i * (tw + gap), TabY, tw, TabH);
            addTab.R = new RectangleF(24 + n * (tw + gap), TabY, 36, TabH);
            Invalidate();
        }

        void Pick(Spider sp)
        {
            if (sp == null) return;
            EndRename(true);
            picked = sp;
            tab = SpiderTab;
            ShowSpider(sp);
            Invalidate();
        }

        void ShowSpider(Spider sp)
        {
            shownSpider = sp;
            shown = sp?.Theme ?? Theme.All[0];
            pk = Fit(shown, 1.4f);
            px = M.Clamp(px, PreviewR.Left + 60, PreviewR.Right - 60);
            py = M.Clamp(py, PreviewR.Top + 60, PreviewR.Bottom - 60);
            legs.Reset(px, py, ph, pk, shown, tuck);
            InvalidateUnits(PreviewR);
        }

        void ToggleStartup()
        {
            Settings.StartWithWindows = !startup;
            startup = Settings.StartWithWindows;
        }

        Item Button(int onTab, float x, float y, float w, float h, Func<string> text, Action click, Func<bool> enabled = null, string spoken = null)
        {
            var it = new Item { Kind = Kind.Button, Tab = onTab, R = new RectangleF(x, y, w, h), Text = text, Click = click, Enabled = enabled, Spoken = spoken };
            items.Add(it);
            return it;
        }

        void Segments<T>(int onTab, float y, string label, (string, T)[] choices, Func<T, bool> isOn, Action<T> set)
        {
            float sw = RW / choices.Length;
            for (int i = 0; i < choices.Length; i++)
            {
                var (text, value) = choices[i];
                items.Add(new Item
                {
                    Kind = Kind.Segment, Tab = onTab, R = new RectangleF(RX + i * sw, y, sw, 30), Text = () => text, Spoken = label + ": " + text,
                    On = () => isOn(value), Click = () => set(value),
                });
            }
        }

        bool Showing(Item it) => (it.Tab == AnyTab || it.Tab == tab) && (it.Shown == null || it.Shown());

        // ------------------------------------------------------------------ animation

        void Animate()
        {
            double now = clock.Elapsed.TotalSeconds;
            float dt = (float)Math.Min(0.1, now - last);
            last = now;
            if (dt <= 0) return;

            LayoutTabs();
            var sp = Picked;
            if (nameBox != null && !mgr.Spiders.Contains(renaming)) EndRename(false);
            if (sp != shownSpider || (sp != null && sp.Theme != shown)) ShowSpider(sp);
            if (tab == SpiderTab) AnimatePreview(sp, dt);

            statsT -= dt;
            if (statsT <= 0)
            {
                statsT = 0.5f;
                if (tab == SpiderTab) InvalidateUnits(StatsR);
                // repaint the rest only when something changed, e.g. through the right-click menu
                string state = mgr.Spiders.Count + "/" + tab + "/" + mgr.S.FliesEaten;
                foreach (var it in items) if (Showing(it)) state += it.Text() + it.IsOn + it.IsEnabled;
                if (state != lastState) { lastState = state; Invalidate(); }
            }
        }

        void AnimatePreview(Spider sp, float dt)
        {
            bool resting = sp != null && sp.IsResting;
            var c = PointToClient(MousePosition);
            var m = new PointF(c.X / z, c.Y / z);
            float inset = Math.Min(82, shown.Reach * pk * 0.75f);
            var room = RectangleF.Inflate(PreviewR, -inset, -Math.Min(inset, PreviewR.Height / 2 - 12));
            float ox = px, oy = py, oh = ph, oldTuck = tuck;
            tuck = M.Approach(tuck, resting ? 0.8f : 1f, dt * 0.6f);
            if (!resting)
            {
                // wander about, or come to the mouse when it is over the picture
                if (PreviewR.Contains(m)) { ptx = M.Clamp(m.X, room.Left, room.Right); pty = M.Clamp(m.Y, room.Top, room.Bottom); pauseT = 1; }
                else if ((pauseT -= dt) <= 0) { ptx = M.Rnd(room.Left, room.Right); pty = M.Rnd(room.Top, room.Bottom); pauseT = M.Rnd(3, 6); }
                float dx = ptx - px, dy = pty - py, d = M.Len(dx, dy);
                if (d > 4)
                {
                    float diff = (float)Math.IEEERemainder(Math.Atan2(dy, dx) - ph, Math.PI * 2);
                    ph += M.Clamp(diff, -5 * dt, 5 * dt);
                    float move = Math.Min(d, 70 * dt * Math.Max(0, (float)Math.Cos(diff)));
                    px += (float)Math.Cos(ph) * move; py += (float)Math.Sin(ph) * move;
                }
            }
            bool stepping = legs.Update(px, py, ph, (px - ox) / dt, (py - oy) / dt, pk, shown, tuck, dt);
            if (stepping || px != ox || py != oy || ph != oh || tuck != oldTuck) InvalidateUnits(PreviewR);
        }

        void InvalidateUnits(RectangleF r) => Invalidate(Rectangle.Ceiling(new RectangleF(r.X * z, r.Y * z, r.Width * z, r.Height * z)));

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            timer.Enabled = WindowState != FormWindowState.Minimized;
        }

        // ------------------------------------------------------------------ painting

        static readonly StringFormat Centre = new StringFormat(StringFormatFlags.NoWrap) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter };
        static readonly StringFormat Near = new StringFormat(StringFormatFlags.NoWrap) { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter };
        static readonly StringFormat Far = new StringFormat(StringFormatFlags.NoWrap) { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center };

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.Clear(Bg);
            g.ScaleTransform(z, z);
            var clip = new RectangleF(e.ClipRectangle.X / z, e.ClipRectangle.Y / z, e.ClipRectangle.Width / z, e.ClipRectangle.Height / z);

            if (clip.IntersectsWith(PreviewR)) { if (tab == SpiderTab) PaintPreview(g); else PaintGroup(g); }
            if (RectangleF.Inflate(PreviewR, 2, 2).Contains(clip)) return; // only the spider moved

            using (var silk = new Pen(Color.FromArgb(26, 214, 218, 226), 1f))
            {
                PaintWeb(g, silk, W + 8, -8, 300, 0.5);
                PaintWeb(g, silk, -6, H + 6, 240, 3.6);
            }

            Renderer.DrawStill(g, 32, 23, -0.8f, 0.3f, titleSpider);
            Say(g, "Desk Spider", title, Silk, new RectangleF(50, 0, 300, TitleH), Near);
            using (var p = new Pen(Line)) g.DrawLine(p, 24, TabY + TabH, W - 24, TabY + TabH);

            if (tab == SpiderTab)
            {
                PaintStats(g);
                var sp = Picked;
                Label(g, "Species", TopY);
                string tint = sp?.Look.Tint ?? "Natural";
                if (hot != null && hot.Kind == Kind.Swatch && Showing(hot)) tint = hot.Text();
                Label(g, "Colour: " + tint, TintY - 22);
                Label(g, "Size", SizeY - 22);
                Fill(g, new RectangleF(RX, SizeY, RW, 30), 8, Surface);
                Fill(g, new RectangleF(RX, TintY, RW, 32), 8, Surface);
            }
            else
            {
                PaintTotals(g);
                Label(g, "Build a web when left alone for", WebY - 22);
                Label(g, "Break reminders every", BreakY - 22);
                Say(g, $"Below {Spider.RageAt:0}% food a spider attacks everything, weaker spiders too, and the loser", small, Dim, new RectangleF(RX, ToggleY + 102, RW, 18), Near);
                Say(g, $"gets eaten. You are warned at {Spider.WarnAt:0}%. Off: a spider at 0% just rests until it is fed.", small, Dim, new RectangleF(RX, ToggleY + 120, RW, 18), Near);
                foreach (var y in new[] { WebY, BreakY }) Fill(g, new RectangleF(RX, y, RW, 30), 8, Surface);
            }

            using (var p = new Pen(Line)) g.DrawLine(p, 24, H - 64, W - 24, H - 64);
            Say(g, "Your spiders stay when you close this window. To come", small, Dim, new RectangleF(24, H - 53, 350, 18), Near);
            Say(g, "back, click the tray icon or open DeskSpider.exe again.", small, Dim, new RectangleF(24, H - 35, 350, 18), Near);

            for (int i = 0; i < items.Count; i++)
                if (Showing(items[i]) && clip.IntersectsWith(RectangleF.Inflate(items[i].R, 6, 6))) PaintItem(g, items[i], showFocus && i == focus);
            using (var p = new Pen(Line)) g.DrawRectangle(p, 0.5f, 0.5f, W - 1, H - 1);
        }

        void Label(Graphics g, string text, float y) => Say(g, text, small, Dim, new RectangleF(RX, y, RW, 20), Near);

        static void Say(Graphics g, string text, Font f, Color c, RectangleF r, StringFormat sf)
        {
            using (var b = new SolidBrush(c)) g.DrawString(text, f, b, r, sf);
        }

        static GraphicsPath Round(RectangleF r, float rad)
        {
            var p = new GraphicsPath();
            float d = rad * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        static void Fill(Graphics g, RectangleF r, float rad, Color c)
        {
            using (var p = Round(r, rad)) using (var b = new SolidBrush(c)) g.FillPath(b, p);
        }

        static void Outline(Graphics g, RectangleF r, float rad, Color c, float width = 1)
        {
            using (var p = Round(r, rad)) using (var pen = new Pen(c, width)) g.DrawPath(pen, p);
        }

        /// <summary>An orb web: radii and sagging spiral threads around (hx, hy).</summary>
        static void PaintWeb(Graphics g, Pen pen, float hx, float hy, float size, double turn)
        {
            const int n = 18;
            var dir = new PointF[n + 1];
            for (int i = 0; i <= n; i++)
            {
                double a = turn + i % n * Math.PI * 2 / n + Math.Sin(i % n * 2.4) * 0.05;
                dir[i] = new PointF((float)Math.Cos(a), (float)Math.Sin(a));
            }
            for (int i = 0; i < n; i++) g.DrawLine(pen, hx, hy, hx + dir[i].X * size, hy + dir[i].Y * size);
            var sag = new PointF[3];
            for (float r = size * 0.12f; r < size * 0.95f; r += size * 0.075f)
                for (int i = 0; i < n; i++)
                {
                    sag[0] = new PointF(hx + dir[i].X * r, hy + dir[i].Y * r);
                    sag[1] = new PointF(hx + (dir[i].X + dir[i + 1].X) * r * 0.465f, hy + (dir[i].Y + dir[i + 1].Y) * r * 0.465f);
                    sag[2] = new PointF(hx + dir[i + 1].X * r, hy + dir[i + 1].Y * r);
                    g.DrawCurve(pen, sag);
                }
        }

        /// <summary>A lit patch behind a spider, so that even a black widow stands out.</summary>
        static void Glow(Graphics g, RectangleF r, GraphicsPath shape)
        {
            using (var p = new GraphicsPath())
            {
                p.AddEllipse(RectangleF.Inflate(r, r.Width * 0.3f, r.Height * 0.3f));
                using (var b = new PathGradientBrush(p) { CenterColor = Hex(0xB9B2BC), SurroundColors = new[] { Hex(0x4A4552) } }) g.FillPath(b, shape);
            }
        }

        void PaintPreview(Graphics g)
        {
            var st = g.Save();
            using (var card = Round(PreviewR, 12))
            {
                Glow(g, PreviewR, card);
                g.SetClip(card, CombineMode.Intersect);
                using (var silk = new Pen(Color.FromArgb(95, 240, 242, 248), 1f))
                    PaintWeb(g, silk, PreviewR.Right - 34, PreviewR.Top + 30, 190, 0.2);
                var m = Picked;
                Renderer.Draw(g, px, py, ph, pk, shown, legs.Feet, m != null && m.HasMouthful);
            }
            g.Restore(st);
        }

        /// <summary>On the settings tab: everyone together.</summary>
        void PaintGroup(Graphics g)
        {
            var st = g.Save();
            using (var card = Round(PreviewR, 12))
            {
                Glow(g, PreviewR, card);
                g.SetClip(card, CombineMode.Intersect);
                using (var silk = new Pen(Color.FromArgb(95, 240, 242, 248), 1f))
                    PaintWeb(g, silk, PreviewR.Right - 34, PreviewR.Top + 30, 190, 0.2);
                int n = mgr.Spiders.Count, cols = n <= 1 ? 1 : n <= 4 ? 2 : 3, rows = (n + cols - 1) / cols;
                float cw = PreviewR.Width / cols, ch = PreviewR.Height / rows;
                for (int i = 0; i < n; i++)
                {
                    var th = mgr.Spiders[i].Theme;
                    float k = Math.Min(1.3f, Math.Min(cw, ch) * 0.46f / th.Reach);
                    Renderer.DrawStill(g, PreviewR.X + (i % cols + 0.5f) * cw, PreviewR.Y + (i / cols + 0.5f) * ch, -(float)Math.PI / 2 + (i % 3 - 1) * 0.35f, k, th);
                }
            }
            g.Restore(st);
        }

        void PaintStats(Graphics g)
        {
            var m = Picked;
            if (m == null) return;
            if (nameBox == null) Say(g, m.Name, nameFont, Silk, new RectangleF(21, TopY + 196, 178, 34), Near);
            Say(g, mgr.Hidden ? "Hidden" : m.Activity, small, Dim, new RectangleF(24, TopY + 229, 250, 20), Near);
            Bar(g, "Fed", m.Hunger, TopY + 254);
            Bar(g, "Energy", m.Energy, TopY + 278);
            Bar(g, "Strength", m.Theme.Strength * 10, TopY + 302, $"{m.Theme.Strength}/10");
            Say(g, "Release prey", small, Dim, new RectangleF(24, ButtonY - 6, 250, 18), Near);
        }

        void PaintTotals(Graphics g)
        {
            int n = mgr.Spiders.Count;
            Say(g, n == 1 ? "1 spider on your screen" : $"{n} spiders on your screen", nameFont, Silk, new RectangleF(21, TopY + 196, 255, 34), Near);
            Say(g, "Each spider has its own tab above.", small, Dim, new RectangleF(24, TopY + 229, 250, 20), Near);
            Say(g, "Prey eaten", body, Silk, new RectangleF(24, TopY + 256, 120, 20), Near);
            Say(g, mgr.S.FliesEaten.ToString(), strong, Silk, new RectangleF(196, TopY + 256, 80, 20), Far);
        }

        void Bar(Graphics g, string label, float value, float y, string text = null)
        {
            Say(g, label, body, Silk, new RectangleF(24, y, 60, 20), Near);
            var r = new RectangleF(84, y + 6, 140, 8);
            Fill(g, r, 4, Line);
            Fill(g, new RectangleF(r.X, r.Y, Math.Max(8, r.Width * value / 100), r.Height), 4, text == null && value < Spider.WarnAt ? Alarm : Amber);
            Say(g, text ?? $"{value:0}%", strong, Silk, new RectangleF(226, y, 50, 20), Far);
        }

        void PaintItem(Graphics g, Item it, bool focused)
        {
            bool on = it.IsOn, enabled = it.IsEnabled, over = it == hot && enabled, down = over && it == pressed;
            var r = it.R;
            switch (it.Kind)
            {
                case Kind.Button:
                    Fill(g, r, 8, down ? Line : over ? SurfaceHot : Surface);
                    Outline(g, r, 8, over ? Amber : Line);
                    Say(g, it.Text(), strong, enabled ? Silk : Color.FromArgb(120, Dim), r, Centre);
                    break;
                case Kind.Segment:
                    if (on || over) Fill(g, RectangleF.Inflate(r, -3, -3), 6, on ? Amber : Line);
                    Say(g, it.Text(), on ? strong : body, on ? Ink : Silk, r, Centre);
                    break;
                case Kind.Swatch:
                    if (on || over) Fill(g, RectangleF.Inflate(r, -3, -3), 6, on ? Amber : Line);
                    float d = 18, sx = r.X + (r.Width - d) / 2, sy = r.Y + (r.Height - d) / 2;
                    using (var b = new SolidBrush(it.Colour())) g.FillEllipse(b, sx, sy, d, d);
                    using (var p = new Pen(on ? Ink : Color.FromArgb(120, Silk), 1.2f)) g.DrawEllipse(p, sx, sy, d, d);
                    break;
                case Kind.Toggle:
                    Say(g, it.Text(), body, Silk, new RectangleF(r.X, r.Y, r.Width - 60, r.Height), Near);
                    var t = new RectangleF(r.Right - 42, r.Y + 4, 42, 22);
                    Fill(g, t, 11, on ? over ? AmberHot : Amber : over ? SurfaceHot : Surface);
                    if (!on) Outline(g, t, 11, Dim);
                    using (var b = new SolidBrush(on ? Ink : Dim)) g.FillEllipse(b, on ? t.Right - 18 : t.X + 4, t.Y + 4, 14, 14);
                    break;
                case Kind.Tab:
                    if (on || over) Fill(g, new RectangleF(r.X, r.Y, r.Width, r.Height + 6), 8, on ? Surface : SurfaceHot);
                    if (on) using (var b = new SolidBrush(Amber)) g.FillRectangle(b, r.X + 8, r.Bottom - 2.5f, r.Width - 16, 2.5f);
                    var th = it.Pic?.Invoke();
                    if (th != null)
                    {
                        Renderer.DrawStill(g, r.X + 17, r.Y + r.Height / 2, -(float)Math.PI / 2, Fit(th, 0.3f), th, 0.5f);
                        Say(g, it.Text(), on ? strong : body, on ? Silk : Dim, new RectangleF(r.X + 32, r.Y, r.Width - 36, r.Height), Near);
                    }
                    else Say(g, it.Text(), it.Text() == "+" ? title : on ? strong : body, on || it.Text() == "+" ? Silk : Dim, r, Centre);
                    break;
                case Kind.Card:
                    Fill(g, r, 10, over ? SurfaceHot : Surface);
                    Outline(g, r, 10, on ? Amber : over ? Dim : Line, on ? 2 : 1);
                    var pic = new RectangleF(r.X + 5, r.Y + 5, r.Width - 10, 56);
                    var ct = it.Pic();
                    using (var p = Round(pic, 8))
                    {
                        Glow(g, pic, p);
                        var cs = g.Save();
                        g.SetClip(p, CombineMode.Intersect);
                        Renderer.DrawStill(g, pic.X + pic.Width / 2, pic.Y + pic.Height / 2 + 2, -(float)Math.PI / 2, Fit(ct, 0.6f, 1.1f), ct);
                        g.Restore(cs);
                    }
                    Say(g, it.Text(), on ? strong : small, on ? Silk : Dim, new RectangleF(r.X + 2, pic.Bottom, r.Width - 4, r.Bottom - pic.Bottom), Centre);
                    break;
                default:
                    if (over) Fill(g, r, 8, SurfaceHot);
                    float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2;
                    using (var p = new Pen(over ? Silk : Dim, 1.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    {
                        if (it.Kind == Kind.Minimise) g.DrawLine(p, cx - 5, cy, cx + 5, cy);
                        else
                        {
                            g.DrawLine(p, cx - 4.5f, cy - 4.5f, cx + 4.5f, cy + 4.5f);
                            g.DrawLine(p, cx - 4.5f, cy + 4.5f, cx + 4.5f, cy - 4.5f);
                        }
                    }
                    break;
            }
            if (focused) Outline(g, RectangleF.Inflate(r, 3, 3), 10, Silk, 1.5f);
        }

        // ------------------------------------------------------------------ renaming in place

        void BeginRename()
        {
            if (nameBox != null) { EndRename(true); return; }
            if (Picked == null) return;
            renaming = Picked;
            nameBox = new TextBox
            {
                BorderStyle = BorderStyle.FixedSingle, BackColor = Surface, ForeColor = Silk, MaxLength = 20, Text = Picked.Name,
                Font = new Font("Segoe UI", 15 * z, GraphicsUnit.Pixel), AccessibleName = "Spider name",
                Bounds = new Rectangle((int)(24 * z), (int)((TopY + 200) * z), (int)(168 * z), (int)(28 * z)),
            };
            renameItem.Text = () => "Save";
            Controls.Add(nameBox);
            nameBox.SelectAll();
            nameBox.Focus();
            Invalidate();
        }

        void EndRename(bool save)
        {
            if (nameBox == null) return;
            var box = nameBox;
            nameBox = null;
            if (save) mgr.Rename(renaming, box.Text);
            renameItem.Text = () => "Rename";
            Controls.Remove(box);
            box.Font.Dispose();
            box.Dispose();
            Invalidate();
        }

        // ------------------------------------------------------------------ mouse and keyboard

        Item At(Point p)
        {
            foreach (var it in items) if (Showing(it) && it.R.Contains(p.X / z, p.Y / z)) return it;
            return null;
        }

        void SetHot(Item it)
        {
            if (it == hot) return;
            var old = hot;
            foreach (var i in new[] { hot, it }) if (i != null) InvalidateUnits(RectangleF.Inflate(i.R, 4, 4));
            hot = it;
            if ((it?.Kind ?? Kind.Button) == Kind.Swatch || (old?.Kind ?? Kind.Button) == Kind.Swatch) InvalidateUnits(new RectangleF(RX, TintY - 22, RW, 20));
            Cursor = it != null && it.IsEnabled ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseMove(MouseEventArgs e) => SetHot(At(e.Location));
        protected override void OnMouseLeave(EventArgs e) => SetHot(null);

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            showFocus = false;
            pressed = At(e.Location);
            if (pressed != renameItem) EndRename(true);
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            var it = pressed;
            pressed = null;
            if (e.Button == MouseButtons.Left && it != null && it == At(e.Location)) Run(it);
        }

        void Run(Item it)
        {
            if (!it.IsEnabled) return;
            it.Click();
            if (!IsDisposed) Invalidate();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys key)
        {
            if (nameBox != null)
            {
                if (key == Keys.Enter) { EndRename(true); return true; }
                if (key == Keys.Escape) { EndRename(false); return true; }
                if (key != Keys.Tab && key != (Keys.Tab | Keys.Shift)) return base.ProcessCmdKey(ref msg, key);
                EndRename(true);
            }
            switch (key)
            {
                case Keys.Escape: Close(); return true;
                case Keys.Tab: case Keys.Right: case Keys.Down: Step(1); return true;
                case Keys.Tab | Keys.Shift: case Keys.Left: case Keys.Up: Step(-1); return true;
                case Keys.Enter: case Keys.Space:
                    if (showFocus && focus >= 0 && Showing(items[focus])) Run(items[focus]);
                    return true;
            }
            return base.ProcessCmdKey(ref msg, key);
        }

        void Step(int by)
        {
            if (focus < 0) focus = by > 0 ? 1 : 2; // start with the tabs, not the window buttons
            for (int i = 0; i < items.Count; i++)
            {
                focus = (focus + by + items.Count) % items.Count;
                if (items[focus].IsEnabled && Showing(items[focus])) break;
            }
            showFocus = true;
            AccessibilityNotifyClients(AccessibleEvents.Focus, focus);
            Invalidate();
        }

        protected override void WndProc(ref Message m)
        {
            const int WM_NCHITTEST = 0x84, WM_DPICHANGED = 0x2E0;
            if (m.Msg == WM_DPICHANGED)
            {
                // moved to a monitor with another scale
                EndRename(true);
                z = (m.WParam.ToInt64() & 0xFFFF) / 96f;
                var r = (Native.RECT)System.Runtime.InteropServices.Marshal.PtrToStructure(m.LParam, typeof(Native.RECT));
                Bounds = new Rectangle(r.Left, r.Top, (int)(W * z), (int)(H * z));
                Invalidate();
                return;
            }
            base.WndProc(ref m);
            if (m.Msg == WM_NCHITTEST && m.Result == (IntPtr)1)
            {
                long l = m.LParam.ToInt64();
                var p = PointToClient(new Point((short)(l & 0xFFFF), (short)(l >> 16 & 0xFFFF)));
                if (p.Y < TitleH * z && At(p) == null) m.Result = (IntPtr)2; // drag by the title bar
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            EndRename(true);
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                timer.Dispose();
                foreach (var f in new[] { body, small, strong, title, nameFont }) f.Dispose();
            }
            base.Dispose(disposing);
        }

        // ------------------------------------------------------------------ screen readers

        protected override AccessibleObject CreateAccessibilityInstance() => new Root(this);

        sealed class Root : ControlAccessibleObject
        {
            readonly ControlPanel p;
            public Root(ControlPanel p) : base(p) { this.p = p; }
            public override int GetChildCount() => p.items.Count;
            public override AccessibleObject GetChild(int i) => i >= 0 && i < p.items.Count ? new Child(p, p.items[i], this) : null;
            public override AccessibleObject GetFocused() => p.showFocus && p.focus >= 0 ? GetChild(p.focus) : this;
            public override AccessibleObject HitTest(int x, int y)
            {
                var it = p.At(p.PointToClient(new Point(x, y)));
                return it != null ? new Child(p, it, this) : (AccessibleObject)this;
            }
        }

        sealed class Child : AccessibleObject
        {
            readonly ControlPanel p;
            readonly Item it;
            readonly AccessibleObject parent;
            public Child(ControlPanel p, Item it, AccessibleObject parent) { this.p = p; this.it = it; this.parent = parent; }
            public override AccessibleObject Parent => parent;
            public override string Name { get => it.Spoken ?? it.Text(); set { } }
            public override AccessibleRole Role => it.Kind == Kind.Toggle ? AccessibleRole.CheckButton
                : it.Kind == Kind.Tab ? AccessibleRole.PageTab
                : it.Kind == Kind.Segment || it.Kind == Kind.Card || it.Kind == Kind.Swatch ? AccessibleRole.RadioButton : AccessibleRole.PushButton;
            public override Rectangle Bounds =>
                p.RectangleToScreen(Rectangle.Round(new RectangleF(it.R.X * p.z, it.R.Y * p.z, it.R.Width * p.z, it.R.Height * p.z)));
            public override AccessibleStates State => AccessibleStates.Focusable | (it.IsOn ? AccessibleStates.Checked : 0)
                | (it.IsEnabled ? 0 : AccessibleStates.Unavailable) | (p.Showing(it) ? 0 : AccessibleStates.Invisible) | (p.showFocus && p.focus >= 0 && p.items[p.focus] == it ? AccessibleStates.Focused : 0);
            public override string DefaultAction => "Press";
            public override void DoDefaultAction() => p.BeginInvoke(new Action(() => p.Run(it)));
        }
    }
}
