using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit;

namespace PCEngine
{
    /// <summary>PCEngine's window as text, read from what WPF really drew: a picture for whoever can't look, at a hundredth of the size.</summary>
    static class Screen
    {
        public sealed class Bit
        {
            public string T; public Rect At, Seen; public Visual By; public bool Cut;
        }
        static bool Icon(char c) => c is >= '\uE000' and <= '\uF8FF';
        static IEnumerable<Visual> Kids(DependencyObject d)
        {
            for (int i = 0, n = VisualTreeHelper.GetChildrenCount(d); i < n; i++)
                if (VisualTreeHelper.GetChild(d, i) is Visual v)
                    yield return v;
        }
        /// <summary>The window itself and every menu, tooltip and floating panel open over it.</summary>
        public static List<FrameworkElement> Roots(Window w) => PresentationSource.CurrentSources.OfType<HwndSource>().Where(s => !s.IsDisposed && s.RootVisual is FrameworkElement { IsVisible: true }).Select(s => (FrameworkElement)s.RootVisual).OrderBy(r => r == w ? 0 : 1).ToList();

        public static List<Bit> Read(Visual root)
        {
            var o = new List<Bit>();
            void Look(Visual v, Rect seen)
            {
                if (v is UIElement { IsVisible: false } or UIElement { Opacity: < 0.05 })
                    return;
                var to = v == root ? Transform.Identity : v.TransformToAncestor(root);
                if (to == null)
                    return;
                if (v is UIElement u && (u.ClipToBounds || v is ScrollContentPresenter || VisualTreeHelper.GetClip(v) != null))
                {
                    var c = VisualTreeHelper.GetClip(v)?.Bounds ?? new Rect(u.RenderSize);
                    if (u.ClipToBounds || v is ScrollContentPresenter)
                        c.Intersect(new Rect(u.RenderSize));
                    seen.Intersect(c.IsEmpty ? c : to.TransformBounds(c));
                }
                if (seen.IsEmpty)
                    return;
                if (VisualTreeHelper.GetDrawing(v) is { } d)
                    Draw(d, Matrix.Identity, v, to, seen);
                foreach (var k in Kids(v))
                    Look(k, seen);
            }
            void Draw(DrawingGroup g, Matrix m, Visual v, GeneralTransform to, Rect seen)
            {
                if (g.Transform != null)
                    m = g.Transform.Value * m;
                if (g.ClipGeometry != null)
                {
                    var c = g.ClipGeometry.Bounds;
                    c.Transform(m);
                    seen.Intersect(to.TransformBounds(c));
                    if (seen.IsEmpty)
                        return;
                }
                foreach (var x in g.Children)
                    if (x is DrawingGroup q)
                        Draw(q, m, v, to, seen);
                    else if (x is GlyphRunDrawing { GlyphRun: { } r })
                    {
                        var t = r.Characters is { Count: > 0 } ch ? new string(ch.ToArray()) : Glyphs.Back(r);
                        if (string.IsNullOrWhiteSpace(t))
                            continue;
                        var box = r.ComputeAlignmentBox();
                        if (box.IsEmpty)
                            continue;
                        box.Offset(r.BaselineOrigin.X, r.BaselineOrigin.Y);
                        box.Transform(m);
                        box = to.TransformBounds(box);
                        var vis = Rect.Intersect(box, seen);
                        if (vis.IsEmpty || vis.Width < 2 || vis.Height < 4)
                            continue;
                        o.Add(new Bit { T = t, At = box, Seen = vis, By = v, Cut = box.Right > seen.Right + 2 || box.Left < seen.Left - 2 });
                    }
            }
            Look(root, new Rect(((UIElement)root).RenderSize));
            return o;
        }
        internal static T Up<T>(DependencyObject d) where T : DependencyObject
        {
            while (d != null && d is not T)
                d = d is Visual ? VisualTreeHelper.GetParent(d) : null;
            return d as T;
        }
        static string Tip(FrameworkElement e) => (e?.ToolTip as string ?? (e?.ToolTip as ToolTip)?.Content as string ?? System.Windows.Automation.AutomationProperties.GetName(e ?? new FrameworkElement())) is { Length: > 0 } s ? s.Split('\n')[0] : null;
        static bool Explained(DependencyObject d)
        {
            for (; d is Visual; d = VisualTreeHelper.GetParent(d))
                if (d is FrameworkElement { ToolTip: not null })
                    return true;
            return false;
        }
        static string Said(Bit b)
        {
            var t = new string(b.T.Where(c => !Icon(c)).ToArray()).Trim();
            var by = Up<ButtonBase>(b.By);
            if (t == "")
                t = by != null ? $"[{Tip(by) ?? "icon " + ((int)b.T[0]).ToString("X")}]" : "";
            else if (by is ToggleButton { IsChecked: true })
                t = $"({t})";
            return t + (b.Cut ? "\u2702" : "");
        }
        static IEnumerable<string> Rows(List<Bit> l)
        {
            foreach (var row in Lines(l))
            {
                var o = new StringBuilder();
                double end = double.NaN;
                foreach (var b in row)
                {
                    var s = Said(b);
                    if (s == "")
                        continue;
                    if (!double.IsNaN(end))
                        o.Append(b.At.Left - end > 14 ? "  |  " : b.At.Left - end > 2 ? " " : "");
                    o.Append(s);
                    end = b.At.Right;
                }
                if (o.Length > 0)
                    yield return o.ToString();
            }
        }
        static List<List<Bit>> Lines(List<Bit> l)
        {
            var o = new List<List<Bit>>();
            double at = double.NaN;
            foreach (var b in l.OrderBy(b => b.At.Top + b.At.Height / 2))
            {
                double c = b.At.Top + b.At.Height / 2;
                if (double.IsNaN(at) || c - at > 6)
                {
                    o.Add(new());
                    at = c;
                }
                o[^1].Add(b);
            }
            foreach (var r in o)
                r.Sort((a, b) => a.At.Left.CompareTo(b.At.Left));
            return o;
        }
        static string Box(Rect r) => $"{r.Width:0}x{r.Height:0} at {r.X:0},{r.Y:0}";

