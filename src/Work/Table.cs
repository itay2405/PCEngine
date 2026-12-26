using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;

namespace PCEngine
{
    /// <summary>A sortable, filterable list of rows. Handles a quarter of a million rows: only what is on screen exists as controls.</summary>
    public class Table<T> : DockPanel where T : class
    {
        public sealed class Col
        {
            public string Head; public string Path; public double Width; public string Tone; public bool Mono, Right, Icon; /// <summary>Goes out of sight first when there is little room.</summary>
            public bool Extra; public Func<T, IComparable> Key;
        }
        public readonly ListView List = new(); public readonly TextBox Filter = new(); public readonly TextBlock Count = new(); public readonly StackPanel Tools = new() { Orientation = Orientation.Horizontal }; readonly TextBlock empty = new();
        readonly Col[] cols; readonly Func<T, string> words; List<T> all = new(); Col by; bool down; int turn; public string Empty
        {
            set => empty.Text = value;
        }
        public event Action<T> Open, Picked; public Func<T, IEnumerable<Control>> Menu; readonly string noun; /// <summary>How narrow the wide column may get before the others are pushed out of sight.</summary>
        public double Least = 90;
        static object Res(string k) => Application.Current.FindResource(k);

        public Table(string noun, string hint, Func<T, string> words, params Col[] cols)
        {
            this.cols = cols;
            this.words = words;
            this.noun = noun;
            var top = new DockPanel { Margin = new Thickness(6, 5, 6, 3) };
            SetDock(top, Dock.Top);
            DockPanel.SetDock(Tools, Dock.Right);
            top.Children.Add(Tools);
            Count.Foreground = Ui.Brush("Faint");
            Count.FontSize = 11;
            Count.VerticalAlignment = VerticalAlignment.Center;
            Count.Margin = new Thickness(8, 0, 2, 0);
            DockPanel.SetDock(Count, Dock.Right);
            top.Children.Add(Count);
            Filter.Style = (Style)Res("FilterBox");
            Filter.Tag = hint;
            System.Windows.Automation.AutomationProperties.SetName(Filter, hint);
            top.Children.Add(Filter);
            Children.Add(top);
            var g = new GridView { ColumnHeaderContainerStyle = (Style)Res("TableHead"), AllowsColumnReorder = true };
            foreach (var c in cols)
            {
                var t = new FrameworkElementFactory(typeof(TextBlock));
                t.SetBinding(TextBlock.TextProperty, new Binding(c.Path) { Mode = BindingMode.OneWay });
                t.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
                if (c.Mono)
                    t.SetValue(TextBlock.FontFamilyProperty, Res("MonoFont"));
                if (c.Icon)
                {
                    t.SetValue(TextBlock.FontFamilyProperty, Res("Icons"));
                    t.SetValue(TextBlock.FontSizeProperty, 10.0);
                }
                if (c.Right)
                    t.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Right);
                if (c.Tone?.StartsWith('.') == true)
                    t.SetBinding(TextBlock.ForegroundProperty, new Binding(c.Tone[1..]) { Mode = BindingMode.OneWay });
                else if (c.Tone != null)
                    t.SetResourceReference(TextBlock.ForegroundProperty, c.Tone);
                g.Columns.Add(new GridViewColumn { Header = c.Head, Width = c.Width, CellTemplate = new DataTemplate { VisualTree = t } });
            }
            List.Style = (Style)Res("TableStyle");
            List.View = g;
            System.Windows.Automation.AutomationProperties.SetName(List, noun);
            empty.Style = (Style)Res("Sub");
            empty.Margin = new Thickness(12, 30, 12, 0);
            empty.IsHitTestVisible = false;
            empty.VerticalAlignment = VerticalAlignment.Top;
            var over = new Grid();
            over.Children.Add(List);
            over.Children.Add(empty);
            Children.Add(over);
            Filter.TextChanged += (s, e) => Update();
            List.SelectionChanged += (s, e) => { if (List.SelectedItem is T x && List.IsKeyboardFocusWithin) Picked?.Invoke(x); };
            List.MouseDoubleClick += (s, e) => { if (RowOf(e.OriginalSource) is { } x) Open?.Invoke(x); };
            List.KeyDown += (s, e) => { if (e.Key == Key.Enter && List.SelectedItem is T x) { Open?.Invoke(x); e.Handled = true; } else if (e.Key == Key.Apps && List.SelectedItem is T y) ShowMenu(y); };
            List.MouseRightButtonUp += (s, e) => { if (RowOf(e.OriginalSource) is { } x) { ShowMenu(x); e.Handled = true; } };
            List.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler((s, e) => { if (e.OriginalSource is GridViewColumnHeader { Column: { } gc }) { var c = cols[g.Columns.IndexOf(gc) is var i && Array.FindIndex(cols, q => (string)gc.Header == q.Head || ((string)gc.Header).StartsWith(q.Head + " ")) is var k && k >= 0 ? k : i]; down = by == c && !down; by = c; foreach (var (gx, n) in g.Columns.Select((gx, n) => (gx, n))) gx.Header = cols.First(q => ((string)gx.Header).Split(" \u2191")[0].Split(" \u2193")[0] == q.Head).Head; gc.Header = c.Head + (down ? " \u2193" : " \u2191"); Update(); } }));
            Filter.PreviewKeyDown += (s, e) => { if (e.Key == Key.Down && List.Items.Count > 0) { List.SelectedIndex = Math.Max(0, List.SelectedIndex); (List.ItemContainerGenerator.ContainerFromIndex(List.SelectedIndex) as UIElement)?.Focus(); e.Handled = true; } else if (e.Key == Key.Escape && Filter.Text != "") { Filter.Text = ""; e.Handled = true; } else if (e.Key == Key.Enter && List.Items.Count > 0) { Open?.Invoke((T)(List.SelectedItem ?? List.Items[0])); e.Handled = true; } };
            List.SizeChanged += (s, e) => Stretch(g);
        }
        void Stretch(GridView g)
        {
            double w = List.ActualWidth - 14;
            int wide = Array.FindIndex(cols, c => c.Width == 0);
            if (wide < 0 || w < 50)
                return;
            GridViewColumn Of(Col c) => g.Columns.First(x => ((string)x.Header).StartsWith(c.Head));
            double Wide(GridViewColumn x) => double.IsNaN(x.Width) ? x.ActualWidth : x.Width;
            foreach (var c in cols.Where(c => c.Extra && c.Width > 0))
                if (Of(c).Width == 0)
                    Of(c).Width = c.Width;
            foreach (var c in cols.Reverse().Where(c => c.Extra && c.Width > 0))
                if (w - g.Columns.Where(x => x != Of(cols[wide])).Sum(Wide) < Least)
                    Of(c).Width = 0;
            g.Columns.First(x => ((string)x.Header).StartsWith(cols[wide].Head)).Width = Math.Max(Least, w - g.Columns.Where(x => !((string)x.Header).StartsWith(cols[wide].Head)).Sum(Wide));
        }
        void ShowMenu(T x)
        {
            if (!List.SelectedItems.Contains(x))
                List.SelectedItem = x;
            if (Menu?.Invoke(x) is { } m)
                Ui.Menu(List, m);
        }
        static T RowOf(object s)
        {
            for (var d = s as DependencyObject; d != null; d = d is Visual ? VisualTreeHelper.GetParent(d) : null)
                if (d is ListViewItem { DataContext: T t })
                    return t;
            return null;
        }
        /// <summary>Where the marked row is, for a question next to it.</summary>
        public Rect RowRect()
        {
            if (List.SelectedItem != null && List.ItemContainerGenerator.ContainerFromItem(List.SelectedItem) is FrameworkElement r)
                return new Rect(r.TranslatePoint(new Point(4, 0), List), new Size(List.ActualWidth, r.ActualHeight));
            return new Rect(4, 20, 200, 20);
        }
        public IReadOnlyList<T> All => all; public T Selected => List.SelectedItem as T; public IEnumerable<T> Marked => List.SelectedItems.Cast<T>();

        public void Set(List<T> rows)
        {
            all = rows;
            Update();
        }
        async void Update()
        {
            int mine = ++turn;
            var f = Filter.Text.Trim();
            var rows = all;
            var key = by?.Key;
            bool d = down;
            if (rows.Count > 5000 && f != "")
            {
                await Task.Delay(120);
                if (mine != turn)
                    return;
            }
            List<T> Pick()
            {
                IEnumerable<T> q = rows;
                if (f != "")
                {
                    var parts = f.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    q = q.Where(x => { var t = words(x); foreach (var p in parts) if (t.IndexOf(p, StringComparison.OrdinalIgnoreCase) < 0) return false; return true; });
                }
                if (key != null)
                    q = d ? q.OrderByDescending(key) : q.OrderBy(key);
                return q as List<T> ?? q.ToList();
            }
            var shown = rows.Count > 5000 ? await Task.Run(Pick) : Pick();
            if (mine != turn)
                return;
            var was = List.SelectedItem;
            List.ItemsSource = shown;
            if (was != null && shown.Contains((T)was))
                List.SelectedItem = was;
            Count.Text = shown.Count == rows.Count ? rows.Count.ToString("N0") : $"{shown.Count:N0} of {rows.Count:N0}";
            empty.Visibility = shown.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (f != "" && rows.Count > 0)
                empty.Tag ??= empty.Text;
            if (shown.Count == 0 && f != "" && rows.Count > 0)
                empty.Text = $"No {noun} match \"{f}\".";
            else if (empty.Tag is string t0)
            {
                empty.Text = t0;
                empty.Tag = null;
            }
        }
    }
}
