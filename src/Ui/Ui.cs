using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace PCEngine
{
    static class Ui
    {
        public static Brush Brush(string key) => Skin.Brush(key);
        public static Brush Of(Look l) => Brush(l switch { Look.Number or Look.Flag => "DNumber", Look.Real => "DReal", Look.Text => "DText", Look.Pointer or Look.Object => "DPointer", Look.Code => "DCode", Look.Class => "Text", _ => "DEmpty" });
        /// <summary>The font that comes with PCEngine.</summary>
        public static readonly FontFamily Own = new(new Uri("pack://application:,,,/PCEngine;component/Fonts/"), "./#Inter, Segoe UI"); static FontFamily font = Own;
        /// <summary>The font of everything that isn't code.</summary>
        public static FontFamily Font
        {
            get => font; set
            {
                font = value;
                Face = Of(FontWeights.Normal);
                Bold = Of(FontWeights.SemiBold);
            }
        }
        static Typeface Of(FontWeight w) => new(font, FontStyles.Normal, w, FontStretches.Normal);
        public static Typeface Face { get; private set; } = Of(FontWeights.Normal); public static Typeface Bold { get; private set; } = Of(FontWeights.SemiBold);
        public static readonly Typeface Mono = new("Cascadia Mono, Consolas");
        public static FormattedText Words(Visual v, string s, double size, Brush b, Typeface f = null, double max = 0)
        {
            var t = new FormattedText(s ?? "", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, f ?? Face, size, b, VisualTreeHelper.GetDpi(v).PixelsPerDip) { Trimming = TextTrimming.CharacterEllipsis, MaxLineCount = 1 };
            if (max > 0)
                t.MaxTextWidth = max;
            return t;
        }
        public static MenuItem Item(string text, Action a, bool on = true)
        {
            var m = new MenuItem { Header = text, IsEnabled = on };
            m.Click += (s, e) => a();
            return m;
        }
        /// <summary>Whoever only wants to read a menu sets this: it is made and kept here, but not opened.</summary>
        internal static bool OnlyMade;
        internal static ContextMenu Made;
        /// <summary>Opens a menu for a row the user right-clicked or asked for with the keyboard.</summary>
        public static void Menu(FrameworkElement at, IEnumerable<Control> items)
        {
            var m = new ContextMenu { PlacementTarget = at };
            foreach (var i in items)
                m.Items.Add(i);
            Made = m;
            m.IsOpen = !OnlyMade;
        }
    }

    /// <summary>A text box over a live value: shows it as it changes, holds still while you type, writes on Enter, lets go on Esc.</summary>
    public class LiveBox : TextBox
    {
        public static readonly DependencyProperty LiveProperty = DependencyProperty.Register(nameof(Live), typeof(string), typeof(LiveBox), new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (d, e) => { var b = (LiveBox)d; if (!b.typing) b.Text = (string)e.NewValue ?? ""; }) { DefaultUpdateSourceTrigger = System.Windows.Data.UpdateSourceTrigger.Explicit });
        public string Live
        {
            get => (string)GetValue(LiveProperty); set => SetValue(LiveProperty, value);
        }
        /// <summary>Clicking elsewhere saves (names) instead of dropping what was typed (values).</summary>
        public bool SaveOnLeave
        {
            get; set;
        }
        bool typing; string was; protected override void OnMouseEnter(MouseEventArgs e)
        {
            base.OnMouseEnter(e);
            if (ExtentWidth > ViewportWidth + 1)
                ToolTip = Text;
            else
                ClearValue(ToolTipProperty);
        } // the whole text when the box is too narrow for it
        protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
        {
            base.OnGotKeyboardFocus(e);
            if (IsReadOnly)
                return;
            typing = true;
            was = Text;
            Dispatcher.BeginInvoke(SelectAll);
        }
        protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
        {
            base.OnLostKeyboardFocus(e);
            if (typing && SaveOnLeave && Text != was)
                Commit();
            typing = false;
            Text = Live ?? "";
        }
        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            if (e.Key == Key.Enter && !IsReadOnly)
            {
                Commit();
                Leave();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape && typing)
            {
                Text = was;
                Leave();
                e.Handled = true;
            }
            base.OnPreviewKeyDown(e);
        }
        void Commit()
        {
            typing = false;
            SetCurrentValue(LiveProperty, Text);
            GetBindingExpression(LiveProperty)?.UpdateSource();
        }
        void Leave()
        {
            typing = false;
            Text = Live ?? "";
            Keyboard.ClearFocus();
        }
    }

    /// <summary>The last seconds of a value as a line.</summary>
    public class Spark : FrameworkElement
    {
        public static readonly DependencyProperty DataProperty = DependencyProperty.Register(nameof(Data), typeof(List<double>), typeof(Spark), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
        public static readonly DependencyProperty ToneProperty = DependencyProperty.Register(nameof(Tone), typeof(Brush), typeof(Spark), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
        public List<double> Data
        {
            get => (List<double>)GetValue(DataProperty); set => SetValue(DataProperty, value);
        }
        public Brush Tone
        {
            get => (Brush)GetValue(ToneProperty); set => SetValue(ToneProperty, value);
        }
        public Spark()
        {
            DataContextChanged += (s, e) => { if (e.OldValue is Kept a) a.PropertyChanged -= Moved; if (e.NewValue is Kept b) b.PropertyChanged += Moved; };
            Unloaded += (s, e) => { if (DataContext is Kept k) k.PropertyChanged -= Moved; };
            Loaded += (s, e) => { if (DataContext is Kept k) { k.PropertyChanged -= Moved; k.PropertyChanged += Moved; } };
        }
        void Moved(object s, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == "History")
                InvalidateVisual();
        }
        protected override void OnRender(DrawingContext d)
        {
            var h = Data;
            if (h == null || h.Count < 2 || ActualWidth < 4)
                return;
            double lo = h.Min(), hi = h.Max(), w = ActualWidth, y = ActualHeight - 2;
            if (hi == lo)
            {
                lo -= 1;
                hi += 1;
            }
            var g = new StreamGeometry();
            using (var c = g.Open())
                for (int i = 0; i < h.Count; i++)
                {
                    var q = new Point(w * i / (h.Count - 1), 1 + y - (h[i] - lo) / (hi - lo) * y);
                    if (i == 0)
                        c.BeginFigure(q, false, false);
                    else
                        c.LineTo(q, true, true);
                }
            g.Freeze();
            d.DrawGeometry(null, new Pen(Tone ?? Ui.Brush("DNumber"), 1.3), g);
        }
    }
}
