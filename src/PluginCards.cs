using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace EdgeDock
{
    // The page of the plugins: one card each, those that are installed first.
    public partial class PanelWindow
    {
        static readonly string[] Tones = { "#C96A4B", "#2F8F83", "#3F78B5", "#C4577A", "#B7853A", "#5B8C4E", "#5C6B7A" };
        static Color ToneOf(string own, string icon, string id)
        {
            Color c; if (own != null && Theme.TryColor(own, out c)) return c;
            if (icon != null) try { return Blend(icon); } catch (Exception) { }
            int n = 0; foreach (char x in id ?? "") n = (n * 31 + x) & 0xFFFF; Theme.TryColor(Tones[n % Tones.Length], out c); return c;
        }
        // The colour a picture has on the whole; its lively parts count for more.
        static Color Blend(string file)
        {
            BitmapSource b; using (var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) b = BitmapDecoder.Create(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames.OrderByDescending(f => f.PixelWidth).First();
            b = new FormatConvertedBitmap(new TransformedBitmap(b, new ScaleTransform(16.0 / b.PixelWidth, 16.0 / b.PixelHeight)), PixelFormats.Bgra32, null, 0);
            int w = b.PixelWidth, h = b.PixelHeight; var p = new byte[w * h * 4]; b.CopyPixels(p, w * 4, 0); double r = 0, g = 0, l = 0, all = 0;
            for (int i = 0; i < p.Length; i += 4) { double k = p[i + 3] / 255.0 * (0.02 + (Math.Max(p[i], Math.Max(p[i + 1], p[i + 2])) - Math.Min(p[i], Math.Min(p[i + 1], p[i + 2]))) / 255.0); l += p[i] * k; g += p[i + 1] * k; r += p[i + 2] * k; all += k; }
            if (all < 0.5) throw new InvalidDataException(); return Color.FromRgb((byte)(r / all), (byte)(g / all), (byte)(l / all));
        }
        static Color Toward(Color c, byte v, double k) { return Color.FromRgb((byte)(c.R + (v - c.R) * k), (byte)(c.G + (v - c.G) * k), (byte)(c.B + (v - c.B) * k)); }
        static Color Thin(Color c, double a) { return Color.FromArgb((byte)(255 * a), c.R, c.G, c.B); }

        static FrameworkElement CardFace(string icon, string glyph, Color tone, bool runs, ImageSource picture = null)
        {
            var g = new Grid { Width = 48, Height = 47, HorizontalAlignment = HorizontalAlignment.Left };
            FrameworkElement f; if (icon != null || picture != null) { var i = Ui.Img(44); if (icon != null) Icons.Shell(i, icon); else i.Source = picture; f = i; }
            else
            {
                f = SoftFace(glyph, tone, 44);
            }
            f.HorizontalAlignment = HorizontalAlignment.Left; f.VerticalAlignment = VerticalAlignment.Top; g.Children.Add(f);
            if (runs)
            {
                var tick = Ui.Glyph("\uE73E", 8, Brushes.White); tick.HorizontalAlignment = HorizontalAlignment.Center; tick.VerticalAlignment = VerticalAlignment.Center;
                g.Children.Add(new Border { Width = 17, Height = 17, CornerRadius = new CornerRadius(8.5), Background = new SolidColorBrush(Color.FromRgb(0x2E, 0xA0, 0x57)), BorderBrush = Brushes.White, BorderThickness = new Thickness(1.5), Child = tick, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom });
            }
            return g;
        }

        // No picture of its own: its sign on a light ground of the same colour, like a sheet of paper.
        static Border SoftFace(string glyph, Color tone, double size)
        {
            var s = Ui.Glyph(glyph, Math.Round(size * 0.5), new SolidColorBrush(Theme.Dark ? Toward(tone, 255, 0.45) : Toward(tone, 0, 0.12))); s.HorizontalAlignment = HorizontalAlignment.Center; s.VerticalAlignment = VerticalAlignment.Center;
            var up = Theme.Dark ? Toward(tone, 30, 0.62) : Toward(tone, 255, 0.92); var low = Theme.Dark ? Toward(tone, 30, 0.72) : Toward(tone, 255, 0.76);
            return new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size * 0.24), Background = new LinearGradientBrush(up, low, 90), BorderBrush = new SolidColorBrush(Thin(tone, 0.14)), BorderThickness = new Thickness(size > 30 ? 1 : 0), Child = s };
        }

        static Border Pill(string text, Action a)
        {
            var c = Theme.AccentColor; var t = Ui.Text(text, 12, a == null ? Theme.Sub : Theme.Accent, a != null); var b = a == null ? new Border { Child = t, Background = Theme.Well } : Ui.Hoverable(t, 13, new SolidColorBrush(Thin(c, Theme.Dark ? 0.26 : 0.14)));
            b.CornerRadius = new CornerRadius(13); b.Padding = new Thickness(a == null ? 9 : 15, 4, a == null ? 9 : 15, 5); b.VerticalAlignment = VerticalAlignment.Center; if (a != null) Ui.Click(b, a); return b;
        }

        static Border PluginCard(FrameworkElement face, Color tone, string name, string author, string version, string about, FrameworkElement foot, bool open)
        {
            var p = new DockPanel { LastChildFill = true };
            var head = new DockPanel(); face.Margin = new Thickness(0, 0, 7, 0); head.Children.Add(face);
            var n = Ui.Text(name, 13.5, Theme.Text, true); n.TextTrimming = TextTrimming.None; n.TextWrapping = TextWrapping.Wrap; n.MaxHeight = 38 * Theme.FontScale; n.VerticalAlignment = VerticalAlignment.Center; head.Children.Add(n);
            DockPanel.SetDock(head, Dock.Top); p.Children.Add(head); DockPanel.SetDock(foot, Dock.Bottom); p.Children.Add(foot);
            var by = new DockPanel { Margin = new Thickness(0, 8, 0, 0), Height = 18 };
            if (author != null)
            {
                var first = Ui.Text(author.Substring(0, char.IsHighSurrogate(author[0]) && author.Length > 1 ? 2 : 1).ToUpperInvariant(), 9, new SolidColorBrush(Theme.Dark ? Toward(tone, 255, 0.5) : Toward(tone, 0, 0.2)), true); first.HorizontalAlignment = HorizontalAlignment.Center; first.VerticalAlignment = VerticalAlignment.Center;
                by.Children.Add(new Border { Width = 17, Height = 17, CornerRadius = new CornerRadius(8.5), Background = new SolidColorBrush(Thin(tone, 0.22)), Child = first, Margin = new Thickness(0, 0, 6, 0) });
            }
            by.Children.Add(Ui.Text(string.Join(" · ", new[] { author, version }.Where(x => x != null)), 11.5, Theme.Sub)); DockPanel.SetDock(by, Dock.Top); p.Children.Add(by);
            var t = Note(about ?? ""); t.Margin = new Thickness(0, 7, 0, 0); t.Height = 35 * Theme.FontScale; t.TextTrimming = TextTrimming.CharacterEllipsis; t.VerticalAlignment = VerticalAlignment.Top; p.Children.Add(t);
            if (!string.IsNullOrEmpty(about)) Ui.Tip(t, about, System.Windows.Controls.Primitives.PlacementMode.Top);
            // A breath of the colour of its icon.
            var under = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0.75, 1) }; under.GradientStops.Add(new GradientStop(Thin(tone, Theme.Dark ? 0.26 : 0.17), 0)); under.GradientStops.Add(new GradientStop(Thin(tone, 0.02), 0.62));
            var inner = new Border { CornerRadius = new CornerRadius(14), Background = under, Padding = new Thickness(12, 12, 10, 11), Child = p };
            return new Border { CornerRadius = new CornerRadius(15), Background = Theme.Card, BorderBrush = open ? Theme.Accent : Theme.Stroke, BorderThickness = new Thickness(1), Child = inner, Tag = "plugin-card" };
        }

        void PluginsPage(Panel p)
        {
            var intro = Note("装上后会出现在面板里。关掉只是停用，设置会留着。"); intro.Margin = new Thickness(6, 4, 6, 10); p.Children.Add(intro);
            if (offers == null && !offering && offerNote == null) SeekPlugins();
            var grid = new Grid(); grid.ColumnDefinitions.Add(new ColumnDefinition()); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) }); grid.ColumnDefinitions.Add(new ColumnDefinition()); p.Children.Add(grid);
            int at = 0; Plugin wide = null;
            Action unfold = () =>
            {
                if (wide == null) return; var it = wide; wide = null;
                var s = new StackPanel(); var head = new DockPanel { Margin = new Thickness(9, 4, 4, 2) }; var shut = Ui.Button("\uE70E", "收起设置", () => { plugOpen = null; ShowSettings(); }, 26, 10); DockPanel.SetDock(shut, Dock.Right); head.Children.Add(shut); head.Children.Add(Ui.Text(it.Name + " · 设置", 12.5, Theme.Sub, true)); s.Children.Add(head);
                var own = new StackPanel(); s.Children.Add(own); PluginChoices(own, it);
                var box = new Border { Background = Theme.Card, BorderBrush = Theme.Accent, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14), Padding = new Thickness(4), Margin = new Thickness(0, 0, 0, 10), Child = s, Tag = "plugin-settings" };
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); Grid.SetRow(box, grid.RowDefinitions.Count - 1); Grid.SetColumnSpan(box, 3); grid.Children.Add(box);
            };
            Action<Border> add = b =>
            {
                if (at % 2 == 0) { unfold(); grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); }
                b.Margin = new Thickness(0, 0, 0, 10); Grid.SetRow(b, grid.RowDefinitions.Count - 1); Grid.SetColumn(b, at % 2 * 2); grid.Children.Add(b); at++;
            };
            foreach (var x in Plugins.All)
            {
                var it = x; bool open = it.Fault == null && plugOpen == it.Id; var tone = ToneOf(it.Tone, it.Icon, it.Id); var foot = new DockPanel { Margin = new Thickness(0, 11, 0, 0), Height = 28, LastChildFill = false };
                var offer = offers == null || it.Fault != null ? null : offers.FirstOrDefault(q => q.Id == it.Id && Later(q.Version, it.Version));
                if (it.Fault != null) foot.Children.Add(Pill("删除", () => DropPlugin(it)));
                else
                {
                    var sw = Knob(it.On); sw.Cursor = Cursors.Hand; sw.Tag = "plugin-switch"; sw.VerticalAlignment = VerticalAlignment.Center; Ui.Click(sw, () => { bool on = !it.On; if (on && !AllowPlugin(it)) return; Plugins.Switch(it, on); ShowSettings(); }); foot.Children.Add(sw);
                    var set = Ui.Button("\uE9E9", open ? "收起设置" : "这个插件的设置", () => { plugOpen = open ? null : it.Id; ShowSettings(); }, 28, 13); set.Tag = "plugin-gear"; set.Margin = new Thickness(3, 0, 0, 0); if (open) set.Background = Theme.Active; foot.Children.Add(set);
                    var state = offer != null ? Pill("更新", () => TakePlugin(() => Plugins.Fetch(offer), offer.Id, offer.Inside)) : it.HasUi && it.On ? Pill("打开界面", () => OpenPluginUi(it)) : Pill("已安装", null); DockPanel.SetDock(state, Dock.Right); foot.Children.Add(state);
                }
                add(PluginCard(CardFace(it.Icon, it.Fault != null ? "\uE7BA" : it.Glyph, tone, it.On), tone, it.Name, it.Author, it.Version, it.Fault != null ? "用不了：" + it.Fault : it.Changed ? "文件有变化，要重新打开才会运行。" : it.About, foot, open));
                if (open) wide = it;
            }
            if (offers != null) foreach (var x in offers.Where(q => !Plugins.All.Any(y => y.Id == q.Id && y.Fault == null)))
            {
                var o = x; var tone = ToneOf(o.Tone, null, o.Id); var foot = new DockPanel { Margin = new Thickness(0, 11, 0, 0), Height = 28, LastChildFill = false }; foot.Children.Add(Pill("安装", () => TakePlugin(() => Plugins.Fetch(o), o.Id, o.Inside)));
                add(PluginCard(CardFace(null, o.Glyph ?? "\uEA86", tone, false, o.Face), tone, o.Name, o.Author, o.Version, o.About, foot, false));
            }
            unfold();
            string say = offering ? "正在读取社区里的插件…" : offerNote ?? (at == 0 ? "还没有插件。" : null);
            if (say != null) { var t = Note(say); t.Margin = new Thickness(6, 2, 6, 10); p.Children.Add(t); }

            var g = Group(p);
            Link(g, "\uE8B7", "从压缩包安装…", () => Held(() =>
            {
                var d = new Microsoft.Win32.OpenFileDialog { Title = "选择插件压缩包", Filter = "插件压缩包|*.zip" }; if (d.ShowDialog(this) == true) TakePlugin(() => d.FileName, null);
            }));
            Link(g, "\uE838", "打开插件文件夹", () => { Directory.CreateDirectory(Plugins.Home); Util.Start(Plugins.Home); });
            Link(g, "\uE72C", "重新读取", () => { Plugins.Scan(); SeekPlugins(); ShowSettings(); });
            Link(g, "\uE943", "自己做一个插件", () => Util.Start(Plugins.Guide));
            var warn = Note(Stranger); warn.Margin = new Thickness(6, 10, 6, 0); p.Children.Add(warn);
        }
        internal static bool Later(string a, string b)
        {
            Version x, y; if (a == null || a == b) return false; return Version.TryParse(a, out x) && Version.TryParse(b ?? "", out y) ? x > y : true;
        }
    }
}