        public static string Look(MainWindow w, string only)
        {
            w.UpdateLayout();
            var o = new StringBuilder();
            foreach (var root in Roots(w))
            {
                var l = Read(root);
                if (root == w)
                    o.Append($"Window {w.ActualWidth:0}x{w.ActualHeight:0}, layout {w.Mode ?? "none"}\n");
                else if (only == null && l.Count > 0)
                    o.Append($"\n== open over it, {root.ActualWidth:0}x{root.ActualHeight:0}\n");
                var pages = l.GroupBy(b => Up<PageBase>(b.By)).ToList();
                foreach (var g in pages.OrderBy(g => g.Key == null ? 0 : 1))
                {
                    var id = g.Key == null ? null : w.IdOf(g.Key);
                    if (only != null && id != only || root == w && g.Key is not (null or HomePage) && w.Home.IsVisible)
                        continue; /* the start page covers the panels */
                    if (g.Key != null)
                        o.Append($"\n== {id} {Box(g.Key.TransformToAncestor(root).TransformBounds(new Rect(g.Key.RenderSize)))}\n");
                    int n = 0;
                    foreach (var r in Rows(g.ToList()))
                    {
                        if (++n > 90)
                        {
                            o.Append("\u2026\n");
                            break;
                        }
                        o.Append(r).Append('\n');
                    }
                }
            }
            if (only != null && !w.OnScreen().Contains(only))
                return $"{only} isn't on screen. window do=open panel={only} shows it.";
            o.Append("(\u2702 cut off, [..] a button without words, (..) switched on)");
            return o.ToString();
        }

