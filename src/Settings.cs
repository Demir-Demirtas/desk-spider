using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Microsoft.Win32;

namespace DeskSpider
{
    /// <summary>How one spider looks, and how it was doing when the app last closed.</summary>
    internal sealed class SpiderLook
    {
        public string Name = "Itsy", Species = "House spider", Tint = "Natural";
        public float Scale = 0.75f, Hunger = 80, Energy = 90;

        public Theme Theme => Theme.Get(Species, Tint);
    }

    /// <summary>Tiny key=value settings file in %AppData%\DeskSpider.</summary>
    internal sealed class Settings
    {
        /// <summary>Every spider on the screen; the first one is "your" spider (it opens first in the panel).</summary>
        public readonly List<SpiderLook> Spiders = new List<SpiderLook>();
        public int BreakMinutes = 0;
        public int QuietMinutes = 1;
        public bool HideInFullscreen = true;
        /// <summary>Very hungry spiders attack everything, other spiders too. Spiders can die, so it is off until you turn it on.</summary>
        public bool Violence = false;
        public int FliesEaten = 0;
        public DateTime LastSeen = DateTime.Now;

        static string Dir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DeskSpider");
        static string FilePath => Path.Combine(Dir, "settings.ini");
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public static Settings Load()
        {
            var s = new Settings();
            var first = new SpiderLook();
            int friends = 0;
            try
            {
                if (File.Exists(FilePath))
                    foreach (var line in File.ReadAllLines(FilePath))
                    {
                        int eq = line.IndexOf('=');
                        if (eq <= 0) continue;
                        string k = line.Substring(0, eq).Trim(), v = line.Substring(eq + 1).Trim();
                        switch (k)
                        {
                            // one spider per line: Spider=name|species|colour|size|fed|energy
                            case "Spider": var sp = ParseSpider(v); if (sp != null && s.Spiders.Count < PetManager.MaxSpiders) s.Spiders.Add(sp); break;
                            // the older one-spider settings
                            case "Name": first.Name = CleanName(v, first.Name); break;
                            case "Scale": first.Scale = Clamp(F(v, first.Scale), 0.4f, 2f); break;
                            case "Species": if (Theme.IsSpecies(v)) first.Species = v; break;
                            case "Friends": friends = Math.Max(0, Math.Min(5, I(v, 0))); break;
                            case "Hunger": first.Hunger = Clamp(F(v, 80), 0, 100); break;
                            case "Energy": first.Energy = Clamp(F(v, 90), 0, 100); break;

                            case "QuietMinutes": s.QuietMinutes = Math.Max(0, Math.Min(30, I(v, 1))); break;
                            case "BreakMinutes": s.BreakMinutes = Math.Max(0, I(v, 0)); break;
                            case "HideInFullscreen": s.HideInFullscreen = v == "1"; break;
                            case "Violence": s.Violence = v == "1"; break;
                            case "FliesEaten": s.FliesEaten = Math.Max(0, I(v, 0)); break;
                            case "LastSeen":
                                if (DateTime.TryParse(v, Inv, DateTimeStyles.RoundtripKind, out var d)) s.LastSeen = d;
                                break;
                        }
                    }
            }
            catch { /* corrupt file: use defaults */ }

            if (s.Spiders.Count == 0)
            {
                s.Spiders.Add(first);
                for (int i = 0; i < friends; i++) s.Spiders.Add(RandomFriend(s.Spiders));
            }
            // they got a bit hungry while you were away (but never starve)
            double hours = Math.Max(0, (DateTime.Now - s.LastSeen).TotalHours);
            foreach (var sp in s.Spiders)
            {
                sp.Hunger = (float)Math.Max(Math.Min(sp.Hunger, 25), sp.Hunger - hours * 20);
                sp.Energy = 100; // well rested
            }
            return s;
        }

        static readonly string[] FriendNames = { "Boris", "Pixel", "Noodle", "Fuzz", "Ziggy", "Pepper", "Shadow", "Sprinkle", "Mochi", "Bean", "Comet", "Velvet" };

        /// <summary>A new spider of a species that isn't on the screen yet (where possible), with an unused name.</summary>
        public static SpiderLook RandomFriend(List<SpiderLook> have)
        {
            var species = new List<string>();
            foreach (var t in Theme.All) if (!have.Exists(h => h.Species == t.Name)) species.Add(t.Name);
            if (species.Count == 0) foreach (var t in Theme.All) species.Add(t.Name);
            var names = new List<string>();
            foreach (var n in FriendNames) if (!have.Exists(h => h.Name == n)) names.Add(n);
            if (names.Count == 0) names.AddRange(FriendNames);
            return new SpiderLook
            {
                Species = species[M.Rng.Next(species.Count)], Name = names[M.Rng.Next(names.Count)],
                Scale = have.Count > 0 ? have[0].Scale : 0.75f,
            };
        }

        public static string CleanName(string v, string fallback)
        {
            v = (v ?? "").Replace("|", "").Trim();
            if (v.Length == 0) return fallback;
            return v.Length > 20 ? v.Substring(0, 20) : v;
        }

        static SpiderLook ParseSpider(string v)
        {
            var p = v.Split('|');
            if (p.Length < 4) return null;
            var sp = new SpiderLook { Name = CleanName(p[0], "Spider") };
            if (Theme.IsSpecies(p[1])) sp.Species = p[1];
            if (Theme.IsTint(p[2])) sp.Tint = p[2];
            sp.Scale = Clamp(F(p[3], sp.Scale), 0.4f, 2f);
            if (p.Length > 4) sp.Hunger = Clamp(F(p[4], 80), 0, 100);
            if (p.Length > 5) sp.Energy = Clamp(F(p[5], 90), 0, 100);
            return sp;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Dir);
                LastSeen = DateTime.Now;
                var lines = new List<string>();
                foreach (var sp in Spiders)
                    lines.Add("Spider=" + string.Join("|", sp.Name, sp.Species, sp.Tint, sp.Scale.ToString(Inv),
                        sp.Hunger.ToString("0.0", Inv), sp.Energy.ToString("0.0", Inv)));
                lines.Add("QuietMinutes=" + QuietMinutes);
                lines.Add("BreakMinutes=" + BreakMinutes);
                lines.Add("HideInFullscreen=" + (HideInFullscreen ? 1 : 0));
                lines.Add("Violence=" + (Violence ? 1 : 0));
                lines.Add("FliesEaten=" + FliesEaten);
                lines.Add("LastSeen=" + LastSeen.ToString("o", Inv));
                File.WriteAllText(FilePath, string.Join(Environment.NewLine, lines));
            }
            catch { /* not fatal */ }
        }

        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        public static bool StartWithWindows
        {
            get
            {
                try { using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) return k?.GetValue("DeskSpider") != null; }
                catch { return false; }
            }
            set
            {
                try
                {
                    using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                    {
                        // --startup: crawl in quietly, without opening the control panel
                        if (value) k.SetValue("DeskSpider", "\"" + System.Windows.Forms.Application.ExecutablePath + "\" --startup");
                        else k.DeleteValue("DeskSpider", false);
                    }
                }
                catch { }
            }
        }

        static float F(string v, float d) => float.TryParse(v, NumberStyles.Float, Inv, out var f) ? f : d;
        static int I(string v, int d) => int.TryParse(v, NumberStyles.Integer, Inv, out var i) ? i : d;
        static float Clamp(float v, float a, float b) => v < a ? a : v > b ? b : v;
    }
}
