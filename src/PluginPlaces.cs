using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace EdgeDock
{
    // Where a plugin lives in the panel: a card like the one of the music, a line below the date, a bar beside CPU and memory,
    // an icon among the programs, or, as it was at first, a group in the list of windows.
    public partial class PanelWindow
    {
        Panel plugCards; StackPanel plugMeter; UniformGrid plugClock; string plugTiles; readonly List<Action> plugTicks = new List<Action>();
        static readonly string[] PlugSpots = { "dock", "card", "clock", "meter", "app", "list" }, PlaceNames = { "面板外面，单独一张", "面板里，音乐下面", "时间下面", "CPU 和内存旁边", "应用里的图标", "窗口列表里" };

        static string PlaceWanted(Plugin p)
        {
            string s = p.Get("@place"); if (PlugSpots.Contains(s)) return s; if (p.Place == "card") return "dock"; if (PlugSpots.Contains(p.Place)) return p.Place;
            return p.Id == "countdown" ? "clock" : p.Id == "disk-space" ? "meter" : "dock"; // our own from before there were places
        }
        // Not every look has every place.
        internal static string PlaceNow(Plugin p)
        {
            string s = PlaceWanted(p); var hidden = Store.C.Hidden; if (p.Dials && (s == "clock" || s == "meter")) return "dock"; // no room for sliders there
            if (s == "clock" && (Slender || Drawer || hidden.Contains("clock"))) return "card";
            if (s == "meter" && (Slender || Drawer || hidden.Contains("perf") || !p.Rows.Any(r => r.Part >= 0))) return "card";
            return s == "list" && !Listed ? "app" : s;
        }
        static IEnumerable<Plugin> PlugsAt(string place) { return Plugins.All.Where(p => p.On && !Store.C.Hidden.Contains(p.Sec) && PlaceNow(p) == place); }
        static string PlugTiles() { return string.Join(";", PlugsAt("app").Select(p => p.Id + p.Sum)); }

        void DrawPlugins()
        {
            if (plugCards == null || plugClock == null || plugMeter == null) return; if (plugLate = PlugHeld()) return;
            plugTicks.Clear(); plugMoves.Clear(); plugCards.Children.Clear(); plugClock.Children.Clear(); plugMeter.Children.Clear(); if (Flat) plugCards.Children.Add(mediaCard);
            foreach (var p in PlugsAt("card")) if (p.Rows.Count > 0) plugCards.Children.Add(PlugCard(p));
            foreach (var p in PlugsAt("clock")) foreach (var r in p.Rows.Take(p.Most > 0 ? p.Most : 2)) plugClock.Children.Add(PlugLine(p, r));
            foreach (var p in PlugsAt("meter")) foreach (var r in p.Rows.Where(x => x.Part >= 0).Take(Laid ? 2 : p.Most > 0 ? p.Most : 3)) if (!Laid || plugMeter.Children.Count < 2) plugMeter.Children.Add(PlugBar(p, r));
            if (Beside() && playing != null) DrawMedia(playing); DrawDocks();
            plugClock.Visibility = plugClock.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed; plugMeter.Visibility = plugMeter.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (Laid) Refit();
        }

        // Low and wide: what plays and the cards stand side by side, so that the icons keep their room. True when that changed.
        NowPlaying playing;
        bool Beside()
        {
            var g = plugCards as UniformGrid; if (g == null || !Flat) return false; int n = g.Children.Cast<UIElement>().Count(x => x.Visibility == Visibility.Visible), c = Math.Max(1, Math.Min(n, (int)(AppsW / 165)));
            while (c > 1 && (n + c - 2) / (c - 1) == (n + c - 1) / c) c--; if (g.Columns == c) return false; g.Columns = c; return true;
        }
        // A second line of cards makes the panel higher instead of taking a line of icons away.
        double CardsMore { get { var g = plugCards as UniformGrid; if (g == null || !Flat) return 0; int n = g.Children.Cast<UIElement>().Count(x => x.Visibility == Visibility.Visible), c = Math.Max(1, g.Columns); return Math.Max(0, (n + c - 1) / c - 1) * 60; } }
        double CardW { get { var g = plugCards as UniformGrid; return Laid ? AppsW / (g == null ? 1 : Math.Max(1, g.Columns)) : MainW - 24; } }

        void UsePlug(Row r) { r.Open(); if (!r.Stay) Leave(); }
        // Inside something that can be clicked itself.
        void PlugClick(FrameworkElement e, Row r)
        {
            if (r.Idle) return; e.MouseLeftButtonDown += (s, a) => a.Handled = true; e.MouseLeftButtonUp += (s, a) => { a.Handled = true; UsePlug(r); };
        }
        ContextMenu PlugMenu(Plugin p)
        {
            var m = Menu(); if (p.HasUi) m.Items.Add(Ui.Item("打开界面", () => OpenPluginUi(p))); m.Items.Add(Ui.Item("插件设置…", () => OpenPlugin(p)));
            var to = new MenuItem { Header = "放在" }; string now = PlaceWanted(p); for (int k = 0; k < PlugSpots.Length; k++) { int i = k; if (Fits(p, PlugSpots[i])) to.Items.Add(Ui.Item(PlaceNames[i], () => p.Set("@place", PlugSpots[i]), PlugSpots[i] == now)); } m.Items.Add(to); if (PlaceNow(p) == "dock") { var dm = DockMenu(p); if (dm != null) m.Items.Add(dm); }
            m.Items.Add(Ui.Item("关掉这个插件", () => { Plugins.Switch(p, false); if (settingsOpen) ShowSettings(); })); return m;
        }
        void OpenPlugin(Plugin p) { settingsPage = PluginsAt; settingsScroll = 0; plugOpen = p.Id; ShowSettings(); }
        static bool Fits(Plugin p, string place) { if (p.Dials) return place != "clock" && place != "meter"; return place != "meter" || p.Place == "meter" || PlaceWanted(p) == "meter" || p.Rows.Any(r => r.Part >= 0); }

        // What a row says beside its title. With a time to wait for it counts by itself, second by second.
        static string PlugSays(Row r)
        {
            if (r.Until == null) return r.Time; var left = r.Until.Value - DateTime.UtcNow; if (left < TimeSpan.Zero) left = TimeSpan.Zero;
            int s = (int)Math.Ceiling(left.TotalSeconds); return s >= 3600 ? s / 3600 + ":" + (s / 60 % 60).ToString("00") + ":" + (s % 60).ToString("00") : s / 60 + ":" + (s % 60).ToString("00");
        }
        static double PlugPart(Row r)
        {
            if (r.Until == null || r.From == null || r.Until <= r.From) return r.Part;
            return Math.Max(0, Math.Min(1, (DateTime.UtcNow - r.From.Value).TotalSeconds / (r.Until.Value - r.From.Value).TotalSeconds));
        }
        void Counts(Plugin p, Row r, Action draw)
        {
            if (r.Until == null) return;
            plugTicks.Add(() => { draw(); var late = DateTime.UtcNow - r.Until.Value; if (late > TimeSpan.Zero && late.TotalSeconds < 20 && (p.Next - DateTime.UtcNow).TotalSeconds > 2) p.Next = DateTime.UtcNow.AddSeconds(1); });
        }

        static FrameworkElement PlugFace(Plugin p, double size)
        {
            if (p.Icon != null) { var i = Ui.Img(size); Icons.Shell(i, p.Icon); return i; }
            return SoftFace(p.Glyph, ToneOf(p.Tone, null, p.Id), size);
        }

        // free: on a card of its own outside the panel, this wide.
        Border PlugCard(Plugin p, double free = 0)
        {
            bool low = Laid && free == 0;             var keys = p.Rows.Where(r => r.Button).ToList(); var info = p.Rows.Where(r => !r.Button && r.Kind == null).ToList(); var dials = p.Rows.Where(r => r.Kind != null).ToList(); Action<Action> follow = a => plugMoves.Add(new KeyValuePair<Plugin, Action>(p, a)); string name = null, say = null;
            // Nothing but two or three things to press: they are the buttons.
            if (keys.Count == 0 && info.Count > 1 && info.Count < 4 && info.All(r => r.Acts)) { keys = info; info = new List<Row>(); name = p.Name; say = string.Join(" · ", keys.Select(r => r.Time).Where(q => q != null)); }
            var first = info.FirstOrDefault(); if (first != null) name = first.Title; bool two = low && info.Count > 1; Func<Row, string> whole = r => (r.Title + "  " + PlugSays(r)).Trim(); bool tight = free == 0 ? Flat || CardW < 250 : free < 215; double bw = tight ? 28 : 32, bs = tight ? 13 : 15;

            var head = new DockPanel { LastChildFill = true, Background = Brushes.Transparent }; var face = PlugFace(p, 40); face.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(face, Dock.Left); head.Children.Add(face);
            var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center }; DockPanel.SetDock(row, Dock.Right); head.Children.Add(row);
            if (p.HasUi) row.Children.Add(Ui.Button("\uE8A7", "打开界面", () => OpenPluginUi(p), bw, bs));
            if (low && dials.Count > 0) { Border b = null; b = Ui.Button("\uE9E9", "调节", () => PlugRows(p, b), bw, bs); row.Children.Add(b); }
            foreach (var x in keys.Take(low && dials.Count > 0 ? 2 : 3)) { var r = x; row.Children.Add(Ui.Button(r.Glyph, r.Time == null ? r.Title : r.Title + " · " + r.Time, () => UsePlug(r), bw, bs)); }
            var t = new StackPanel { Margin = new Thickness(10, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center }; t.Children.Add(Ui.Text(name ?? p.Name, 13, first != null ? Ink(first) : Theme.Text, true));
            var sub = Ui.Text(two ? whole(info[1]) : first != null ? PlugSays(first) ?? "" : say ?? "", 11.5, two ? SubInk(info[1]) : first != null ? SubInk(first) : Theme.Sub); if (two) { var top = (TextBlock)t.Children[0]; top.Text = whole(first); top.FontSize = 12.5; Counts(p, first, () => top.Text = whole(first)); Counts(p, info[1], () => sub.Text = whole(info[1])); follow(() => { top.Text = whole(first); sub.Text = whole(info[1]); }); } if (sub.Text.Length > 0) t.Children.Add(sub);
            if (first != null)
            {
                if (PlugPart(first) >= 0 && !two)
                {
                    var done = new ColumnDefinition(); var left = new ColumnDefinition(); var bar = new Grid { Height = 3, Margin = new Thickness(0, 5, 0, 1) }; bar.ColumnDefinitions.Add(done); bar.ColumnDefinitions.Add(left);
                    var under = new Border { CornerRadius = new CornerRadius(1.5), Background = Theme.Track }; Grid.SetColumnSpan(under, 2); bar.Children.Add(under); bar.Children.Add(new Border { CornerRadius = new CornerRadius(1.5), Background = new SolidColorBrush(first.Warn ? Color.FromRgb(0xD9, 0x4B, 0x3D) : ToneOf(p.Tone, p.Icon, p.Id)) }); t.Children.Add(bar);
                    Action draw = () => { double v = PlugPart(first); done.Width = new GridLength(v, GridUnitType.Star); left.Width = new GridLength(1 - v, GridUnitType.Star); }; draw(); Counts(p, first, draw); follow(draw);
                }
                if (!two) { Action says = () => { string s = PlugSays(first) ?? ""; if (sub.Text != s) sub.Text = s; }; Counts(p, first, says); follow(says); }
                if (two) { Ui.Click(head, () => PlugRows(p, face)); head.Cursor = System.Windows.Input.Cursors.Hand; }
                else { PlugClick(t, first); PlugClick(face, first); } if (!two && !first.Idle) t.Cursor = face.Cursor = System.Windows.Input.Cursors.Hand;
            }
            head.Children.Add(t);

            var all = new StackPanel(); all.Children.Add(head); int most = p.Most > 0 ? p.Most : free > 0 ? 6 : 3;
            if (!low) foreach (var x in info.Skip(1).Take(most - 1))
            {
                var r = x; var d = new DockPanel(); var v = Ui.Text(PlugSays(r) ?? "", 11.5, SubInk(r)); v.Margin = new Thickness(8, 0, 0, 0); DockPanel.SetDock(v, Dock.Right); d.Children.Add(v); d.Children.Add(Ui.Text(r.Title, 12.5, Ink(r)));
                var b = r.Idle ? new Border { Child = d } : Ui.Hoverable(d, 8); b.Margin = new Thickness(43, all.Children.Count == 1 ? 3 : 0, 0, 0); b.Padding = new Thickness(7, 3, 7, 4); if (!r.Idle) Ui.Click(b, () => UsePlug(r)); all.Children.Add(b);
                Counts(p, r, () => v.Text = PlugSays(r)); follow(() => v.Text = PlugSays(r) ?? "");
            }
            if (!low) foreach (var x in dials.Take(p.Most > 0 ? p.Most : free > 0 ? 10 : 5)) { var d = Dial(p, x, plugMoves); d.Margin = new Thickness(3, x.Kind == "number" ? 6 : 7, 4, x.Kind == "number" ? 0 : 3); all.Children.Add(d); }
            int more = low ? 0 : Math.Max(0, info.Count - most) + Math.Max(0, dials.Count - (p.Most > 0 ? p.Most : free > 0 ? 10 : 5)); if (more > 0) { FrameworkElement at = null; var b = Ui.Hoverable(Ui.Text("还有 " + more + " 个", 12, Theme.Sub), 8); at = b; b.Margin = new Thickness(43, 0, 0, 0); b.Padding = new Thickness(7, 3, 7, 4); Ui.Click(b, () => PlugRows(p, at)); all.Children.Add(b); }
            return new Border { Child = all, Tag = p.Sec, CornerRadius = mediaCard.CornerRadius, Background = mediaCard.Background, BorderBrush = mediaCard.BorderBrush, BorderThickness = mediaCard.BorderThickness, Padding = mediaCard.Padding, Margin = mediaCard.Margin, ContextMenu = PlugMenu(p) };
        }

        FrameworkElement PlugLine(Plugin p, Row r)
        {
            var v = Ui.Text(PlugSays(r) ?? "", 12, Theme.Ink(r.SubTint, Theme.Text), true); var n = Ui.Text(r.Title, 12, Theme.Ink(r.Tint, Theme.Sub)); if (v.Text.Length > 0) n.Margin = new Thickness(0, 0, 6, 0);
            var d = new DockPanel { Margin = new Thickness(0, 1, 6, 2), HorizontalAlignment = HorizontalAlignment.Left, Background = Brushes.Transparent, ContextMenu = PlugMenu(p), Tag = p.Sec }; DockPanel.SetDock(v, Dock.Right); d.Children.Add(v); d.Children.Add(n);
            Ui.Tip(d, v.Text.Length > 0 ? r.Title + " " + v.Text : r.Title, PlacementMode.Bottom); PlugClick(d, r); Counts(p, r, () => v.Text = PlugSays(r)); plugMoves.Add(new KeyValuePair<Plugin, Action>(p, () => { v.Text = PlugSays(r) ?? ""; d.ToolTip = null; Ui.Tip(d, v.Text.Length > 0 ? r.Title + " " + v.Text : r.Title, PlacementMode.Bottom); })); return d;
        }

        FrameworkElement PlugBar(Plugin p, Row r)
        {
            var red = new SolidColorBrush(Color.FromRgb(0xD9, 0x4B, 0x3D)); var d = new DockPanel(); var n = Ui.Text(Math.Round(r.Part * 100) + "%", 10.5, r.Warn ? red : Theme.Text, true); DockPanel.SetDock(n, Dock.Right); d.Children.Add(n); d.Children.Add(Ui.Text(r.Short ?? r.Title, 10.5, Theme.Ink(r.Tint, Theme.Sub)));
            var b = new StackPanel { Margin = new Thickness(0, 6, 0, 0), Background = Brushes.Transparent, ContextMenu = PlugMenu(p), Tag = p.Sec }; b.Children.Add(d);
            b.Children.Add(new Border { Height = 3, CornerRadius = new CornerRadius(1.5), Background = Theme.Track, Margin = new Thickness(0, 3, 0, 1), Child = new Border { Height = 3, CornerRadius = new CornerRadius(1.5), Background = r.Warn ? red : Theme.Accent, HorizontalAlignment = HorizontalAlignment.Left, Width = MeterW * r.Part } });
            plugMoves.Add(new KeyValuePair<Plugin, Action>(p, () => { n.Text = Math.Round(r.Part * 100) + "%"; ((Border)((Border)b.Children[1]).Child).Width = MeterW * r.Part; }));
            if (Laid) { b.Margin = new Thickness(0, plugMeter.Children.Count == 0 ? 0 : 3, 0, 0); ((Border)b.Children[1]).Margin = new Thickness(0, 3, 0, 1); }
            Ui.Tip(b, r.Time == null ? r.Title : r.Title + " · " + r.Time, PlacementMode.Right); PlugClick(b, r); b.MouseRightButtonUp += (s, e) => { e.Handled = true; Pop(b.ContextMenu, b); }; return b;
        }

        void PlugTile(Plugin p) { FrameworkElement at = null; at = AddTile(PlugFace(p, TilePx), p.Name, false, () => PlugRows(p, at), PlugMenu(p), p.Sec); }

        void PlugRows(Plugin p, FrameworkElement at)
        {
            var m = Menu(); popMoves.Clear(); m.Closed += (s, e) => popMoves.Clear(); if (p.Rows.Count == 0) m.Items.Add(new MenuItem { Header = "正在读取…", IsEnabled = false });
            foreach (var x in p.Rows.Take(p.Most > 0 ? p.Most : 30))
            {
                var r = x; if (r.Kind != null) { m.Items.Add(DialItem(p, r)); continue; }
                var d = new DockPanel { MinWidth = 190 }; FrameworkElement i; if (r.Icon != null) { var img = Ui.Img(16); Icons.Shell(img, r.Icon); i = img; } else i = Ui.Glyph(r.Glyph, 15, r.Warn ? new SolidColorBrush(Color.FromRgb(0xD9, 0x4B, 0x3D)) : Theme.Text);
                i.Width = 20; i.Margin = new Thickness(0, 0, 10, 0); i.VerticalAlignment = VerticalAlignment.Center; d.Children.Add(i); var v = Ui.Text(PlugSays(r) ?? "", 11.5, SubInk(r)); v.Margin = new Thickness(18, 0, 0, 0); v.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(v, Dock.Right); d.Children.Add(v); popMoves.Add(new KeyValuePair<Plugin, Action>(p, () => v.Text = PlugSays(r) ?? ""));
                d.Children.Add(new TextBlock { Text = r.Title, Foreground = Ink(r), VerticalAlignment = VerticalAlignment.Center, MaxWidth = 260, TextTrimming = TextTrimming.CharacterEllipsis }); var one = new MenuItem { Header = d }; one.Click += (s, e) => UsePlug(r); m.Items.Add(one);
            }
            m.Items.Add(new Separator()); m.Items.Add(Ui.Item("插件设置…", () => OpenPlugin(p))); Pop(m, at);
        }

        void PlaceChoice(Panel g, Plugin p, Action<string, string> set)
        {
            var can = PlugSpots.Where(x => Fits(p, x)).ToList(); string want = PlaceWanted(p), now = PlaceNow(p);
            Pick(g, "放在哪里", can.Select(x => PlaceNames[Array.IndexOf(PlugSpots, x)]).ToArray(), can.IndexOf(want), i => set("@place", can[i]));
            if (p.On && now == "dock") { var how = Note("按住 Ctrl 拖动卡片，可以放到面板的任意一侧，也能排先后。"); how.Margin = new Thickness(9, 0, 9, 8); g.Children.Add(how); }
            if (p.On && now != want && p.Rows.Count > 0) { var t = Note("现在的样子里没有这个位置，先放成「" + PlaceNames[Array.IndexOf(PlugSpots, now)] + "」。"); t.Margin = new Thickness(9, 0, 9, 8); g.Children.Add(t); }
        }
    }
}
