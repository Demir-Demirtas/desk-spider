using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace DeskSpider
{
    internal enum Mark { Chevrons, RedSpots, WhiteSpots, Stripes, Cross, Plain }

    /// <summary>A real spider species: colours, body proportions and markings.</summary>
    internal sealed class Theme
    {
        public readonly string Name;
        public readonly Mark Mark;
        public readonly Color Carapace, CarapaceLight, Abdomen, AbdomenLight, MarkColor, Leg, LegBand, Eye;
        public readonly float AbdW, AbdH, CephW, CephH, LegScale, LegWidth, Gloss;
        public readonly bool Hairy, BigEyes;

        public readonly SolidBrush MarkBrush, LegBandBrush, EyeBrush, ChelBrush;
        public readonly Pen MarkPen, StripePen, LegPen, FuzzPen;

        Theme(string name, Mark mark, string carapace, string carapaceLight, string abdomen, string abdomenLight,
              string markColor, string leg, string legBand, float abdW, float abdH, float cephW, float cephH,
              float legScale, float legWidth, bool hairy, float gloss, bool bigEyes = false)
        {
            Name = name; Mark = mark;
            Carapace = Hex(carapace); CarapaceLight = Hex(carapaceLight);
            Abdomen = Hex(abdomen); AbdomenLight = Hex(abdomenLight);
            MarkColor = Hex(markColor); Leg = Hex(leg); LegBand = Hex(legBand);
            Eye = Color.FromArgb(255, 10, 8, 10);
            AbdW = abdW; AbdH = abdH; CephW = cephW; CephH = cephH;
            LegScale = legScale; LegWidth = legWidth; Hairy = hairy; Gloss = gloss; BigEyes = bigEyes;

            MarkBrush = new SolidBrush(MarkColor);
            LegBandBrush = new SolidBrush(LegBand);
            EyeBrush = new SolidBrush(Eye);
            ChelBrush = new SolidBrush(Darken(Carapace, 0.7f));
            MarkPen = new Pen(MarkColor, 1.3f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            StripePen = new Pen(Color.FromArgb(150, Darken(Carapace, 0.45f)), 1.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            LegPen = new Pen(Leg, 1f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            FuzzPen = new Pen(Color.FromArgb(70, Lighten(Leg, 1.35f)), 1f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        }

        static Color Hex(string s) => ColorTranslator.FromHtml(s);
        public static Color Darken(Color c, float f) => Color.FromArgb(c.A, (int)(c.R * f), (int)(c.G * f), (int)(c.B * f));
        public static Color Lighten(Color c, float f) =>
            Color.FromArgb(c.A, Math.Min(255, (int)(c.R * f + 8)), Math.Min(255, (int)(c.G * f + 8)), Math.Min(255, (int)(c.B * f + 8)));

        public static readonly Theme[] All =
        {
            //          name             mark             carapace   carapaceLt  abdomen    abdomenLt  mark       leg        legBand    abdW abdH cephW cephH legs  legW  hairy  gloss
            new Theme("House spider",  Mark.Chevrons,   "#6E5845", "#9A8068",  "#5A4736", "#85705A", "#A08A70", "#5F4B3A", "#3B2E24", 11f, 8.0f, 7.5f, 6.2f, 1.00f, 1.6f, true,  0.15f),
            new Theme("Black widow",   Mark.RedSpots,   "#121014", "#3A3640",  "#0C0A0E", "#4A4652", "#C8102E", "#151317", "#0A090B", 12f, 10.5f, 6.5f, 5.4f, 1.12f, 1.35f, false, 0.65f),
            new Theme("Jumping spider", Mark.WhiteSpots, "#1D1B1C", "#3E3A3B",  "#262223", "#4D4746", "#ECE6DC", "#2A2626", "#8E867C", 8.5f, 7f, 8.0f, 7.0f, 0.72f, 2.1f, true,  0.25f, true),
            new Theme("Wolf spider",   Mark.Stripes,    "#5C4731", "#8D7353",  "#4F3D2A", "#7E6648", "#2C2218", "#56432F", "#2F2418", 11f, 7.6f, 8.0f, 6.4f, 0.95f, 1.9f, true,  0.12f),
            new Theme("Garden spider", Mark.Cross,      "#7A5634", "#A57A50",  "#9A6430", "#C68C52", "#F2EBDD", "#7B5532", "#C9A274", 12.5f, 10.5f, 6.8f, 5.8f, 1.05f, 1.55f, true, 0.2f),
            new Theme("Tarantula",     Mark.Plain,      "#2A211C", "#4C3E34",  "#33261F", "#5A463A", "#B5703A", "#2B221D", "#C27A3C", 12f, 10f, 9.0f, 7.6f, 0.92f, 2.7f, true,  0.08f),
        };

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

        public static Theme Get(string name)
        {
            foreach (var t in All)
                if (string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase)) return t;
            return All[0];
        }
    }
}
