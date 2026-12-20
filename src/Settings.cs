using System;
using System.Globalization;
using System.IO;
using Microsoft.Win32;

namespace DeskSpider
{
    /// <summary>Tiny key=value settings file in %AppData%\DeskSpider.</summary>
    internal sealed class Settings
    {
        public string Name = "Itsy";
        public float Scale = 0.75f;
        public string Species = "House spider";
        public int BreakMinutes = 0;
        public int QuietMinutes = 1;
        public bool HideInFullscreen = true;
        public int Friends = 0;
        public float Hunger = 80, Energy = 90;
        public int FliesEaten = 0;
        public DateTime LastSeen = DateTime.Now;

        static string Dir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DeskSpider");
        static string FilePath => Path.Combine(Dir, "settings.ini");
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public static Settings Load()
        {
            var s = new Settings();
            try
            {
                if (!File.Exists(FilePath)) return s;
                foreach (var line in File.ReadAllLines(FilePath))
                {
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = line.Substring(0, eq).Trim(), v = line.Substring(eq + 1).Trim();
                    switch (k)
                    {
                        case "Name": if (v.Length > 0) s.Name = v.Length > 20 ? v.Substring(0, 20) : v; break;
                        case "Scale": s.Scale = Clamp(F(v, s.Scale), 0.4f, 2f); break;
                        case "Species": s.Species = v; break;
                        case "QuietMinutes": s.QuietMinutes = Math.Max(0, Math.Min(30, I(v, 1))); break;
                        case "BreakMinutes": s.BreakMinutes = Math.Max(0, I(v, 0)); break;
                        case "HideInFullscreen": s.HideInFullscreen = v == "1"; break;
                        case "Friends": s.Friends = Math.Max(0, Math.Min(5, I(v, 0))); break;
                        case "Hunger": s.Hunger = Clamp(F(v, 80), 0, 100); break;
                        case "Energy": s.Energy = Clamp(F(v, 90), 0, 100); break;
                        case "FliesEaten": s.FliesEaten = Math.Max(0, I(v, 0)); break;
                        case "LastSeen":
                            if (DateTime.TryParse(v, Inv, DateTimeStyles.RoundtripKind, out var d)) s.LastSeen = d;
                            break;
                    }
                }
                // The spider got a bit hungry while you were away (but never starves).
                double hours = Math.Max(0, (DateTime.Now - s.LastSeen).TotalHours);
                s.Hunger = (float)Math.Max(Math.Min(s.Hunger, 25), s.Hunger - hours * 20);
                s.Energy = 100; // well rested
            }
            catch { /* corrupt file: use defaults */ }
            return s;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Dir);
                LastSeen = DateTime.Now;
                File.WriteAllText(FilePath, string.Join(Environment.NewLine, new[]
                {
                    "Name=" + Name,
                    "Scale=" + Scale.ToString(Inv),
                    "Species=" + Species,
                    "QuietMinutes=" + QuietMinutes,
                    "BreakMinutes=" + BreakMinutes,
                    "HideInFullscreen=" + (HideInFullscreen ? 1 : 0),
                    "Friends=" + Friends,
                    "Hunger=" + Hunger.ToString("0.0", Inv),
                    "Energy=" + Energy.ToString("0.0", Inv),
                    "FliesEaten=" + FliesEaten,
                    "LastSeen=" + LastSeen.ToString("o", Inv),
                }));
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
