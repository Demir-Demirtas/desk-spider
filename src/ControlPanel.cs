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
        enum Kind { Button, Segment, Toggle, Card, Minimise, Close }

        sealed class Item
        {
            public Kind Kind;
            public RectangleF R;
            public Func<string> Text;
            public Action Click;
            public Func<bool> On, Enabled;
            public Theme Theme;
            public string Spoken; // for screen readers, when the text alone isn't clear
            public bool IsOn => On != null && On();
            public bool IsEnabled => Enabled == null || Enabled();
        }

        const int W = 780, H = 584, TitleH = 44;
        const float RX = 304, RW = 452; // the settings column
        const float SizeY = 244, WebY = 306, BreakY = 368, CountY = 412;

        static readonly Color Bg = Hex(0x16151A), Surface = Hex(0x211F27), SurfaceHot = Hex(0x2C2934), Line = Hex(0x3B3744),
            Silk = Hex(0xEEEAE2), Dim = Hex(0xA39DAB), Amber = Hex(0xE3A038), AmberHot = Hex(0xF0B45A), Ink = Hex(0x1D1406);
        static readonly RectangleF PreviewR = new RectangleF(24, 54, 252, 204), StatsR = new RectangleF(24, 262, 252, 136);

        readonly PetManager mgr;
        readonly List<Item> items = new List<Item>();
        readonly Timer timer = new Timer { Interval = 33 };
        readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
        readonly Font body = Px(12.5f), small = Px(11.5f), strong = Px(12.5f, true), title = Px(14, true), nameFont = Px(20, true);
        readonly Theme titleSpider = Theme.ForIcon(3.4f, 0, false);
        float z = 1;
        Item hot, pressed, renameItem;
        int focus = -1;
        bool showFocus, startup = Settings.StartWithWindows;
        TextBox nameBox;
        double last;
        float statsT;
        string lastState = "";

        // the spider in the preview
        const float PK = 1.4f;
        readonly Legs legs = new Legs();
        float px, py, ph = -0.6f, ptx, pty, pauseT = 1, tuck = 1;
        Theme shown;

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

            var wa = Screen.FromPoint(MousePosition).WorkingArea;
            Location = new Point(wa.Left + wa.Width / 2, wa.Top + wa.Height / 2); // so the window belongs to that monitor
            z = Math.Min(Native.DpiOf(Handle) / 96f, Math.Min(wa.Width / (float)W, wa.Height / (float)H));
            Size = new Size((int)(W * z), (int)(H * z));
            Location = new Point(wa.Left + (wa.Width - Width) / 2, wa.Top + (wa.Height - Height) / 2);

            px = ptx = PreviewR.X + PreviewR.Width / 2;
            py = pty = PreviewR.Y + PreviewR.Height / 2;
            shown = SpiderTheme;
            legs.Reset(px, py, ph, PK, shown, 1);
            timer.Tick += (s, e) => Animate();
            timer.Start();
        }

        static Color Hex(int rgb) => Color.FromArgb(255, rgb >> 16 & 255, rgb >> 8 & 255, rgb & 255);
        static Font Px(float px, bool semibold = false) => new Font(semibold ? "Segoe UI Semibold" : "Segoe UI", px, GraphicsUnit.Pixel);
        Theme SpiderTheme => mgr.Main?.Theme ?? Theme.Get(mgr.S.Species);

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

            // left: the spider
            renameItem = Button(202, 268, 74, 28, () => "Rename", BeginRename);
            Button(24, 412, 122, 34, () => "Release a fly", mgr.SpawnFly, () => mgr.Fly == null && !mgr.Hidden);
            Button(154, 412, 122, 34, () => "Spin a web", () => mgr.Main?.RequestWeb(), () => !mgr.Hidden);
            Button(24, 454, 122, 34, () => mgr.Main != null && mgr.Main.IsResting ? "Wake up" : "Rest", () => mgr.ToggleRest(mgr.Main), () => !mgr.Hidden);
            Button(154, 454, 122, 34, () => "Clear webs", mgr.ClearWebs, () => mgr.HasWebs);

            // right: settings
            for (int i = 0; i < Theme.All.Length; i++)
            {
                var th = Theme.All[i];
                items.Add(new Item
                {
                    Kind = Kind.Card, Theme = th, Text = () => th.Name, Spoken = "Species: " + th.Name,
                    R = new RectangleF(RX + i % 3 * 153.5f, 76 + i / 3 * 70, 145, 62),
                    On = () => S.Species == th.Name, Click = () => mgr.SetSpecies(th),
                });
            }
            Segments(SizeY, "Size", PetManager.Sizes, v => Math.Abs(v - S.Scale) < 0.01f, mgr.SetScale);
            Segments(WebY, "Build a web when left alone for", PetManager.QuietChoices, v => v == S.QuietMinutes, mgr.SetQuietMinutes);
            Segments(BreakY, "Break reminders every", PetManager.BreakChoices, v => v == S.BreakMinutes, mgr.SetBreakMinutes);

            Button(RX + RW - 108, CountY, 32, 30, () => "\u2212", mgr.RemoveFriend, () => mgr.Spiders.Count > 1, "Remove a spider");
            Button(RX + RW - 32, CountY, 32, 30, () => "+", mgr.AddFriend, () => mgr.Spiders.Count < PetManager.MaxSpiders, "Add a spider");
            items.Add(new Item { Kind = Kind.Toggle, R = new RectangleF(RX, 448, RW, 30), Text = () => "Hide during full-screen apps", On = () => S.HideInFullscreen, Click = mgr.ToggleFullscreenSetting });
            items.Add(new Item { Kind = Kind.Toggle, R = new RectangleF(RX, 482, RW, 30), Text = () => "Start with Windows", On = () => startup, Click = ToggleStartup });

            Button(RX + RW - 246, 534, 130, 34, () => mgr.UserHidden ? "Show spiders" : "Hide spiders", mgr.ToggleHidden);
            Button(RX + RW - 108, 534, 108, 34, () => "Quit", () => BeginInvoke(new Action(mgr.Quit)));
        }

        void ToggleStartup()
        {
            Settings.StartWithWindows = !startup;
            startup = Settings.StartWithWindows;
        }

        Item Button(float x, float y, float w, float h, Func<string> text, Action click, Func<bool> enabled = null, string spoken = null)
        {
            var it = new Item { Kind = Kind.Button, R = new RectangleF(x, y, w, h), Text = text, Click = click, Enabled = enabled, Spoken = spoken };
            items.Add(it);
            return it;
        }

        void Segments<T>(float y, string label, (string, T)[] choices, Func<T, bool> isOn, Action<T> set)
        {
            float sw = RW / choices.Length;
            for (int i = 0; i < choices.Length; i++)
            {
                var (text, value) = choices[i];
                items.Add(new Item
                {
                    Kind = Kind.Segment, R = new RectangleF(RX + i * sw, y, sw, 30), Text = () => text, Spoken = label + ": " + text,
                    On = () => isOn(value), Click = () => set(value),
                });
            }
        }

        // ------------------------------------------------------------------ animation

        void Animate()
        {
            double now = clock.Elapsed.TotalSeconds;
            float dt = (float)Math.Min(0.1, now - last);
            last = now;
            if (dt <= 0) return;

            var main = mgr.Main;
            bool resting = main != null && main.IsResting;
            var c = PointToClient(MousePosition);
            var m = new PointF(c.X / z, c.Y / z);
            var room = RectangleF.Inflate(PreviewR, -62, -60);
            float ox = px, oy = py, oh = ph, oldTuck = tuck;
            if (shown != SpiderTheme) { shown = SpiderTheme; legs.Reset(px, py, ph, PK, shown, tuck); InvalidateUnits(PreviewR); }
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
            bool stepping = legs.Update(px, py, ph, (px - ox) / dt, (py - oy) / dt, PK, shown, tuck, dt);
            if (stepping || px != ox || py != oy || ph != oh || tuck != oldTuck) InvalidateUnits(PreviewR);

            statsT -= dt;
            if (statsT <= 0)
            {
                statsT = 0.5f;
                InvalidateUnits(StatsR);
                // repaint the rest only when something changed, e.g. through the right-click menu
                string state = mgr.Spiders.Count.ToString();
                foreach (var it in items) state += it.Text() + it.IsOn + it.IsEnabled;
                if (state != lastState) { lastState = state; Invalidate(); }
            }
        }

        void InvalidateUnits(RectangleF r) => Invalidate(Rectangle.Ceiling(new RectangleF(r.X * z, r.Y * z, r.Width * z, r.Height * z)));

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            timer.Enabled = WindowState != FormWindowState.Minimized;
        }

        // ------------------------------------------------------------------ painting

        static readonly StringFormat Centre = new StringFormat(StringFormatFlags.NoWrap) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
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

            if (clip.IntersectsWith(PreviewR)) PaintPreview(g);
            if (RectangleF.Inflate(PreviewR, 2, 2).Contains(clip)) return; // only the spider moved

            using (var silk = new Pen(Color.FromArgb(26, 214, 218, 226), 1f))
            {
                PaintWeb(g, silk, W + 8, -8, 300, 0.5);
                PaintWeb(g, silk, -6, H + 6, 240, 3.6);
            }

            Renderer.DrawStill(g, 32, 23, -0.8f, 0.3f, titleSpider);
            Say(g, "Desk Spider", title, Silk, new RectangleF(50, 0, 300, TitleH), Near);

            PaintStats(g);
            Label(g, "Species", 54);
            Label(g, "Size", SizeY - 22);
            Label(g, "Build a web when left alone for", WebY - 22);
            Label(g, "Break reminders every", BreakY - 22);
            Say(g, "Spiders on your screen", body, Silk, new RectangleF(RX, CountY, 240, 30), Near);
            Say(g, mgr.Spiders.Count.ToString(), strong, Silk, new RectangleF(RX + RW - 76, CountY, 44, 30), Centre);
            using (var p = new Pen(Line)) g.DrawLine(p, 24, 522, W - 24, 522);
            Say(g, "Your spider stays when you close this window. To come", small, Dim, new RectangleF(24, 533, 350, 18), Near);
            Say(g, "back, click its tray icon or open DeskSpider.exe again.", small, Dim, new RectangleF(24, 551, 350, 18), Near);

            foreach (var y in new[] { SizeY, WebY, BreakY }) Fill(g, new RectangleF(RX, y, RW, 30), 8, Surface);
            for (int i = 0; i < items.Count; i++)
                if (clip.IntersectsWith(RectangleF.Inflate(items[i].R, 6, 6))) PaintItem(g, items[i], showFocus && i == focus);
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
                var m = mgr.Main;
                Renderer.Draw(g, px, py, ph, PK, shown, legs.Feet, m != null && m.Mode == Mode.Eat);
            }
            g.Restore(st);
        }

        void PaintStats(Graphics g)
        {
            var m = mgr.Main;
            if (m == null) return;
            if (nameBox == null) Say(g, m.Name, nameFont, Silk, new RectangleF(21, 264, 178, 34), Near);
            Say(g, mgr.Hidden ? "Hidden" : m.Activity, small, Dim, new RectangleF(24, 297, 250, 20), Near);
            Bar(g, "Fed", m.Hunger, 324);
            Bar(g, "Energy", m.Energy, 348);
            Say(g, "Flies caught", body, Silk, new RectangleF(24, 372, 120, 20), Near);
            Say(g, mgr.S.FliesEaten.ToString(), strong, Silk, new RectangleF(196, 372, 80, 20), Far);
        }

        void Bar(Graphics g, string label, float value, float y)
        {
            Say(g, label, body, Silk, new RectangleF(24, y, 60, 20), Near);
            var r = new RectangleF(84, y + 6, 140, 8);
            Fill(g, r, 4, Line);
            Fill(g, new RectangleF(r.X, r.Y, Math.Max(8, r.Width * value / 100), r.Height), 4, Amber);
            Say(g, $"{value:0}%", strong, Silk, new RectangleF(226, y, 50, 20), Far);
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
                case Kind.Toggle:
                    Say(g, it.Text(), body, Silk, new RectangleF(r.X, r.Y, r.Width - 60, r.Height), Near);
                    var t = new RectangleF(r.Right - 42, r.Y + 4, 42, 22);
                    Fill(g, t, 11, on ? over ? AmberHot : Amber : over ? SurfaceHot : Surface);
                    if (!on) Outline(g, t, 11, Dim);
                    using (var b = new SolidBrush(on ? Ink : Dim)) g.FillEllipse(b, on ? t.Right - 18 : t.X + 4, t.Y + 4, 14, 14);
                    break;
                case Kind.Card:
                    Fill(g, r, 10, over ? SurfaceHot : Surface);
                    Outline(g, r, 10, on ? Amber : over ? Dim : Line, on ? 2 : 1);
                    var pic = new RectangleF(r.X + 6, r.Y + 6, 50, 50);
                    using (var p = Round(pic, 8)) Glow(g, pic, p);
                    Renderer.DrawStill(g, pic.X + 25, pic.Y + 25.5f, -(float)Math.PI / 2, 0.54f, it.Theme);
                    var words = it.Text().Split(' '); // "House spider" goes on two lines
                    for (int i = 0; i < words.Length; i++)
                        Say(g, words[i], on ? strong : body, Silk, new RectangleF(r.X + 60, r.Y + r.Height / 2 - words.Length * 8.5f + i * 17, 84, 17), Near);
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
            if (mgr.Main == null) return;
            nameBox = new TextBox
            {
                BorderStyle = BorderStyle.FixedSingle, BackColor = Surface, ForeColor = Silk, MaxLength = 20, Text = mgr.Main.Name,
                Font = new Font("Segoe UI", 15 * z, GraphicsUnit.Pixel), AccessibleName = "Spider name",
                Bounds = new Rectangle((int)(24 * z), (int)(268 * z), (int)(168 * z), (int)(28 * z)),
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
            if (save) mgr.Rename(box.Text);
            renameItem.Text = () => "Rename";
            Controls.Remove(box);
            box.Font.Dispose();
            box.Dispose();
            Invalidate();
        }

        // ------------------------------------------------------------------ mouse and keyboard

        Item At(Point p)
        {
            foreach (var it in items) if (it.R.Contains(p.X / z, p.Y / z)) return it;
            return null;
        }

        void SetHot(Item it)
        {
            if (it == hot) return;
            foreach (var i in new[] { hot, it }) if (i != null) InvalidateUnits(RectangleF.Inflate(i.R, 4, 4));
            hot = it;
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
                    if (showFocus && focus >= 0) Run(items[focus]);
                    return true;
            }
            return base.ProcessCmdKey(ref msg, key);
        }

        void Step(int by)
        {
            if (focus < 0) focus = by > 0 ? 1 : 2; // start with the spider, not the window buttons
            for (int i = 0; i < items.Count; i++)
            {
                focus = (focus + by + items.Count) % items.Count;
                if (items[focus].IsEnabled) break;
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
                : it.Kind == Kind.Segment || it.Kind == Kind.Card ? AccessibleRole.RadioButton : AccessibleRole.PushButton;
            public override Rectangle Bounds =>
                p.RectangleToScreen(Rectangle.Round(new RectangleF(it.R.X * p.z, it.R.Y * p.z, it.R.Width * p.z, it.R.Height * p.z)));
            public override AccessibleStates State => AccessibleStates.Focusable | (it.IsOn ? AccessibleStates.Checked : 0)
                | (it.IsEnabled ? 0 : AccessibleStates.Unavailable) | (p.showFocus && p.focus >= 0 && p.items[p.focus] == it ? AccessibleStates.Focused : 0);
            public override string DefaultAction => "Press";
            public override void DoDefaultAction() => p.BeginInvoke(new Action(() => p.Run(it)));
        }
    }
}
