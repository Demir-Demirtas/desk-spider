using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace DeskSpider
{
    internal enum Mark { Chevrons, RedSpots, WhiteSpots, Cross, Plain, Peacock, Mirror, Spiny, Smiley, Sapphire, Saddle, Crab }

    /// <summary>A spider species: colours, body proportions and markings.</summary>
    internal sealed class Theme
    {
        public readonly string Name, Tint;
        public readonly Mark Mark;
        public readonly Color Carapace, CarapaceLight, Abdomen, AbdomenLight, MarkColor, Leg, LegBand, Eye;
        public readonly float AbdW, AbdH, CephW, CephH, LegScale, LegWidth, Gloss;
        public readonly bool Hairy, BigEyes;
        /// <summary>Per leg pair (front to back): length multiplier and the angle its foot rests at, in degrees.</summary>
        public readonly float[] LegLen, FootAngle;

        public readonly SolidBrush MarkBrush, LegBandBrush, EyeBrush, ChelBrush;
        public readonly Pen MarkPen, StripePen, LegPen, FuzzPen;

        static readonly float[] NormalLegs = { 1, 1, 1, 1 };
        static readonly float[] NormalFeet = { 37, 76, 111, 143 };

        Theme(string name, Mark mark, string carapace, string carapaceLight, string abdomen, string abdomenLight,
              string markColor, string leg, string legBand, float abdW, float abdH, float cephW, float cephH,
              float legScale, float legWidth, bool hairy, float gloss, bool bigEyes = false,
              float[] legLen = null, float[] footAngle = null)
            : this(name, "Natural", mark, Hex(carapace), Hex(carapaceLight), Hex(abdomen), Hex(abdomenLight), Hex(markColor), Hex(leg), Hex(legBand),
                   abdW, abdH, cephW, cephH, legScale, legWidth, hairy, gloss, bigEyes, legLen ?? NormalLegs, footAngle ?? NormalFeet)
        { }

        Theme(string name, string tint, Mark mark, Color carapace, Color carapaceLight, Color abdomen, Color abdomenLight,
              Color markColor, Color leg, Color legBand, float abdW, float abdH, float cephW, float cephH,
              float legScale, float legWidth, bool hairy, float gloss, bool bigEyes, float[] legLen, float[] footAngle)
        {
            Name = name; Tint = tint; Mark = mark;
            Carapace = carapace; CarapaceLight = carapaceLight;
            Abdomen = abdomen; AbdomenLight = abdomenLight;
            MarkColor = markColor; Leg = leg; LegBand = legBand;
            Eye = Color.FromArgb(255, 10, 8, 10);
            AbdW = abdW; AbdH = abdH; CephW = cephW; CephH = cephH;
            LegScale = legScale; LegWidth = legWidth; Hairy = hairy; Gloss = gloss; BigEyes = bigEyes;
            LegLen = legLen; FootAngle = footAngle;

            MarkBrush = new SolidBrush(MarkColor);
            LegBandBrush = new SolidBrush(LegBand);
            EyeBrush = new SolidBrush(Eye);
            ChelBrush = new SolidBrush(Darken(Carapace, 0.7f));
            MarkPen = new Pen(MarkColor, 1.3f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            StripePen = new Pen(Color.FromArgb(150, Darken(Carapace, 0.45f)), 1.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            LegPen = new Pen(Leg, 1f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            FuzzPen = new Pen(Color.FromArgb(70, Lighten(Leg, 1.35f)), 1f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        }

        /// <summary>The same species in another colour.</summary>
        Theme(Theme b, string tint, Func<Color, Color> paint)
            : this(b.Name, tint, b.Mark, paint(b.Carapace), paint(b.CarapaceLight), paint(b.Abdomen), paint(b.AbdomenLight),
                   b.MarkColor, paint(b.Leg), paint(b.LegBand), b.AbdW, b.AbdH, b.CephW, b.CephH,
                   b.LegScale, b.LegWidth, b.Hairy, b.Gloss, b.BigEyes, b.LegLen, b.FootAngle)
        { }

        static Color Hex(string s) => ColorTranslator.FromHtml(s);
        public static Color Darken(Color c, float f) => Color.FromArgb(c.A, (int)(c.R * f), (int)(c.G * f), (int)(c.B * f));
        public static Color Lighten(Color c, float f) =>
            Color.FromArgb(c.A, Math.Min(255, (int)(c.R * f + 8)), Math.Min(255, (int)(c.G * f + 8)), Math.Min(255, (int)(c.B * f + 8)));

        /// <summary>How far a foot can reach from the body centre, in spider units (for window sizes).</summary>
        public float Reach
        {
            get
            {
                float r = 0;
                for (int j = 0; j < 4; j++) r = Math.Max(r, (Renderer.L1[j] + Renderer.L2[j]) * LegScale * LegLen[j]);
                return r + 12;
            }
        }

        public static readonly Theme[] All =
        {
            //          name                  mark            carapace   carapaceLt  abdomen    abdomenLt  mark       leg        legBand    abdW  abdH   cephW cephH legs   legW  hairy  gloss
            new Theme("House spider",       Mark.Chevrons,  "#6E5845", "#9A8068",  "#5A4736", "#85705A", "#A08A70", "#5F4B3A", "#3B2E24", 11f,  8.0f,  7.5f, 6.2f, 1.00f, 1.6f, true,  0.15f),
            new Theme("Black widow",        Mark.RedSpots,  "#121014", "#3A3640",  "#0C0A0E", "#4A4652", "#C8102E", "#151317", "#0A090B", 12f,  10.5f, 6.5f, 5.4f, 1.12f, 1.35f, false, 0.65f),
            new Theme("Jumping spider",     Mark.WhiteSpots,"#1D1B1C", "#3E3A3B",  "#262223", "#4D4746", "#ECE6DC", "#2A2626", "#8E867C", 8.5f, 7f,    8.0f, 7.0f, 0.72f, 2.1f, true,  0.25f, true),
            new Theme("Garden spider",      Mark.Cross,     "#7A5634", "#A57A50",  "#9A6430", "#C68C52", "#F2EBDD", "#7B5532", "#C9A274", 12.5f, 10.5f, 6.8f, 5.8f, 1.05f, 1.55f, true, 0.2f),
            new Theme("Tarantula",          Mark.Plain,     "#2A211C", "#4C3E34",  "#33261F", "#5A463A", "#B5703A", "#2B221D", "#C27A3C", 12f,  10f,   9.0f, 7.6f, 0.92f, 2.7f, true,  0.08f),
            // the eccentric ones
            new Theme("Peacock spider",     Mark.Peacock,   "#2A2224", "#5A4A40",  "#1E62B4", "#46B6EA", "#F2622A", "#3A2E28", "#E8E0D0", 8.5f, 8.2f,  7.6f, 6.6f, 0.72f, 2.0f, true,  0.35f, true),
            new Theme("Mirror spider",      Mark.Mirror,    "#8A7A4A", "#C8B880",  "#9EA8B4", "#F4F8FC", "#EEF4FA", "#A08A50", "#6E5A30", 10f,  9f,    5.6f, 4.8f, 1.05f, 1.2f, false, 0.8f),
            new Theme("Spiny orb-weaver",   Mark.Spiny,     "#1A1414", "#3A3030",  "#F2ECD6", "#FFFFFF", "#D2231E", "#1C1616", "#2E2626", 7.2f, 12.5f, 4.8f, 4.4f, 0.78f, 1.4f, false, 0.3f),
            new Theme("Happy-face spider",  Mark.Smiley,    "#E2D470", "#FFF6B8",  "#F0E066", "#FFFBC8", "#D8283A", "#E2D78C", "#CDBB52", 9f,   8f,    5.0f, 4.4f, 1.15f, 1.05f, false, 0.55f),
            new Theme("Sapphire tarantula", Mark.Sapphire,  "#2C4F9E", "#6E9AE8",  "#203468", "#4E70BE", "#C9D6F2", "#2D4C9A", "#F2C230", 12f,  9.5f,  8.6f, 7.4f, 0.95f, 2.6f, true,  0.2f),
            new Theme("Daddy long-legs",    Mark.Saddle,    "#CDBFA8", "#EDE3D2",  "#C4B49A", "#E9DDC8", "#8A7A66", "#9C8C76", "#6E604E", 9.5f, 4.6f,  4.6f, 4.4f, 1.85f, 0.75f, false, 0.25f),
            new Theme("Crab spider",        Mark.Crab,      "#E6E0CA", "#FFFFF4",  "#F0ECD4", "#FFFFFF", "#E07A9A", "#E2DAC2", "#D8B0B4", 8f,   9.8f,  6.8f, 6.4f, 1.0f,  1.7f, false, 0.15f, false,
                      new[] { 1.3f, 1.25f, 0.6f, 0.62f }, new[] { 66f, 94f, 118f, 148f }),
        };

        /// <summary>Colours a spider can be recoloured in. Hue in degrees; negative values are special looks.</summary>
        public static readonly (string Name, float Hue, Color Swatch)[] Tints =
        {
            ("Natural", -1, Color.Empty),
            ("Gold", 44, ColorTranslator.FromHtml("#E3A82C")),
            ("Ruby", 350, ColorTranslator.FromHtml("#C8243E")),
            ("Emerald", 145, ColorTranslator.FromHtml("#2E9E5E")),
            ("Ocean", 205, ColorTranslator.FromHtml("#2F7FCF")),
            ("Violet", 278, ColorTranslator.FromHtml("#8A4FD0")),
            ("Albino", -2, ColorTranslator.FromHtml("#F1EEE8")),
            ("Shadow", -3, ColorTranslator.FromHtml("#26232B")),
        };

        static readonly Dictionary<string, Theme> tinted = new Dictionary<string, Theme>();

        /// <summary>A species by name, recoloured with a tint. Themes are cached, so asking again costs nothing.</summary>
        public static Theme Get(string name, string tint = "Natural")
        {
            Theme b = All[0];
            foreach (var t in All)
                if (string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase)) { b = t; break; }
            int ti = Array.FindIndex(Tints, x => string.Equals(x.Name, tint, StringComparison.OrdinalIgnoreCase));
            if (ti <= 0) return b;
            string key = b.Name + "/" + Tints[ti].Name;
            if (tinted.TryGetValue(key, out var have)) return have;
            float hue = Tints[ti].Hue;
            Func<Color, Color> paint;
            if (hue == -2) paint = c => { ToHsl(c, out _, out _, out float l); return FromHsl(30, 0.12f, 0.55f + l * 0.4f, c.A); };
            else if (hue == -3) paint = c => { ToHsl(c, out float h, out float s, out float l); return FromHsl(h, s * 0.25f, l * 0.35f + 0.02f, c.A); };
            else paint = c => { ToHsl(c, out _, out float s, out float l); return FromHsl(hue, Math.Max(0.45f, Math.Min(0.85f, s + 0.35f)), Math.Max(0.08f, l), c.A); };
            var made = new Theme(b, Tints[ti].Name, paint);
            tinted[key] = made;
            return made;
        }

        public static bool IsSpecies(string name) => Array.Exists(All, t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase));
        public static bool IsTint(string name) => Array.Exists(Tints, t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase));

        static void ToHsl(Color c, out float h, out float s, out float l)
        {
            float r = c.R / 255f, g = c.G / 255f, b = c.B / 255f;
            float max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
            l = (max + min) / 2;
            if (max == min) { h = s = 0; return; }
            float d = max - min;
            s = l > 0.5f ? d / (2 - max - min) : d / (max + min);
            if (max == r) h = (g - b) / d + (g < b ? 6 : 0);
            else if (max == g) h = (b - r) / d + 2;
            else h = (r - g) / d + 4;
            h *= 60;
        }

        static Color FromHsl(float h, float s, float l, int a)
        {
            l = Math.Max(0, Math.Min(1, l));
            float q = l < 0.5f ? l * (1 + s) : l + s - l * s, p = 2 * l - q;
            return Color.FromArgb(a, (int)(Part(p, q, h + 120) * 255), (int)(Part(p, q, h) * 255), (int)(Part(p, q, h - 120) * 255));
        }

        static float Part(float p, float q, float t)
        {
            t = (t % 360 + 360) % 360 / 360f;
            if (t < 1 / 6f) return p + (q - p) * 6 * t;
            if (t < 0.5f) return q;
            if (t < 2 / 3f) return p + (q - p) * (2 / 3f - t) * 6;
            return p;
        }

        /// <summary>The app icon's spider: a bright garden spider that shows up on light and dark taskbars.
        /// grow &gt; 0 gives the slightly bigger dark shape drawn behind it as an edge.</summary>
        public static Theme ForIcon(float legWidth, float grow, bool detailed)
        {
            if (grow > 0)
                return new Theme("Icon edge", Mark.Plain, "#1E1208", "#1E1208", "#1E1208", "#1E1208", "#1E1208", "#1E1208", "#1E1208",
                    12.5f + grow, 10.5f + grow, 7.4f + grow, 6.4f + grow, 1f, legWidth + grow * 2, false, 0);
            return new Theme("Icon", detailed ? Mark.Cross : Mark.Plain, "#94602C", "#C98F4C", "#D0832B", "#F3BC62", "#FFF6E0", "#BE7A33", detailed ? "#F0C47E" : "#BE7A33",
                12.5f, 10.5f, 7.4f, 6.4f, 1f, legWidth, false, detailed ? 0.2f : 0);
        }
    }
}