        /// <summary>What a designer would circle in red, as far as a program can tell.</summary>
        public static List<string> Check(MainWindow w)
        {
            w.UpdateLayout();
            var o = new List<string>();
            foreach (var root in Roots(w))
            {
                var l = Read(root);
                string In(Bit b) => Up<PageBase>(b.By) is { } p ? w.IdOf(p) + ": " : "";
                // a control nobody gave the theme's colours is white, whatever the theme
                foreach (var c in All<Border>(root).Where(c => c.IsVisible && c.ActualWidth > 40 && c.ActualHeight > 12 && c.Background is SolidColorBrush { Color: { A: 255, R: 255, G: 255, B: 255 } } && Up<PageBase>(c) != null && Skin.Of("Surface") != Colors.White && Skin.Of("Bg") != Colors.White))
                    o.Add($"{w.IdOf(Up<PageBase>(c))}: a white box that ignores the theme, {c.ActualWidth:0}x{c.ActualHeight:0}");
                foreach (var b in l.Where(b => b.Cut && !(b.Seen.Width >= 56 * Math.Min(1, Skin.Scale.ScaleX) && Up<LiveBox>(b.By) != null) && Up<TextEditor>(b.By) == null && b.By is not Canvas2))
                    o.Add($"{In(b)}cut off: \"{b.T.Trim()}\", {b.At.Width - b.Seen.Width:0} px missing, {Box(b.Seen)}");
                foreach (var b in l.Where(b => b.T.Contains('\u2026') && Up<TextBlock>(b.By) is { TextTrimming: not TextTrimming.None } t && !t.Text.Contains('\u2026') && !Explained(t) && Up<ListBoxItem>(t) == null))
                    o.Add($"{In(b)}shortened with no tooltip: \"{((TextBlock)Up<TextBlock>(b.By)).Text}\"");
                // the theme's fonts, everywhere
                foreach (var t in l.Select(b => b.By).OfType<TextBlock>().Distinct().Where(t => t.Text.Any(char.IsLetter) && !new[] { "UiFont", "MonoFont", "Icons" }.Any(k => t.FontFamily.Equals(w.FindResource(k)))))
                    o.Add($"{(Up<PageBase>(t) is { } p ? w.IdOf(p) + ": " : "")}\"{t.Text}\" is in {t.FontFamily.Source}, not in the theme's font");
                // text over text: only runs of one surface can collide; what lies in front of something else covers it on purpose
                var s = l.OrderBy(b => b.Seen.Top).ToList();
                for (int i = 0; i < s.Count; i++)
                    for (int j = i + 1; j < s.Count && s[j].Seen.Top < s[i].Seen.Bottom - 4; j++)
                    {
                        var x = Rect.Intersect(s[i].Seen, s[j].Seen);
                        if (!x.IsEmpty && x.Width > 3 && x.Height > 5 && Front(root, s[i], x) && Front(root, s[j], x))
                            o.Add($"{In(s[i])}\"{s[i].T.Trim()}\" and \"{s[j].T.Trim()}\" overlap at {x.X:0},{x.Y:0}");
                    }
                foreach (var b in All<ButtonBase>(root).Where(b => b.IsVisible && b.ActualWidth > 0 && b is not (RepeatButton or GridViewColumnHeader) && b.TemplatedParent == null))
                {
                    if (Tip(b) == null && !Read(b).Any(x => x.T.Any(char.IsLetterOrDigit)))
                        o.Add($"a button without words or tooltip, {Box(b.TransformToAncestor(root).TransformBounds(new Rect(b.RenderSize)))}");
                    var r = b.TransformToAncestor(root).TransformBounds(new Rect(b.RenderSize));
                    if (Math.Min(r.Width, r.Height) < 14)
                        o.Add($"button \"{Label(b)}\" is only {r.Width:0}x{r.Height:0}");
                }
                foreach (var p in All<PageBase>(root).Where(p => p.IsVisible && p.ActualWidth * p.ActualHeight > 60000 && !Read(p).Any()))
                    o.Add($"{w.IdOf(p)}: empty, {p.ActualWidth:0}x{p.ActualHeight:0}, and doesn't say why");
            }
            return o.Distinct().ToList();
        }
        static bool Front(Visual root, Bit b, Rect at)
        {
            var hit = VisualTreeHelper.HitTest(root, new Point(at.X + at.Width / 2, at.Y + at.Height / 2))?.VisualHit;
            return hit == null || hit == b.By || Is(hit, b.By) || Is(b.By, hit);
        }
        static bool Is(DependencyObject up, DependencyObject d)
        {
            for (; d != null; d = VisualTreeHelper.GetParent(d))
                if (d == up)
                    return true;
            return false;
        }
        internal static IEnumerable<T> All<T>(Visual v) where T : Visual
        {
            if (v is T t)
                yield return t;
            foreach (var k in Kids(v))
                foreach (var x in All<T>(k))
                    yield return x;
        }
        static string Label(FrameworkElement e)
        {
            var o = new StringBuilder();
            double end = double.NaN;
            foreach (var b in Read(e).OrderBy(b => b.At.Left))
            {
                var x = new string(b.T.Where(c => !Icon(c)).ToArray()).Trim();
                if (x == "")
                    continue;
                if (o.Length > 0 && b.At.Left - end > 2)
                    o.Append(' '); /* one word can be drawn in pieces: a menu's underlined letter */
                o.Append(x);
                end = b.At.Right;
            }
            var t = o.ToString();
            return t != "" ? t : Tip(e) ?? e.Name;
        }

