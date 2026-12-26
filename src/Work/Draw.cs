using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace PCEngine
{
    /// <summary>Draws fixed-width text straight from glyphs. A code view redraws thousands of words a second; WPF's ordinary text is many times too slow for that.</summary>
    public static class Glyphs
    {
        static GlyphTypeface face = Face(FontWeights.Normal), bold = Face(FontWeights.Bold);
        static GlyphTypeface Face(FontWeight w)
        {
            foreach (var n in Skin.Mono.Split(',', StringSplitOptions.TrimEntries).Append("Courier New"))
                if (new Typeface(new FontFamily(n), FontStyles.Normal, w, FontStretches.Normal).TryGetGlyphTypeface(out var g) && g.FamilyNames.Values.Contains(n))
                    return g;
            new Typeface("Courier New").TryGetGlyphTypeface(out var any);
            return any;
        }
        public static double Size { get; private set; } = 12.5; public static double Row { get; private set; } = 19;
        public static double Width
        {
            get; private set;
        }
        static double baseline; static Glyphs() => Fit();
        /// <summary>Takes the font and size the user chose.</summary>
        public static void Fit()
        {
            face = Face(FontWeights.Normal);
            bold = Face(FontWeights.Bold);
            back = null;
            Size = Skin.CodeSize;
            Row = Math.Round(Size * 1.36) + 2 + (Skin.Row > 20 ? 4 : 0);
            Width = face.AdvanceWidths[face.CharacterToGlyphMap['0']] * Size;
            baseline = Math.Round((Row - face.Height * Size) / 2 + face.Baseline * Size);
        }

        static Dictionary<ushort, char> back; /// <summary>The text of a run drawn here, which only keeps its glyphs.</summary>
        public static string Back(GlyphRun r)
        {
            if (back == null)
            {
                var b = new Dictionary<ushort, char>();
                foreach (var (c, g) in face.CharacterToGlyphMap.Select(x => (x.Key, x.Value)).OrderBy(x => x.Key))
                    if (c < 0x10000)
                        b.TryAdd(g, (char)c);
                back = b;
            }
            return new string(r.GlyphIndices.Select(g => back.GetValueOrDefault(g, '?')).ToArray());
        }
        /// <summary>Text with its row's top at y. Returns where the next character goes.</summary>
        public static double Draw(DrawingContext d, string s, double x, double y, Brush b, float dpi, bool heavy = false, double max = double.PositiveInfinity)
        {
            if (string.IsNullOrEmpty(s))
                return x;
            int n = s.Length;
            if (x + n * Width > max)
                n = Math.Max(0, (int)((max - x) / Width));
            if (n == 0)
                return x;
            var f = heavy ? bold : face;
            var glyphs = new ushort[n];
            var w = new double[n];
            bool cut = n < s.Length;
            for (int i = 0; i < n; i++)
            {
                char c = cut && i == n - 1 ? '\u2026' : s[i];
                if (!f.CharacterToGlyphMap.TryGetValue(c < ' ' ? '\u00B7' : c, out glyphs[i]))
                    glyphs[i] = f.CharacterToGlyphMap['.'];
                w[i] = Width;
            }
            d.DrawGlyphRun(b, new GlyphRun(f, 0, false, Size, dpi, glyphs, new Point(x, y + baseline), w, null, null, null, null, null, null));
            return x + n * Width;
        }
    }

    /// <summary>A view drawn by hand: rows of fixed-width text with a scroll bar beside it, the shared cursor, and a menu.</summary>
    public abstract class Canvas2 : FrameworkElement
    {
        protected float Dpi => (float)VisualTreeHelper.GetDpi(this).PixelsPerDip; protected int Rows => Math.Max(1, (int)(ActualHeight / Glyphs.Row)); protected static Session S => MainWindow.Now.Session;
        protected static Brush B(string k) => Skin.Flat(k); protected static Brush Pick => B("Pick"); protected static Brush PickLine => B("PickLine"); protected static Brush HoverRow => B("RowHover");
        protected Canvas2()
        {
            Focusable = true;
            ClipToBounds = true;
            FocusVisualStyle = null;
            SnapsToDevicePixels = true;
            SizeChanged += (s, e) => InvalidateVisual();
            Loaded += (s, e) => { Skin.Changed -= InvalidateVisual; Skin.Changed += InvalidateVisual; };
            Unloaded += (s, e) => Skin.Changed -= InvalidateVisual;
        }
        protected override void OnGotKeyboardFocus(System.Windows.Input.KeyboardFocusChangedEventArgs e)
        {
            base.OnGotKeyboardFocus(e);
            InvalidateVisual();
        }
        protected override void OnLostKeyboardFocus(System.Windows.Input.KeyboardFocusChangedEventArgs e)
        {
            base.OnLostKeyboardFocus(e);
            InvalidateVisual();
        }
        protected void Back(DrawingContext d) => d.DrawRectangle(B("Bg"), null, new Rect(0, 0, ActualWidth, ActualHeight));
    }
}
