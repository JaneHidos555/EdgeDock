using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace EdgeDock
{
    // At the side: the programs and the open windows can be two pages, with a switch above them. The island has pages anyway.
    public partial class PanelWindow
    {
        static bool Split { get { return !Laid && Store.C.Split && !(Store.C.Hidden.Contains("apps") && Store.C.Hidden.Contains("sites")); } }
        // Cards without their frames: everything on one sheet, told apart by the room between.
        static bool Plain { get { return Deck && !Store.C.Boxes; } }
        FrameworkElement appsPage, winsPage; Grid splitTabs;

        FrameworkElement TwoPages(FrameworkElement programs, FrameworkElement list, FrameworkElement tray)
        {
            var d = new DockPanel(); DockPanel.SetDock(tray, Dock.Bottom); d.Children.Add(tray); d.Children.Add(Scroll(programs, true)); appsPage = d; winsPage = list;
            splitTabs = new Grid(); var bar = new Border { Child = splitTabs, Background = Theme.Well, CornerRadius = new CornerRadius(11), Padding = new Thickness(3), Margin = new Thickness(0, 0, 0, 8) };
            var body = new Grid(); body.Children.Add(appsPage); body.Children.Add(winsPage);
            var all = new DockPanel(); DockPanel.SetDock(bar, Dock.Top); all.Children.Add(bar); all.Children.Add(body); DrawSplit(); return all;
        }
        void DrawSplit()
        {
            bool wins = Store.C.SplitWins; appsPage.Visibility = wins ? Visibility.Collapsed : Visibility.Visible; winsPage.Visibility = wins ? Visibility.Visible : Visibility.Collapsed;
            splitTabs.Children.Clear(); var two = new UniformGrid { Columns = 2 }; splitTabs.Children.Add(two);
            foreach (bool x in new[] { false, true })
            {
                bool to = x, on = to == wins; var t = Ui.Text(to ? "窗口" : "应用", 12.5, on ? Theme.Text : Theme.Sub, on); t.HorizontalAlignment = HorizontalAlignment.Center;
                var b = Ui.Hoverable(t, 8, on ? Theme.Raised : null); b.Height = 28; b.Tag = to ? "split:wins" : "split:apps"; if (on) b.MouseEnter += (s, e) => b.Background = Theme.Raised;
                Ui.Click(b, () => GoSplit(to)); if (!on) RestOn(b, () => Store.C.SplitWins == to, () => GoSplit(to)); b.AllowDrop = true; b.DragOver += (s, e) => Spring((string)b.Tag, () => GoSplit(to)); b.DragLeave += (s, e) => Spring(null, null); two.Children.Add(b);
            }
        }
        void GoSplit(bool wins)
        {
            if (Store.C.SplitWins == wins) return; EndPeek(); Store.C.SplitWins = wins; Store.Save(); DrawSplit();
            if (Moves && shown) Arrive(wins ? winsPage : appsPage, 6, true, 180);
        }
    }
}
