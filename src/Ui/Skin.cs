using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace PCEngine
{
    /// <summary>A theme: its few real colours. Everything between them (lines, hovers, quiet text) is mixed from these.</summary>
    public sealed record Theme(string Name, string Bg, string Text, string Accent, string DNumber, string DReal, string DText, string DPointer, string DCode, string Warn, string Bad)
    {
        public Dictionary<string, string> Exact; /* drawn by hand instead of mixed */
        public string this[string k] => k switch { "Bg" => Bg, "Text" => Text, "Accent" => Accent, "DNumber" => DNumber, "DReal" => DReal, "DText" => DText, "DPointer" => DPointer, "DCode" => DCode, "Warn" => Warn, "Bad" => Bad, _ => null };
    }

    /// <summary>The colours and sizes in use. Changing them repaints the open window at once.</summary>
    public static class Skin
    {
        /// <summary>The colours a user can change one by one, with what they are for.</summary>
        public static readonly (string key, string name)[] Seeds = { ("Bg", "Background"), ("Text", "Text"), ("Accent", "Accent"), ("DNumber", "Whole numbers"), ("DReal", "Decimals, registers"), ("DText", "Texts"), ("DPointer", "Pointers, keywords"), ("DCode", "Functions"), ("Warn", "Warnings"), ("Bad", "Errors") };
        // Nord, Dracula, Gruvbox, Solarized, Catppuccin and One Dark are open palettes (MIT) known from every editor
        public static readonly Theme[] Themes =
        {
            new("Crimson", "#0B0809", "#F4F0F1", "#B1173B", "#8AB4E8", "#7CCFC0", "#D9B36C", "#E8627A", "#B79AE0", "#C9A86A", "#FF4D5E") { Exact = new() { ["Sidebar"] = "#100B0D", ["Surface"] = "#140E11", ["Surface2"] = "#1E1418", ["Hover"] = "#28191F", ["Line"] = "#261A1F", ["Muted"] = "#ADA3A7", ["Faint"] = "#8C7F84", ["Good"] = "#EDE6E8", ["Raised"] = "#1D1317", ["Edge"] = "#45303A", ["DEmpty"] = "#75686D", ["AccentText"] = "#E8627A", ["AccentHover"] = "#C9213F", ["AccentSoft"] = "#2A0D16", ["AccentEdge"] = "#5C1B30", ["Selected"] = "#3A2229" } },
            new("Graphite", "#101113", "#ECEDEE", "#4C7DFF", "#8AB4F8", "#7FD1B9", "#E0B46C", "#F28B9B", "#BBA0F0", "#E0B25C", "#FF6B6B"), new("Midnight", "#0A0F1C", "#E6ECF8", "#6C5CE7", "#82B1FF", "#64D8CB", "#FFCB7D", "#FF7FA5", "#B99CFF", "#F2C063", "#FF6B81"),
            new("Nord", "#2E3440", "#ECEFF4", "#5E81AC", "#B48EAD", "#8FBCBB", "#A3BE8C", "#81A1C1", "#88C0D0", "#EBCB8B", "#E08A92"), new("Dracula", "#282A36", "#F8F8F2", "#BD93F9", "#BD93F9", "#8BE9FD", "#F1FA8C", "#FF79C6", "#50FA7B", "#FFB86C", "#FF6E6E"),
            new("Gruvbox", "#282828", "#EBDBB2", "#D65D0E", "#D3869B", "#8EC07C", "#B8BB26", "#FB7C6B", "#FABD2F", "#FE8019", "#FF6A5A"), new("Catppuccin", "#1E1E2E", "#CDD6F4", "#CBA6F7", "#FAB387", "#94E2D5", "#A6E3A1", "#F38BA8", "#89B4FA", "#F9E2AF", "#F38BA8"),
            new("One Dark", "#21252B", "#D7DAE0", "#4D8FE0", "#D19A66", "#56B6C2", "#98C379", "#E77E88", "#61AFEF", "#E5C07B", "#F0717B"), new("Contrast", "#000000", "#FFFFFF", "#FFD400", "#7FD4FF", "#5CFFD1", "#FFE680", "#FF9EB5", "#D9B8FF", "#FFD400", "#FF7070"),
            new("Paper", "#FBFAF8", "#1F1D1B", "#B1173B", "#1F5FBF", "#0B7A6B", "#8A5A00", "#B1173B", "#6B3FB0", "#8A5A00", "#C1121F"), new("Solarized", "#FDF6E3", "#33474E", "#268BD2", "#1F6FB0", "#1E7A73", "#8A6A00", "#C4306F", "#5C62B5", "#A34A12", "#C62F2C")
        };
        static readonly Dictionary<string, SolidColorBrush> live = new(), flat = new(); static Dictionary<string, Color> now = Mix(Themes[0], null);
        /// <summary>Colours or sizes changed: views drawn by hand and highlighted text take the new ones.</summary>
        public static event Action Changed;
        public static ScaleTransform Scale { get; } = new(1, 1); public static bool Light
        {
            get; private set;
        }
        public static string Mono { get; private set; } = "Cascadia Mono, Consolas"; public static double CodeSize { get; private set; } = 12.5; public static double Row { get; private set; } = 20;
        public static Theme Chosen => Themes.FirstOrDefault(t => t.Name == Prefs.Now.Theme) ?? Themes[0];

        public static Color Parse(string s)
        {
            try
            {
                return s != null && s.Trim().TrimStart('#').Length == 6 ? (Color)ColorConverter.ConvertFromString("#" + s.Trim().TrimStart('#')) : default;
            }
            catch (FormatException) { return default; }
        }
        public static string Hex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}"; public static Color Of(string key) => now.GetValueOrDefault(key);
        static Color Blend(Color a, Color b, double t) => Color.FromRgb((byte)Math.Round(a.R + (b.R - a.R) * t), (byte)Math.Round(a.G + (b.G - a.G) * t), (byte)Math.Round(a.B + (b.B - a.B) * t)); static Color Veil(Color c, int a) => Color.FromArgb((byte)a, c.R, c.G, c.B);
        static double Shine(Color c)
        {
            double F(byte b)
            {
                var v = b / 255.0;
                return v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
            }
            return 0.2126 * F(c.R) + 0.7152 * F(c.G) + 0.0722 * F(c.B);
        }
        /// <summary>How well one colour reads on another, by the web's rule: 4.5 is enough for small text.</summary>
        public static double Contrast(Color a, Color b)
        {
            double x = Shine(a), y = Shine(b);
            return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
        }
        /// <summary>The colour, moved toward the text colour (or to black or white) only as far as it takes to be readable.</summary>
        static Color Clear(Color c, Color on, double need)
        {
            var far = Contrast(Colors.White, on) > Contrast(Colors.Black, on) ? Colors.White : Colors.Black;
            for (double t = 0; t < 1; t += 0.04)
                if (Blend(c, far, t) is var x && Contrast(x, on) >= need)
                    return x;
            return far;
        }

        public static Dictionary<string, Color> Mix(Theme t, IReadOnlyDictionary<string, string> own)
        {
            Color Seed(string k) => own != null && own.TryGetValue(k, out var s) && Parse(s) is { A: 255 } c ? c : Parse(t[k]);
            bool Own(string k) => own != null && own.TryGetValue(k, out var s) && Parse(s).A == 255 && Parse(s) != Parse(t[k]);
            Color bg = Seed("Bg"), text = Clear(Seed("Text"), bg, 7), accent = Seed("Accent");
            Color M(double x) => Blend(bg, text, x);
            var o = new Dictionary<string, Color> { ["Bg"] = bg, ["Text"] = text, ["Accent"] = accent, ["Sidebar"] = M(.03), ["Surface"] = M(.05), ["Surface2"] = M(.09), ["Hover"] = M(.14), ["Line"] = M(.13), ["Raised"] = M(.08), ["Edge"] = M(.25), ["Good"] = M(.95), ["AccentHover"] = Blend(accent, text, .14), ["AccentSoft"] = Blend(bg, accent, .17), ["AccentEdge"] = Blend(bg, accent, .45), ["Selected"] = Blend(M(.13), accent, .2) };
            var on = o["Surface2"];
            o["Muted"] = Clear(M(.7), on, 5.5);
            o["Faint"] = Clear(M(.52), o["Surface"], 4.5);
            o["DEmpty"] = Clear(M(.4), bg, 3.4);
            foreach (var k in new[] { "DNumber", "DReal", "DText", "DPointer", "DCode", "Warn", "Bad" })
                o[k] = Clear(Seed(k), o["Surface"], 4.5);
            if (t.Exact != null && !Own("Bg") && !Own("Text"))
                foreach (var (k, v) in t.Exact)
                    if (!Own("Accent") || !(k.StartsWith("Accent") || k == "Selected"))
                        o[k] = Parse(v);
            // what can be pressed or typed into has to stand out from what it lies on: an edge of 3 to 1 is the web's rule for controls
            var side = o["Sidebar"];
            o["Line"] = Clear(o["Line"], side, 1.42);
            o["Edge"] = Clear(o["Edge"], side, 2);
            o["Rim"] = Clear(o["Edge"], o["Raised"], 3);
            o["Face"] = Clear(o["Surface2"], side, Shine(bg) > .3 ? 1.1 : 1.3);
            o["Hover"] = Clear(o["Hover"], o["Face"], 1.2);
            o["Muted"] = Clear(o["Muted"], o["Face"], 4.7);
            var said = o.GetValueOrDefault("AccentText");
            accent = o["Accent"];
            bool light = Shine(bg) > .3;
            o["AccentGradient"] = accent;
            o["OnAccent"] = Contrast(Colors.White, accent) >= 3.6 ? Colors.White : Blend(Colors.Black, accent, .08);
            o["AccentText"] = said.A == 255 ? said : Clear(accent, o["Surface"], 4.5);
            foreach (var (k, a) in new[] { ("RowHover", light ? 0x0D : 0x0A), ("Over", light ? 0x16 : 0x1C), ("Over2", 0x33), ("Picked", light ? 0x1C : 0x24), ("PickLine", 0x1C), ("Same", 0x33) })
                o[k] = Veil(light ? text : Colors.White, a);
            foreach (var (k, a) in new[] { ("Pick", 0x48), ("Hot", 0x5C), ("Warm", 0x2E) })
                o[k] = Veil(accent, a);
            o["Mark"] = Veil(o["Warn"], 0x38);
            o["Shade"] = Veil(light ? Colors.Black : bg, light ? 0x40 : 0x80);
            o["Cover"] = Veil(bg, 0xE6);
            return o;
        }

        /// <summary>A brush for an element made in code. It changes its colour with the theme.</summary>
        public static Brush Brush(string key)
        {
            if (!now.TryGetValue(key, out var c))
                return null;
            if (Application.Current?.Dispatcher.CheckAccess() != true)
                return Flat(key);
            if (live.TryGetValue(key, out var b) && !b.IsFrozen)
                return b;
            return live[key] = new SolidColorBrush(c);
        }
        /// <summary>Colours that a template froze and that would stay behind when the theme changes. There must be none.</summary>
        internal static IEnumerable<string> Stuck => live.Where(b => b.Value.IsFrozen).Select(b => b.Key);
        /// <summary>The same for drawing by hand, where a fixed one is faster: only good until the next change.</summary>
        public static Brush Flat(string key)
        {
            lock (flat)
            {
                if (flat.TryGetValue(key, out var b))
                    return b;
                b = new SolidColorBrush(now[key]);
                b.Freeze();
                return flat[key] = b;
            }
        }

        /// <summary>A text with @names of colours in it, for the highlighters.</summary>
        public static string Fill(string s)
        {
            foreach (var k in now.Keys.OrderByDescending(k => k.Length))
                s = s.Replace("\"@" + k + "\"", "\"" + Hex(now[k]) + "\"");
            return s;
        }

        /// <summary>Puts the user's choices to work, everywhere.</summary>
        public static void Apply()
        {
            var p = Prefs.Now;
            now = Mix(Chosen, p.Colours);
            Light = Shine(now["Bg"]) > .3;
            lock (flat)
                flat.Clear();
            var r = Application.Current.Resources;
            foreach (var (k, c) in now)
            {
                r[k] = Flat(k);
                if (live.TryGetValue(k, out var b) && !b.IsFrozen)
                    b.Color = c;
            }
            var fonts = Fonts.SystemFontFamilies.Any(f => f.Source == p.Font) ? p.Font + ", Cascadia Mono, Consolas" : "Cascadia Mono, Consolas";
            Mono = fonts;
            CodeSize = p.CodeSize;
            Row = p.Roomy ? 24 : 20;
            Ui.Font = p.UiFont != "" && Fonts.SystemFontFamilies.Any(f => f.Source == p.UiFont) ? new FontFamily(p.UiFont + ", Segoe UI") : Ui.Own;
            r["UiFont"] = Ui.Font;
            r["MonoFont"] = new FontFamily(fonts);
            r["RowHeight"] = Row;
            r["CodeSize"] = p.CodeSize;
            Scale.ScaleX = Scale.ScaleY = p.Scale;
            Glyphs.Fit();
            Changed?.Invoke();
        }
    }
}
