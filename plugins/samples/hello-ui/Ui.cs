using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using EdgeDock;

namespace HelloUi
{
    // 最小示例：只引用宿主给出的 IPluginUiHost，不碰 Portside 内部控件。
    // 编译时引用 Portside.exe（程序集名是 EdgeDock），目标框架 .NET Framework 4.8。
    public sealed class PluginView : IEmbeddedPluginUi
    {
        public FrameworkElement CreateView(IPluginUiHost host) { return new HelloPanel(host); }
    }

    // 一块跟着宿主主题、字体和缩放走的卡片：点按钮计数，点「完成」让宿主回到插件设置。
    public sealed class HelloPanel : Border, IDisposable
    {
        readonly IPluginUiHost host;
        readonly TextBlock title, sub, countText, dataText;
        int count;

        public HelloPanel(IPluginUiHost host)
        {
            this.host = host;
            CornerRadius = new CornerRadius(14);
            Padding = new Thickness(16, 14, 16, 14);
            BorderThickness = new Thickness(1);
            var stack = new StackPanel();
            title = new TextBlock { Text = "你好，" + host.PluginId, FontSize = 18 * host.FontScale, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
            sub = Text("这是插件自己的 WPF 界面，画在 Portside 原来的面板里，没有另开窗口。", 12, false);
            sub.TextWrapping = TextWrapping.Wrap; sub.Margin = new Thickness(0, 4, 0, 12);
            countText = Text("点了 0 下", 13, true);
            var click = Button("点我一下", () => { count++; countText.Text = "点了 " + count + " 下"; });
            var close = Button("完成，回到插件设置", () => host.Close());
            dataText = Text("数据目录：" + host.DataDirectory, 11.5, false);
            dataText.TextWrapping = TextWrapping.Wrap; dataText.Margin = new Thickness(0, 12, 0, 0);
            stack.Children.Add(title); stack.Children.Add(sub); stack.Children.Add(countText);
            stack.Children.Add(click); stack.Children.Add(close); stack.Children.Add(dataText);
            Child = stack;
            ApplyTheme();
            host.ThemeChanged += ApplyTheme;
        }

        TextBlock Text(string s, double size, bool strong)
        {
            return new TextBlock { Text = s, FontSize = size * host.FontScale, FontWeight = strong ? FontWeights.SemiBold : FontWeights.Normal, TextTrimming = TextTrimming.CharacterEllipsis };
        }

        Button Button(string text, Action click)
        {
            var b = new Button { Content = text, FontSize = 13 * host.FontScale, Margin = new Thickness(0, 8, 0, 0), Padding = new Thickness(14, 7, 14, 8), BorderThickness = new Thickness(0), HorizontalAlignment = HorizontalAlignment.Left };
            b.Click += (s, e) => { try { click(); } catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); } };
            return b;
        }

        // 宿主主题、字体或缩放变了：只换颜色和字体，不重建界面。
        void ApplyTheme()
        {
            Background = Solid(host.Card); BorderBrush = Solid(host.Stroke);
            TextElement.SetFontFamily(this, host.FontFamily); TextElement.SetFontSize(this, 13 * host.FontScale);
            title.Foreground = Solid(host.Foreground); sub.Foreground = Solid(host.SubText);
            countText.Foreground = Solid(host.Accent); dataText.Foreground = Solid(host.SubText);
            foreach (var b in FindButtons(Child)) { b.Foreground = Solid(host.Foreground); b.Background = Solid(host.Hover); b.FontFamily = host.FontFamily; }
        }

        static System.Collections.Generic.IEnumerable<Button> FindButtons(object o)
        {
            var p = o as Panel; if (p == null) yield break;
            foreach (object c in p.Children) { var b = c as Button; if (b != null) yield return b; }
        }

        static Brush Solid(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

        public void Dispose() { host.ThemeChanged -= ApplyTheme; }
    }
}