        static T Find<T>(MainWindow w, string panel, string target, Func<T, IEnumerable<string>> names) where T : FrameworkElement
        {
            var l = Roots(w).AsEnumerable().Reverse().SelectMany(r => All<T>(r)).Where(e => e.IsVisible && (panel == null || Up<PageBase>(e) is { } p && w.IdOf(p) == panel)).Select(e => (e, n: names(e).Where(x => !string.IsNullOrEmpty(x)).ToList())).ToList();
            bool Eq(string a) => a.Equals(target, StringComparison.OrdinalIgnoreCase);
            bool Starts(string a) => a.StartsWith(target, StringComparison.OrdinalIgnoreCase);
            bool Has(string a) => a.Contains(target, StringComparison.OrdinalIgnoreCase);
            foreach (var f in new Func<string, bool>[] { Eq, Starts, Has })
                if (l.FirstOrDefault(x => x.n.Any(f)).e is { } hit)
                    return hit;
            throw new ArgumentException($"Nothing like \"{target}\" is on screen. There is: {string.Join(", ", l.Select(x => x.n.FirstOrDefault()).Where(x => x != null).Distinct().Take(40))}{(typeof(T) == typeof(FrameworkElement) && l.Count == 0 ? "(no buttons)" : "")}. Rows of a list are chosen with do=pick, their menu opens with do=menu.");
        }
        static void Click(FrameworkElement b) => b.GetType().GetMethod("OnClick", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic, System.Type.EmptyTypes).Invoke(b, null);
        public static string Press(MainWindow w, string panel, string target)
        {
            var b = Find<FrameworkElement>(w, panel, target, e => e is ButtonBase or MenuItem ? new[] { Label(e), System.Windows.Automation.AutomationProperties.GetName(e), Tip(e), e.Name } : Array.Empty<string>());
            var n = System.Windows.Automation.AutomationProperties.GetName(b) is { Length: > 0 } own ? own : Label(b);
            if (!b.IsEnabled)
                throw new InvalidOperationException($"\"{n}\" is switched off right now.");
            Click(b);
            return $"Pressed {n}.";
        }
        public static string Type(MainWindow w, string panel, string target, string text)
        {
            var e = Find<FrameworkElement>(w, panel, target ?? "", x => x is TextBox { IsReadOnly: false } or TextEditor ? new[] { x.Tag as string, Tip(x), x.Name, (x as TextBox)?.Text, "" } : Array.Empty<string>());
            bool enter = text.EndsWith("\n");
            if (enter)
                text = text[..^1];
            if (e is TextBox t)
                t.Text = text;
            else
                ((TextEditor)e).Text = text;
            if (enter)
                foreach (var ev in new[] { Keyboard.PreviewKeyDownEvent, Keyboard.KeyDownEvent })
                    e.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(e), 0, Key.Enter) { RoutedEvent = ev });
            return $"Typed into {e.Tag as string ?? Tip(e) ?? e.Name}{(enter ? ", then Enter" : "")}.";
        }
        public static string Pick(MainWindow w, string panel, string target, bool open)
        {
            var i = Find<ListBoxItem>(w, panel, target, x => new[] { Label(x) });
            var list = ItemsControl.ItemsControlFromItemContainer(i) as Selector;
            list.SelectedItem = list.ItemContainerGenerator.ItemFromContainer(i);
            if (open)
            {
                var e = new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Control.MouseDoubleClickEvent, Source = i };
                list.RaiseEvent(e);
            }
            return $"Picked {Label(i)}{(open ? " and opened it" : "")}.";
        }
        /// <summary>The menu a right click on a row gives (or on what a panel shows, without a row): its choices, or one of them chosen.</summary>
        public static string Menu(MainWindow w, string panel, string target, string choice)
        {
            var on = target != null
                ? new List<FrameworkElement> { Find<ListBoxItem>(w, panel, target, x => new[] { Label(x) }) }
                : Roots(w).SelectMany(r => All<FrameworkElement>(r)).Where(e => e.IsVisible && e.Focusable && Up<PageBase>(e) is { } p && w.IdOf(p) == panel).ToList();
            if (target != null && ItemsControl.ItemsControlFromItemContainer(on[0]) is Selector list)
                list.SelectedItem = list.ItemContainerGenerator.ItemFromContainer(on[0]); // as a right click does
            Ui.Made = null;
            Ui.OnlyMade = true;
            try
            {
                foreach (var e in on)
                    if (Ui.Made == null)
                        e.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Right) { RoutedEvent = Mouse.MouseUpEvent });
            }
            finally
            {
                Ui.OnlyMade = false;
            }
            var all = Ui.Made?.Items.OfType<MenuItem>().SelectMany(m => m.Items.Count == 0 ? new[] { (name: $"{m.Header}", m) } : m.Items.OfType<MenuItem>().Select(k => (name: $"{m.Header} > {k.Header}", m: k))).ToList()
                ?? throw new ArgumentException(target == null ? "Say panel, and target when it is a row." : "A right click there does nothing.");
            if (choice == null)
                return string.Join("\n", all.Select(x => x.name + (x.m.IsEnabled ? "" : "  (not now)")));
            var hit = all.FirstOrDefault(x => x.name.Equals(choice, StringComparison.OrdinalIgnoreCase));
            hit = hit.m != null ? hit : all.FirstOrDefault(x => x.name.StartsWith(choice, StringComparison.OrdinalIgnoreCase));
            if (hit.m == null)
                throw new ArgumentException($"There is: {string.Join(", ", all.Select(x => x.name))}");
            if (!hit.m.IsEnabled)
                throw new ArgumentException($"{hit.name} can't be chosen now.");
            hit.m.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            return $"Chose {hit.name}.";
        }
    }

    public partial class MainWindow
    {
        public string IdOf(PageBase p) => made.FirstOrDefault(m => m.Value == p).Key ?? p.GetType().Name; public static IEnumerable<string> PanelIds => Kinds.Select(k => k.Id);
    }

    public sealed partial class AiTools
    {
        string Window(Args a)
        {
            var w = MainWindow.Now ?? throw new InvalidOperationException("PCEngine runs without a window here, and every other tool works without one. When the user opens PCEngine, or PCEngine.exe --unseen runs, this looks at that window.");
            var act = a.Str("do", "look");
            var panel = a.Str("panel");
            if (panel != null && !MainWindow.PanelIds.Contains(panel))
                throw new ArgumentException($"Panels: {string.Join(", ", MainWindow.PanelIds)}.");
            void Settle()
            {
                for (int i = 0; i < 6; i++)
                {
                    Thread.Sleep(50);
                    ui.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                }
            }
            string Then(string said)
            {
                Settle();
                return said + On(() => w.Asker.IsOpen ? $"\nThe window asks: {w.AskTitle.Text} [{w.AskText.Text}]. do=answer text=\u2026 answers." : "") + (On(() => w.Toast.Visibility == Visibility.Visible ? w.ToastText.Text : null) is { } t ? $"\nThe window says: {t}" : "");
            }
            switch (act)
            {
                case "look":
                    Settle();
                    return On(() => Screen.Look(w, panel));
                case "check":
                    {
                        Settle();
                        var l = On(() => Screen.Check(w));
                        return l.Count == 0 ? "Nothing is cut off, overlapping or unnamed." : string.Join("\n", l.Take(80));
                    }
                case "open":
                    {
                        var target = a.Str("target");
                        if (panel == null && !MainWindow.LayoutNames.Contains(target))
                            throw new ArgumentException($"Say a panel ({string.Join(", ", MainWindow.PanelIds)}) or target={string.Join(" or ", MainWindow.LayoutNames)} for a layout.");
                        _ = G;
                        On(() => { if (target != null) w.SetLayout(target); if (panel != null) w.Open(panel); });
                        return Then($"{panel ?? target} is open.");
                    }
                case "go":
                    {
                        var to = a.Must("target");
                        long at = Spot(to);
                        if (panel == "inspect")
                            try
                            {
                                at = Object(to);
                            }
                            catch (ArgumentException) { }
                        On(() => { if (panel != null) w.Open(panel); if (panel == "inspect") w.Inspect(at); else S.Go(at); });
                        return Then("The window shows " + Where(at) + ".");
                    }
                case "press":
                    return Then(On(() => Screen.Press(w, panel, a.Must("target"))));
                case "type":
                    return Then(On(() => Screen.Type(w, panel, a.Str("target"), a.Str("text") ?? "")));
                case "pick":
                    return Then(On(() => Screen.Pick(w, panel, a.Must("target"), a.Str("text") == "open")));
                case "menu":
                    return Then(On(() => Screen.Menu(w, panel, a.Str("target") is { Length: > 0 } row ? row : null, a.Str("text"))));
                case "answer":
                    {
                        var said = On(() =>
                        {
                            if (!w.Asker.IsOpen)
                                throw new ArgumentException("The window asks nothing now.");
                            if (a.Str("text") is { } text)
                                w.AskText.Text = text;
                            return w.Answer() ? "Answered." : "It was refused: " + w.AskSays.Text;
                        });
                        return Then(said);
                    }
                case "key":
                    {
                        var k = a.Must("target");
                        if (!On(() => w.Press(k)))
                            throw new ArgumentException($"{k} does nothing here. Keys are written like F5 or Ctrl+Shift+S.");
                        return Then("Pressed " + k + ".");
                    }
                case "settings":
                    {
                        var t = a.Str("target");
                        if (t == "close")
                            On(w.CloseSettings);
                        else if (t != null && !SettingsView.Names.Contains(t))
                            throw new ArgumentException("target: close, " + string.Join(", ", SettingsView.Names));
                        else
                            On(() => w.OpenSettings(t));
                        return Then(t == "close" ? "Settings are closed." : "Settings are open.");
                    }
                case "size":
                    {
                        var p = a.Must("target").ToLowerInvariant().Split('x');
                        if (p.Length != 2 || !int.TryParse(p[0], out var x) || !int.TryParse(p[1], out var y))
                            throw new ArgumentException("Write the size as 1280x800.");
                        On(() => { w.WindowState = WindowState.Normal; w.Width = x; w.Height = y; });
                        return Then($"The window is {On(() => $"{w.ActualWidth:0}x{w.ActualHeight:0}")} now.");
                    }
                default:
                    throw new ArgumentException("do: look, check, open, go, press, type, pick, menu, answer, key, settings or size.");
            }
        }
    }
}
