using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace EdgeDock
{
    // Small pictures to put on an entry. A few are drawn here; the others are the coloured characters of the Windows
    // emoji font, which WPF by itself shows in black only. Windows 7 has no such font and gets along with the drawn ones.
    public static class Emoji
    {
        public const string Done = "ok", Open = "no";
        static readonly string[] Drawn = { Done, Open, "ask", "now", "star" };
        static readonly Dictionary<string, ImageSource> made = new Dictionary<string, ImageSource>();
        static GlyphTypeface face; static bool tried;
        static byte[] bases, layers; static Color[] colors;

        public static bool Coloured { get { Prepare(); return bases != null; } }
        static string[] First { get { return Coloured ? new[] { Done, Open }.Concat(Split("👍 ❤ 😂 😮 😢 🙏")).ToArray() : Drawn; } }
        static string[] More { get { return Split("❓ ❗ ⭐ 🔥 📌 ⏳ 💡 🎉 👀 🚩 ⚠ 🚧 🐛 🔁 🔍 📝 📅 ⏰ 👎 👏 🙌 💪 👌 🤝 ✋ 👉 💯 😀 😊 😍 😎 🤔 😅 😴 😡 😭 🥳 😱 🙄 😐 🤯 😇 🤡 💀 💩 💔 🎯 🏆 💰 🎁 📷 🎬 ☕ 🌙"); } }
        public static int Row { get { return First.Length; } } // how many stand in the first row
        // As the user has arranged them; what a later version brings along comes at the end.
        public static List<string> Order()
        {
            var all = Coloured ? First.Concat(More).ToList() : First.ToList();
            return (Store.C.SignOrder ?? new List<string>()).Where(all.Contains).Concat(all).Distinct().ToList();
        }
        static string[] Split(string s) { return s.Split(' '); }
        public static string Name(string s) { return s == Done ? "已解决" : s == Open ? "没解决" : s == "ask" ? "疑问" : s == "now" ? "要紧" : s == "star" ? "重点" : s; }

        public static FrameworkElement Show(string s, double size)
        {
            var p = Drawn.Contains(s) ? Own(s) : Font(s);
            if (p == null) return new TextBlock { Text = s, FontSize = size * 0.8, Foreground = Theme.Text, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            return new Image { Source = p, Width = size, Height = size, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        }

        static ImageSource Own(string s)
        {
            var accent = ((SolidColorBrush)Theme.Accent).Color; // the only one that goes with the look, so it is not kept
            var back = s == Done ? accent : s == Open ? Color.FromRgb(0xD8, 0x55, 0x4C) : s == "ask" ? Color.FromRgb(0xD9, 0x82, 0x3B) : s == "now" ? Color.FromRgb(0xC9, 0x46, 0x46) : Color.FromRgb(0xE0, 0xA0, 0x2E);
            var ink = new SolidColorBrush(0.3 * back.R + 0.59 * back.G + 0.11 * back.B > 170 ? Color.FromRgb(24, 26, 30) : Colors.White);
            var pen = new Pen(ink, 2.1) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            var g = new DrawingGroup();
            using (var d = g.Open())
            {
                d.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, 20, 20));
                d.DrawEllipse(new SolidColorBrush(back), null, new Point(10, 10), 8.6, 8.6);
                if (s == Done) d.DrawGeometry(null, pen, Geometry.Parse("M6.1,10.4 L8.9,13.1 L14,7.4"));
                else if (s == Open) d.DrawGeometry(null, pen, Geometry.Parse("M7,7 L13,13 M13,7 L7,13"));
                else if (s == "ask") { d.DrawGeometry(null, pen, Geometry.Parse("M7.5,8 C7.5,4.6 12.6,4.8 12.5,7.9 C12.4,9.8 10,9.8 10,11.8")); d.DrawEllipse(ink, null, new Point(10, 14.7), 1.25, 1.25); }
                else if (s == "now") { d.DrawGeometry(null, pen, Geometry.Parse("M10,5.4 V11")); d.DrawEllipse(ink, null, new Point(10, 14.3), 1.25, 1.25); }
                else d.DrawGeometry(ink, null, Geometry.Parse("M10,4.8 L11.6,8.2 L15.3,8.6 L12.5,11.1 L13.3,14.8 L10,12.9 L6.7,14.8 L7.5,11.1 L4.7,8.6 L8.4,8.2 Z"));
            }
            var p = new DrawingImage(g); p.Freeze(); return p;
        }

        static int U16(byte[] b, int i) { return b[i] << 8 | b[i + 1]; }
        static long U32(byte[] b, int i) { return (long)U16(b, i) << 16 | (long)U16(b, i + 2); }
        static byte[] Part(Stream f, long at, int n)
        {
            var b = new byte[n]; f.Position = at;
            for (int k = 0; k < n; ) { int r = f.Read(b, k, n - k); if (r <= 0) throw new EndOfStreamException(); k += r; }
            return b;
        }

        // Only the simple colour table is read: per character a pile of plain shapes with one colour each.
        static void Prepare()
        {
            if (tried) return; tried = true;
#if !WIN7
            try
            {
                string file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "seguiemj.ttf");
                if (!File.Exists(file)) return;
                using (var f = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    var h = Part(f, 0, 12); int n = U16(h, 4); var dir = Part(f, 12, n * 16); long colr = 0, cpal = 0;
                    for (int i = 0; i < n; i++) { string tag = System.Text.Encoding.ASCII.GetString(dir, i * 16, 4); if (tag == "COLR") colr = U32(dir, i * 16 + 8); else if (tag == "CPAL") cpal = U32(dir, i * 16 + 8); }
                    if (colr == 0 || cpal == 0) return;
                    var c = Part(f, colr, 14); int count = U16(c, 2), piles = U16(c, 12); if (count == 0) return;
                    var p = Part(f, cpal, 14); int entries = U16(p, 2), first = U16(p, 12);
                    var raw = Part(f, cpal + U32(p, 8) + first * 4, entries * 4);
                    var tones = new Color[entries]; for (int i = 0; i < entries; i++) tones[i] = Color.FromArgb(raw[i * 4 + 3], raw[i * 4 + 2], raw[i * 4 + 1], raw[i * 4]);
                    var l = Part(f, colr + U32(c, 8), piles * 4); var b = Part(f, colr + U32(c, 4), count * 6);
                    face = new GlyphTypeface(new Uri(file)); colors = tones; layers = l; bases = b;
                }
            }
            catch (Exception e) { Util.Log(e); bases = null; }
#endif
        }

        static ImageSource Font(string s)
        {
            ImageSource done; if (made.TryGetValue(s, out done)) return done;
            Prepare(); if (bases == null || s.Length == 0) return null;
            ushort glyph; if (!face.CharacterToGlyphMap.TryGetValue(char.ConvertToUtf32(s, 0), out glyph)) return null;
            int lo = 0, hi = bases.Length / 6 - 1, at = -1;
            while (lo <= hi) { int m = (lo + hi) / 2, v = U16(bases, m * 6); if (v == glyph) { at = m; break; } if (v < glyph) lo = m + 1; else hi = m - 1; }
            if (at < 0) return null;
            var g = new DrawingGroup();
            using (var d = g.Open())
                for (int i = U16(bases, at * 6 + 2), end = i + U16(bases, at * 6 + 4); i < end; i++)
                {
                    int tone = U16(layers, i * 4 + 2);
                    d.DrawGeometry(new SolidColorBrush(tone < colors.Length ? colors[tone] : Colors.Black), null, face.GetGlyphOutline((ushort)U16(layers, i * 4), 20, 20));
                }
            var r = g.Bounds; double side = Math.Max(r.Width, r.Height) * 1.06; // all of them equally large, whatever their shape
            using (var d = g.Append()) d.DrawRectangle(Brushes.Transparent, null, new Rect(r.X + (r.Width - side) / 2, r.Y + (r.Height - side) / 2, side, side));
            var p = new DrawingImage(g); p.Freeze(); return made[s] = p;
        }
    }

    public partial class PanelWindow
    {
        string stashOnly; // null: everything, "open": all that is not done, otherwise one sign
        Decorator signRow;

        static bool Has(StashItem i, string s) { return i.Signs != null && i.Signs.Contains(s); }
        List<StashItem> StashShown()
        {
            var all = StashStore.Items; if (stashOnly == null) return all;
            return all.Where(i => stashOnly == "open" ? !Has(i, Emoji.Done) : Has(i, stashOnly)).ToList();
        }

        void PutSign(StashItem i, string s)
        {
            var l = i.Signs ?? (i.Signs = new List<string>());
            if (!l.Remove(s))
            {
                if (s == Emoji.Done) l.Remove(Emoji.Open); else if (s == Emoji.Open) l.Remove(Emoji.Done);
                if (s == Emoji.Done || s == Emoji.Open) l.Insert(0, s); else l.Add(s);
            }
            if (l.Count == 0) i.Signs = null;
            StashStore.Save(); if (!stashOpen) return;
            FrameworkElement old; var list = stashCards.TryGetValue(i, out old) ? old.Parent as Panel : null;
            if (stashOnly != null || list == null) { Stay(); ShowStash(); return; }
            // Only this card changes, the list stays where it is.
            int at = list.Children.IndexOf(old); var card = StashCard(i); list.Children.RemoveAt(at); list.Children.Insert(at, card); stashCards[i] = card; cardAt = null;
            timeline.InvalidateVisual(); signRow.Child = SignFilter();
        }

        FrameworkElement SignChip(StashItem i, string s)
        {
            var b = Ui.Hoverable(Emoji.Show(s, 15), 6); b.Width = b.Height = 21;
            Ui.Tip(b, (s == Emoji.Name(s) ? "" : Emoji.Name(s) + " · ") + "点一下取消", PlacementMode.Bottom); Ui.Click(b, () => PutSign(i, s));
            return b;
        }

        static FrameworkElement Smile()
        {
            return new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M12.5,6.5 A6,6 0 1 1 0.5,6.5 A6,6 0 1 1 12.5,6.5 M3.8,7.9 C4.8,10 8.2,10 9.2,7.9 M4.5,4.7 V5.1 M8.5,4.7 V5.1"), Width = 13, Height = 13, Stroke = Theme.Text, StrokeThickness = 1.1,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            };
        }

        // The face at the right end of an entry: a row of signs, and more of them behind the plus. Held down, a sign can be pulled to another place.
        ContextMenu SignMenu(StashItem i)
        {
            const double Side = 31; int first = Emoji.Row;
            var m = Menu(); var order = Emoji.Order(); var cells = new Dictionary<string, Border>(); bool all = false;
            var field = new Canvas { Width = Side * (first + (order.Count > first ? 1 : 0)), Height = Side, Background = Brushes.Transparent };
            Func<int, Point> spot = n => n < first ? new Point(n * Side, 0) : new Point((n - first) % (first + 1) * Side, Side + 4 + (n - first) / (first + 1) * Side);
            Action<FrameworkElement, Point, bool> put = (e, p, glide) =>
            {
                foreach (var d in new[] { Canvas.LeftProperty, Canvas.TopProperty })
                {
                    double to = d == Canvas.LeftProperty ? p.X : p.Y, was = (double)e.GetValue(d);
                    if (glide && Moves && !double.IsNaN(was)) e.BeginAnimation(d, new System.Windows.Media.Animation.DoubleAnimation(was, to, TimeSpan.FromMilliseconds(130)) { EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut } });
                    else e.BeginAnimation(d, null);
                    e.SetValue(d, to);
                }
            };
            Action<string> add = s =>
            {
                var b = Ui.Hoverable(Emoji.Show(s, 20), 8, Has(i, s) ? Theme.Active : null); b.Width = b.Height = Side; cells[s] = b;
                if (Emoji.Name(s) != s) { Ui.Tip(b, Emoji.Name(s), PlacementMode.Top); ToolTipService.SetInitialShowDelay(b, 700); }
                bool down = false, pulled = false; Point from = new Point(), grip = new Point();
                b.MouseLeftButtonDown += (o, e) => { e.Handled = true; from = e.GetPosition(field); grip = e.GetPosition(b); pulled = false; down = b.CaptureMouse(); };
                b.MouseMove += (o, e) =>
                {
                    if (!down) return; var p = e.GetPosition(field);
                    if (!pulled) { if (Math.Abs(p.X - from.X) < 5 && Math.Abs(p.Y - from.Y) < 5) return; pulled = true; Panel.SetZIndex(b, 1); b.Background = Theme.Active; }
                    put(b, new Point(Math.Max(0, Math.Min(field.Width - Side, p.X - grip.X)), Math.Max(0, Math.Min(field.Height - Side, p.Y - grip.Y))), false);
                    int col = Math.Max(0, Math.Min(first, (int)(p.X / Side))), line = p.Y < Side + 2 ? -1 : (int)((p.Y - Side - 4) / Side), at = line < 0 ? Math.Min(first - 1, col) : first + line * (first + 1) + col;
                    at = Math.Max(0, Math.Min((all ? order.Count : Math.Min(first, order.Count)) - 1, at)); int was = order.IndexOf(s); if (at == was) return;
                    order.RemoveAt(was); order.Insert(at, s); // the others make room at once
                    for (int n = Math.Min(at, was); n <= Math.Max(at, was); n++) { Border c; if (order[n] != s && cells.TryGetValue(order[n], out c)) put(c, spot(n), true); }
                };
                Action drop = () =>
                {
                    if (!down) return; down = false; if (!pulled) return;
                    Panel.SetZIndex(b, 0); b.Background = Has(i, s) ? Theme.Active : Brushes.Transparent; put(b, spot(order.IndexOf(s)), true);
                    Store.C.SignOrder = order.ToList(); Store.Save(); if (stashOpen && signRow != null) signRow.Child = SignFilter();
                };
                b.MouseLeftButtonUp += (o, e) => { e.Handled = true; if (!down) return; bool pick = !pulled && b.IsAncestorOf((DependencyObject)b.InputHitTest(e.GetPosition(b)) ?? field); drop(); down = false; b.ReleaseMouseCapture(); if (pick) { m.IsOpen = false; PutSign(i, s); } };
                b.LostMouseCapture += (o, e) => drop();
                field.Children.Add(b); put(b, spot(order.IndexOf(s)), false);
            };
            foreach (string s in order.Take(first).ToList()) add(s);
            if (order.Count > first)
            {
                Border more = null;
                more = Ui.Button("\uE710", "更多表情 · 按住可以拖动排序", () =>
                {
                    field.Children.Remove(more); all = true; int left = order.Count - first; field.Height = Side + 4 + (left + first) / (first + 1) * Side;
                    foreach (string s in order.Skip(first).ToList()) add(s);
                }, Side, 12);
                field.Children.Add(more); put(more, new Point(first * Side, 0), false);
            }
            var plain = new FrameworkElementFactory(typeof(ContentPresenter)); plain.SetValue(ContentPresenter.ContentSourceProperty, "Header");
            m.Items.Add(new MenuItem { Header = field, StaysOpenOnClick = true, Focusable = false, Template = new ControlTemplate(typeof(MenuItem)) { VisualTree = plain } });
            return m;
        }

        // Shown once something carries a sign: everything, what is not done yet, and one button per sign in use.
        FrameworkElement SignFilter()
        {
            var all = StashStore.Items; var used = all.Where(i => i.Signs != null).SelectMany(i => i.Signs).Distinct().ToList();
            if (used.Count == 0 && stashOnly == null) return null;
            var order = Emoji.Order(); used = used.OrderBy(s => { int n = order.IndexOf(s); return n < 0 ? 999 : n; }).ToList();
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            Action<string, FrameworkElement, string, string> add = (key, pic, text, tip) =>
            {
                bool on = stashOnly == key; var d = new StackPanel { Orientation = Orientation.Horizontal };
                if (pic != null) { pic.Margin = new Thickness(0, 0, 5, 0); d.Children.Add(pic); }
                d.Children.Add(Ui.Text(text, 11.5, on ? Theme.Text : Theme.Sub, on));
                var b = Ui.Hoverable(d, 8, on ? Theme.Active : null); b.Padding = new Thickness(8, 3, 8, 4); b.Margin = new Thickness(0, 0, 2, 0);
                if (tip != null) Ui.Tip(b, tip, PlacementMode.Bottom);
                Ui.Click(b, () => { if (on && key == null) return; Latest(); stashOnly = on ? null : key; ShowStash(); });
                row.Children.Add(b);
            };
            add(null, null, "全部", null);
            add("open", null, "未解决 " + all.Count(i => !Has(i, Emoji.Done)), "还没有打 ✔ 的");
            foreach (string s in used) add(s, Emoji.Show(s, 14), all.Count(i => Has(i, s)).ToString(), Emoji.Name(s) == s ? null : Emoji.Name(s));
            var sv = new ScrollViewer { Content = row, Margin = new Thickness(12, 0, 12, 6), HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
            sv.PreviewMouseWheel += (s, e) => { sv.ScrollToHorizontalOffset(sv.HorizontalOffset - e.Delta / 2.0); e.Handled = true; };
            return sv;
        }
    }
}
