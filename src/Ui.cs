using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace EdgeDock
{
    // Small building blocks shared by the panel and the flyout.
    public static class Ui
    {
        public static TextBlock Text(string s, double size, Brush b, bool bold = false)
        {
            return new TextBlock
            {
                Text = s, FontSize = size * Theme.FontScale, Foreground = b, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
                TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center
            };
        }

        public static TextBlock Glyph(string g, double size, Brush b)
        {
            return new TextBlock
            {
                Text = g, FontFamily = Theme.Icons, FontSize = size, Foreground = b,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            };
        }

        public static Image Img(double size)
        {
            var i = new Image { Width = size, Height = size, Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality);
            return i;
        }

        public static Border Hoverable(UIElement child, double radius, Brush normal = null)
        {
            var b = new Border { Child = child, CornerRadius = new CornerRadius(radius), Background = normal ?? Brushes.Transparent };
            if (normal != null && normal == Theme.Card) { b.BorderBrush = Theme.Stroke; b.BorderThickness = new Thickness(1); }
            b.MouseEnter += (s, e) => { if (b.Background != Theme.Active) b.Background = Theme.Hover; };
            b.MouseLeave += (s, e) => { if (b.Background == Theme.Hover) b.Background = normal ?? Brushes.Transparent; };
            return b;
        }

        public static Border Button(string glyph, string tip, Action click, double size = 30, double font = 14)
        {
            var b = Hoverable(Glyph(glyph, font, Theme.Text), 8);
            b.Width = b.Height = size;
            Tip(b, tip, PlacementMode.Bottom);
            Click(b, click);
            return b;
        }

        public static void Click(FrameworkElement e, Action a)
        {
            bool down = false;
            e.MouseLeftButtonDown += (s, x) => { down = true; x.Handled = true; };
            e.MouseLeave += (s, x) => down = false;
            e.MouseLeftButtonUp += (s, x) => { if (!down) return; down = false; x.Handled = true; a(); };
        }

        public static int Over; // the panel lies along the bottom (-1) or the top (1): previews go above or below it
        public static bool Flip; // the panel is at the right: what opens beside it goes to the left
        public static void Tip(FrameworkElement e, string text, PlacementMode place)
        {
            if (place == PlacementMode.Right && Flip) place = PlacementMode.Left;
            var t = new ToolTip { Placement = place, HasDropShadow = false, HorizontalOffset = place == PlacementMode.Right ? 8 : place == PlacementMode.Left ? -8 : 0 };
            var f = new FrameworkElementFactory(typeof(Border));
            f.SetValue(Border.BackgroundProperty, Theme.Tip);
            f.SetValue(Border.CornerRadiusProperty, new CornerRadius(10));
            f.SetValue(Border.PaddingProperty, new Thickness(11, 6, 11, 7));
            f.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            f.SetValue(Border.BorderBrushProperty, Theme.Hover);
            f.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
            t.Template = new ControlTemplate(typeof(ToolTip)) { VisualTree = f };
            t.Content = new TextBlock { Text = text, FontFamily = Theme.Font, FontSize = 12.5 * Theme.FontScale, Foreground = Theme.Text, MaxWidth = 300, TextWrapping = TextWrapping.Wrap };
            e.ToolTip = t;
            ToolTipService.SetInitialShowDelay(e, 200);
            ToolTipService.SetBetweenShowDelay(e, 100);
            ToolTipService.SetShowDuration(e, 20000);
        }

        public static MenuItem Item(string text, Action a, bool check = false)
        {
            var m = new MenuItem { Header = text, IsChecked = check };
            if (a != null) m.Click += (s, e) => a();
            return m;
        }

        public static MenuItem Item(string glyph, string text, Action a)
        {
            var d = new StackPanel { Orientation = Orientation.Horizontal }; var g = Glyph(glyph, 15, Theme.Text); g.Width = 20; g.Margin = new Thickness(0, 0, 10, 0); d.Children.Add(g);
            d.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
            var m = new MenuItem { Header = d }; m.Click += (s, e) => a(); return m;
        }

        // A window of our own in the look of the panel. The last button is the default one.
        public static Window Dialog(string title, UIElement content, params Button[] buttons)
        {
            var w = new Window
            {
                Title = title, Width = 408, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize, WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent,
                FontFamily = Theme.Font, Foreground = Theme.Text, WindowStartupLocation = WindowStartupLocation.CenterScreen, Topmost = true, ShowInTaskbar = false
            };
            w.Resources.MergedDictionaries.Add(Theme.Looks);
            var p = new StackPanel { Margin = new Thickness(20, 16, 20, 18) };
            var head = Text(title, 15, Theme.Text, true); head.Margin = new Thickness(0, 0, 0, 12); p.Children.Add(head);
            p.Children.Add(content);
            var bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
            foreach (var b in buttons) { b.Height = 34; b.MinWidth = 84; b.Margin = new Thickness(8, 0, 0, 0); bar.Children.Add(b); }
            p.Children.Add(bar);
            var back = new SolidColorBrush(Theme.Dark ? Color.FromRgb(0x2A, 0x2A, 0x2E) : Color.FromRgb(0xFC, 0xFB, 0xF9));
            var g = new Grid { Margin = new Thickness(14) };
            // The shadow lies behind, on a plate of its own, so that the text stays sharp.
            g.Children.Add(new Border { Background = back, CornerRadius = new CornerRadius(16), Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 14, ShadowDepth = 2, Direction = 270, Opacity = 0.28 } });
            g.Children.Add(new Border { Background = back, BorderBrush = Theme.Track, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(16), Child = p });
            g.MouseLeftButtonDown += (s, e) => { if (e.ButtonState == MouseButtonState.Pressed) w.DragMove(); };
            w.Content = g;
            w.Loaded += (s, e) => w.Activate();
            return w;
        }

        static TextBlock Body(string s) { return new TextBlock { Text = s, FontSize = 13 * Theme.FontScale, LineHeight = 21 * Theme.FontScale, TextWrapping = TextWrapping.Wrap, Foreground = Theme.Text }; }

        public static void Say(string text)
        {
            var a = Application.Current;
            if (a == null || !a.Dispatcher.CheckAccess()) { MessageBox.Show(text, "Portside"); return; }
            var ok = new Button { Content = "知道了", IsDefault = true, IsCancel = true };
            var w = Dialog("Portside", Body(text), ok);
            ok.Click += (s, e) => w.DialogResult = true;
            w.ShowDialog();
        }

        // Enter does not go ahead here: it is only asked about things that cannot be undone.
        public static bool Sure(string title, string text, string go)
        {
            var yes = new Button { Content = go, Foreground = Theme.Dark ? Brushes.Salmon : Brushes.Firebrick }; var no = new Button { Content = "取消", IsDefault = true, IsCancel = true };
            var w = Dialog(title, Body(text), yes, no);
            yes.Click += (s, e) => w.DialogResult = true;
            return w.ShowDialog() == true;
        }

        // Asks for one or two lines of text. Returns null when cancelled.
        public static string[] Ask(string title, string[] labels, string[] values, int mark = -1) // mark: only so much of the first line is selected
        {
            var p = new StackPanel();
            var boxes = new TextBox[labels.Length];
            for (int i = 0; i < labels.Length; i++)
            {
                p.Children.Add(new TextBlock { Text = labels[i], FontSize = 12.5 * Theme.FontScale, Foreground = Theme.Sub, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(1, i == 0 ? 0 : 12, 0, 6) });
                p.Children.Add(boxes[i] = new TextBox { Text = values[i] });
            }
            var ok = new Button { Content = "确定", IsDefault = true };
            var no = new Button { Content = "取消", IsCancel = true };
            var w = Dialog(title, p, no, ok);
            ok.Click += (s, e) => w.DialogResult = true;
            w.Loaded += (s, e) => { boxes[0].Focus(); if (mark < 0) boxes[0].SelectAll(); else boxes[0].Select(0, Math.Min(mark, boxes[0].Text.Length)); };
            if (w.ShowDialog() != true) return null;
            var r = new string[boxes.Length];
            for (int i = 0; i < r.Length; i++) r[i] = boxes[i].Text.Trim();
            return r;
        }
    }
}
