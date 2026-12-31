using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace EdgeDock
{
    // 插件可以带一份自己的 WPF 界面：plugin.json 里写 "ui": { "assembly": "bin\\Xxx.dll", "type": "命名空间.类型名" }。
    // 界面显示在面板旁边打开的同一页里（设置页右侧的内容区，左边照常是分类），不新开窗口、不新增任务栏图标；
    // 界面打不开或出错时退回这个插件用 run 脚本输出的行。不带 ui 的插件完全不受影响。
    public interface IEmbeddedPluginUi
    {
        FrameworkElement CreateView(IPluginUiHost host);
    }

    public interface IPluginUiHost
    {
        string PluginId { get; }
        string PluginDirectory { get; } // 插件自己的文件夹，只读；改动里面的文件会被当成插件改动
        string DataDirectory { get; }   // data\plugin-data\<id>，可以写
        bool IsDark { get; }
        Color Background { get; }
        Color Card { get; }
        Color Hover { get; }
        Color Foreground { get; }
        Color SubText { get; }
        Color Accent { get; }
        Color Stroke { get; }
        double DpiScale { get; }
        double FontScale { get; }
        FontFamily FontFamily { get; }
        event Action ThemeChanged;      // 主题、字体、缩放或 DPI 变了；回调里请尽快返回
        void Close();                   // 关掉界面，回到这个插件的设置
    }

    // 宿主给插件界面用的小服务：只给颜色、字体、DPI、自己的数据目录和返回入口，不把宿主内部控件交出去。
    internal sealed class PluginUiHostService : IPluginUiHost
    {
        readonly PanelWindow owner; readonly Plugin plugin; string lastTheme;

        public PluginUiHostService(PanelWindow owner, Plugin plugin) { this.owner = owner; this.plugin = plugin; }

        public string PluginId { get { return plugin.Id; } }
        public string PluginDirectory { get { return plugin.Dir; } }
        public string DataDirectory
        {
            get
            {
                string dir = Plugins.Own(plugin.Id);
                try { Directory.CreateDirectory(dir); } catch (Exception e) { Util.Log(e); }
                return dir;
            }
        }
        public bool IsDark { get { return Theme.Dark; } }
        // 面板里的颜色有的带透明度（卡片、描边是在底色上叠出来的），给插件前先合成成实色，插件直接拿来画就行。
        public Color Background { get { return Theme.Back; } }
        public Color Card { get { return Over(Theme.Card, Background); } }
        public Color Hover { get { return Over(Theme.Hover, Background); } }
        public Color Foreground { get { return Theme.Fore; } }
        public Color SubText { get { return Over(Theme.Sub, Background); } }
        public Color Accent { get { return Theme.AccentColor; } }
        public Color Stroke { get { return Over(Theme.Stroke, Background); } }
        public double DpiScale { get { return owner.UiScale; } }
        public double FontScale { get { return Theme.FontScale; } }
        public FontFamily FontFamily { get { return Theme.Font ?? SystemFonts.MessageFontFamily; } }

        static Color Over(Brush b, Color ground)
        {
            var s = b as SolidColorBrush; if (s == null) return ground;
            Color c = s.Color; double a = c.A / 255.0;
            return Color.FromRgb((byte)Math.Round(c.R * a + ground.R * (1 - a)), (byte)Math.Round(c.G * a + ground.G * (1 - a)), (byte)Math.Round(c.B * a + ground.B * (1 - a)));
        }

        public event Action ThemeChanged;
        public void Close() { owner.Dispatcher.BeginInvoke(new Action(owner.BackToPluginSettings)); }

        string ThemeSignature()
        {
            return string.Join("|", new[] { IsDark ? "1" : "0", Background.ToString(), Card.ToString(), Hover.ToString(), Foreground.ToString(), SubText.ToString(), Accent.ToString(), Stroke.ToString(),
                FontScale.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture), DpiScale.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture), FontFamily.Source ?? "" });
        }
        internal void CheckTheme()
        {
            string sig = ThemeSignature();
            if (lastTheme == null) { lastTheme = sig; return; }
            if (sig == lastTheme) return;
            lastTheme = sig; var h = ThemeChanged; if (h == null) return;
            try { h(); } catch (Exception e) { Util.Log(e); }
        }
    }

    // 把插件程序集里的界面类型做成一个 FrameworkElement。只认插件文件夹里的 .dll；失败时抛异常，由调用方退回行列表。
    internal static class PluginUiLoader
    {
        internal static FrameworkElement Create(Plugin p, IPluginUiHost host, out object maker)
        {
            maker = null; object inst = null;
            try
            {
                if (!p.HasUi || p.UiAssembly == null || !File.Exists(p.UiAssembly)) throw new InvalidOperationException("找不到插件的界面文件");
                Assembly asm = Assembly.Load(File.ReadAllBytes(p.UiAssembly)); // 读成内存再加载：不锁住插件文件夹里的 dll
                Type type = asm.GetType(p.UiType, false);
                if (type == null) throw new InvalidOperationException("找不到界面类型 " + p.UiType);
                if (type.IsAbstract || type.GetConstructor(Type.EmptyTypes) == null) throw new InvalidOperationException("界面类型要有一个不带参数的构造函数：" + p.UiType);
                FrameworkElement view;
                if (typeof(IEmbeddedPluginUi).IsAssignableFrom(type))
                {
                    inst = Activator.CreateInstance(type); view = ((IEmbeddedPluginUi)inst).CreateView(host);
                }
                else if (typeof(FrameworkElement).IsAssignableFrom(type))
                {
                    view = (FrameworkElement)Activator.CreateInstance(type); if (view.DataContext == null) view.DataContext = host;
                }
                else throw new InvalidOperationException("界面类型要实现 EdgeDock.IEmbeddedPluginUi，或者是一个 WPF 界面元素：" + p.UiType);
                if (view == null) throw new InvalidOperationException("CreateView 返回了空界面");
                maker = inst; return view;
            }
            catch (Exception e)
            {
                var inner = e is TargetInvocationException && e.InnerException != null ? e.InnerException : e;
                var d = inst as IDisposable; if (d != null) try { d.Dispose(); } catch (Exception) { }
                throw inner;
            }
        }
    }

    public partial class PanelWindow
    {
        Plugin plugUi;                    // 正在显示哪个插件的界面（null：没在显示）
        FrameworkElement plugUiView;      // 建好一次的界面，翻页、重画时一直用它
        object plugUiOwner;               // IEmbeddedPluginUi 实例（可能同时实现 IDisposable）
        PluginUiHostService plugUiHost;
        ContentControl plugUiBox;         // 当前页面里装着插件界面的盒子
        string plugUiFaultSum, plugUiFault; // 这个版本的界面上次为什么没打开；同一个版本不再反复重试
        internal double UiScale { get { return K; } } // 面板当前一个单位是多少屏幕像素

        bool PluginUiAlive(Plugin p)
        {
            return p != null && p.HasUi && p.Fault == null && p.On && Plugins.All.Any(x => x.Id == p.Id && x.Sum == p.Sum && x.Fault == null && x.On);
        }

        // 从插件设置里点「打开界面」。不动别的状态，界面就在设置页右侧的内容区里。
        void OpenPluginUi(Plugin p)
        {
            if (p == null || !PluginUiAlive(p)) return;
            plugUi = p; plugUiFaultSum = null; plugUiFault = null; DropPluginUiView();
            settingsPage = PluginsAt; settingsScroll = 0; plugOpen = p.Id;
            ShowSettings();
        }

        // 点「返回插件设置」、按宿主的 Close()、或者关掉侧页时调用。
        internal void BackToPluginSettings()
        {
            if (plugUi == null) return;
            plugUi = null; plugUiFaultSum = null; plugUiFault = null; DropPluginUiView();
            if (!settingsOpen) return;
            settingsScroll = 0; ShowSettings();
        }

        // 插件被关掉、卸载、文件变了或者重新读取：界面跟着收起，回到插件设置页。
        void PluginsFreshForUi()
        {
            if (plugUi == null || PluginUiAlive(plugUi)) return;
            plugUi = null; plugUiFaultSum = null; plugUiFault = null; DropPluginUiView();
            if (settingsOpen) ShowSettings();
        }

        void DropPluginUiView()
        {
            var view = plugUiView; var maker = plugUiOwner;
            plugUiView = null; plugUiOwner = null; plugUiHost = null;
            if (plugUiBox != null) { try { plugUiBox.Content = null; } catch (Exception e) { Util.Log(e); } plugUiBox = null; }
            DisposeQuietly(view); if (!ReferenceEquals(maker, view)) DisposeQuietly(maker);
        }
        static void DisposeQuietly(object o)
        {
            var d = o as IDisposable; if (d == null) return;
            try { d.Dispose(); } catch (Exception e) { Util.Log(e); }
        }

        void EnsurePluginUiView(Plugin p)
        {
            var host = new PluginUiHostService(this, p);
            try { object maker; plugUiView = PluginUiLoader.Create(p, host, out maker); plugUiOwner = maker; plugUiHost = host; }
            catch (Exception e)
            {
                plugUiHost = null; plugUiFaultSum = p.Sum;
                plugUiFault = string.IsNullOrEmpty(e.Message) ? "界面打不开" : e.Message;
                Util.Log(e);
            }
        }

        // 设置页右侧的内容：插件的界面，或者打不开时的说明加行列表。
        FrameworkElement PluginUiBody(Plugin p)
        {
            if (plugUiView == null && !(plugUiFaultSum == p.Sum && plugUiFault != null)) EnsurePluginUiView(p);
            FrameworkElement content;
            if (plugUiView != null)
            {
                if (plugUiBox != null) { try { plugUiBox.Content = null; } catch (Exception e) { Util.Log(e); } }
                plugUiBox = new ContentControl { Content = plugUiView, Focusable = false, HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
                content = plugUiBox;
                if (plugUiHost != null) plugUiHost.CheckTheme();
            }
            else content = PluginUiFallback(p);
            return new Border { Margin = new Thickness(12, 0, 12, 12), Background = Brushes.Transparent, Child = content };
        }

        FrameworkElement PluginUiFallback(Plugin p)
        {
            var stack = new StackPanel { Margin = new Thickness(2, 4, 4, 8) };
            var note = Ui.Text("插件界面没有打开：" + (plugUiFault ?? "界面构造失败") + "\n下面先列出它的行。", 12, Theme.Sub);
            note.TextWrapping = TextWrapping.Wrap; note.TextTrimming = TextTrimming.None; note.VerticalAlignment = VerticalAlignment.Top;
            note.Margin = new Thickness(8, 2, 8, 10); stack.Children.Add(note);
            foreach (var x in p.Rows.Take(p.Most > 0 ? p.Most : 30))
            {
                var r = x; var line = new DockPanel { LastChildFill = true, MinHeight = 26 };
                if (r.Time != null) { var sub = Ui.Text(r.Time, 11.5, r.SubTint != null ? Theme.Ink(r.SubTint, Theme.Sub) : Theme.Sub); sub.Margin = new Thickness(10, 0, 6, 0); DockPanel.SetDock(sub, Dock.Right); line.Children.Add(sub); }
                line.Children.Add(Ui.Text(r.Title, 13, r.Tint != null ? Theme.Ink(r.Tint, Theme.Text) : Theme.Text));
                var b = Ui.Hoverable(line, 9); b.Padding = new Thickness(10, 6, 8, 7); b.Margin = new Thickness(0, 0, 0, 2);
                var open = r.Open; if (open != null) Ui.Click(b, () => { try { open(); } catch (Exception e) { Util.Log(e); } });
                stack.Children.Add(b);
            }
            if (p.Rows.Count == 0) { var none = Ui.Text("现在没有可以列出来的行。", 12, Theme.Sub); none.Margin = new Thickness(8, 4, 8, 4); stack.Children.Add(none); }
            return new ScrollViewer { Content = stack, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
        }
    }
}
