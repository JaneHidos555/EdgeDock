using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using WF = System.Windows.Forms;

namespace EdgeDock
{
    // A slider in two looks: a thin line with a knob, or a thick bar with a symbol in it.
    public class Slide : FrameworkElement
    {
        public double Value; public bool Thick; public string Glyph = "";
        public Action<double, bool> Changed; // value, and whether the mouse was let go
        public double Step; // how much one notch of the wheel changes; 0 leaves the wheel to the page
        DateTime turned; public bool Dragging { get { return IsMouseCaptured || (DateTime.UtcNow - turned).TotalSeconds < 1.5; } }
        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            if (Step == 0) return;
            e.Handled = true; turned = DateTime.UtcNow; double was = Value;
            Set(Value + e.Delta / 120.0 * Step);
            if (Value != was && Changed != null) Changed(Value, true);
        }

        public Slide() { Height = 18; Cursor = Cursors.Hand; }
        public void Set(double v) { v = Math.Max(0, Math.Min(1, v)); if (v == Value) return; Value = v; InvalidateVisual(); }

        double Pad { get { return Thick ? 0 : 9; } }
        void Follow(MouseEventArgs e, bool done)
        {
            Set((e.GetPosition(this).X - Pad) / Math.Max(1, ActualWidth - 2 * Pad));
            if (Changed != null) Changed(Value, done);
        }
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { CaptureMouse(); Follow(e, false); e.Handled = true; }
        protected override void OnMouseMove(MouseEventArgs e) { if (IsMouseCaptured) Follow(e, false); }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { if (!IsMouseCaptured) return; ReleaseMouseCapture(); Follow(e, true); e.Handled = true; }

        protected override void OnRender(DrawingContext d)
        {
            double w = ActualWidth, h = ActualHeight, x = Pad + (w - 2 * Pad) * Value;
            d.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
            if (Thick)
            {
                d.PushClip(new RectangleGeometry(new Rect(0, 0, w, h), h / 2, h / 2));
                d.DrawRectangle(Theme.Track, null, new Rect(0, 0, w, h));
                d.DrawRoundedRectangle(Theme.Accent, null, new Rect(0, 0, Math.Max(h, x), h), h / 2, h / 2);
                d.Pop();
                var t = new FormattedText(Glyph, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(Theme.Icons, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), 13, Brushes.White);
                d.DrawText(t, new Point(9, (h - t.Height) / 2));
                return;
            }
            d.DrawRoundedRectangle(Theme.Track, null, new Rect(Pad, h / 2 - 2, w - 2 * Pad, 4), 2, 2);
            d.DrawRoundedRectangle(Theme.Accent, null, new Rect(Pad, h / 2 - 2, x - Pad, 4), 2, 2);
            d.DrawEllipse(Brushes.White, new Pen(Theme.Track, 1), new Point(x, h / 2), 8, 8);
            d.DrawEllipse(Theme.Accent, null, new Point(x, h / 2), 4.5, 4.5);
        }
    }

    public partial class PanelWindow
    {
        void AppearancePage(Panel p)
        {
            var c = Store.C;
            Action apply = () => { Store.Save(); Relayout(); };

            if (!Lean) LookSettings(p);
            Heading(p, "主题");
            var g = Group(p);
            Choice(g, "配色", new[] { "跟随系统", "浅色", "深色" }, c.Theme, i => { c.Theme = i; apply(); });
            Choice(g, "质感", new[] { "经典", "液态玻璃", "磨砂玻璃" }, c.Style, SetStyle);
            Range(g, "不透明度", Theme.Glass ? c.GlassOpacity : c.Opacity, 30, 100, Theme.Glass ? 70 : 100, v => v + "%", v => { if (Theme.Glass) c.GlassOpacity = v; else c.Opacity = v; apply(); });

            Heading(p, "颜色");
            g = Group(p);
            Swatch(g, "面板背景", c.Back, Theme.Back, v => { c.Back = v; apply(); });
            Swatch(g, "文字", c.Fore, Theme.Fore, v => { c.Fore = v; apply(); });
            Swatch(g, "强调色", c.Accent, Theme.AccentColor, v => { c.Accent = v; apply(); });

            Heading(p, "文字");
            g = Group(p);
            var font = Pill((string.IsNullOrEmpty(c.Font) ? "默认字体" : c.Font) + "  ⌄");
            Ui.Click(font, () => Pop(FontMenu(v => { c.Font = v; apply(); }), font));
            Line(g, "字体", font);
            Range(g, "字号", c.FontScale, 80, 130, 100, v => v + "%", v => { c.FontScale = v; apply(); });
            Choice(g, "字的边缘", Letters.Names, c.Letters, i => { c.Letters = i; apply(); }); var soft = Note("自动：缩放在 125% 以上的高分屏用柔和，普通屏幕用锐利。"); soft.Margin = new Thickness(9, 0, 9, 9); g.Children.Add(soft);

            Heading(p, "外观预设");
            g = Group(p);
            foreach (var x in c.Presets)
            {
                var r = x;
                var row = new StackPanel { Orientation = Orientation.Horizontal };
                var use = Pill("应用"); use.Margin = new Thickness(0, 0, 4, 0);
                Ui.Click(use, () => { int was = c.Style; r.Look.CopyTo(c); Store.Save(); if (c.Style != was) SetStyle(c.Style); else Relayout(); });
                row.Children.Add(use);
                row.Children.Add(Ui.Button("\uE711", "删除预设", () => { c.Presets.Remove(r); Changed(); }, 28, 11));
                Line(g, r.Name, row);
            }
            Link(g, "\uE74E", "把当前外观存成预设…", () => Held(() =>
            {
                var r = Ui.Ask("保存外观预设", new[] { "名称" }, new[] { "预设 " + (c.Presets.Count + 1) });
                if (r == null || r[0].Length == 0) return;
                var l = new Look(); c.CopyTo(l);
                c.Presets.RemoveAll(q => q.Name == r[0]); c.Presets.Add(new Preset { Name = r[0], Look = l });
                Changed();
            }));
            Link(g, "\uE72C", "恢复默认外观", () => { new Look().CopyTo(c); apply(); });
        }

        void SizePage(Panel p)
        {
            var c = Store.C;
            Action apply = () => { Store.Save(); Relayout(); };
            Heading(p, "大小");
            var g = Group(p);
            Range(g, "整体缩放", c.Zoom, 80, 130, 100, v => (v / 100.0).ToString("0.00") + "x", v => { c.Zoom = v; apply(); });
            if (Flat)
            {
                if (Isle) { Range(g, "小岛宽度", (int)IsleW, MinIsle, MaxIsle, MinIsle, v => v + "px", v => { c.IsleWidth = v; apply(); }); Range(g, "展开高度", c.IsleHeight > 0 ? c.IsleHeight : IsleLow - 1, IsleLow - 1, IsleTop, IsleLow - 1, v => v < IsleLow ? "自动" : v + "px", v => { c.IsleHeight = v < IsleLow ? 0 : v; apply(); }); }
            if (!Isle) Range(g, "面板宽度", FlatW, MinFlat, MaxFlat, FlatWDefault, v => v + "px", v => { c.FlatWidth = v; apply(); });
                if (!Isle) Range(g, "面板高度", FlatH, MinLow, MaxLow, FlatHDefault, v => v + "px", v => { c.FlatHeight = v; apply(); });
            }
            else Range(g, "面板宽度", (int)SideW, MinWide, MaxWide, 340, v => v + "px", v => { c.PanelWidth = v; apply(); });
            int high = Math.Max(MaxHigh, MinHigh + 1);
            Range(g, Flat ? "页面高度" : "面板高度", Math.Max(MinHigh, Math.Min(c.PanelHeight, high)), MinHigh, high, Math.Min(780, high), v => v >= high ? "撑满" : v + "px", v => { c.PanelHeight = v >= high ? 9999 : v; apply(); });
            Range(g, "暂存宽度", Math.Max(MinStash, Math.Min(MaxStash, c.StashWidth)), MinStash, MaxStash, StashDefault, v => v + "px", v => { c.StashWidth = v; apply(); });
            Range(g, "圆角", c.Radius, 0, 42, 22, v => v + "px", v => { c.Radius = v; apply(); });
            IconSizes(p);
        }

        static Border Pill(string text)
        {
            var b = Ui.Hoverable(Ui.Text(text, 12, Theme.Text), 9, Theme.Card);
            b.Padding = new Thickness(10, 3, 10, 4); b.BorderBrush = Theme.Line; b.BorderThickness = new Thickness(1);
            return b;
        }

        // A line with a value and a slider under it. The number follows the mouse, the change comes on release.
        static void Range(Panel g, string label, int value, int min, int max, int standard, Func<int, string> show, Action<int> set)
        {
            var right = new StackPanel { Orientation = Orientation.Horizontal };
            if (value != standard) right.Children.Add(Ui.Button("\uE7A7", "恢复默认", () => set(standard), 24, 11));
            var number = Ui.Text(show(value), 11.5, Theme.Sub); number.MinWidth = 34; number.TextAlignment = TextAlignment.Center;
            right.Children.Add(new Border { Child = number, CornerRadius = new CornerRadius(9), BorderBrush = Theme.Line, BorderThickness = new Thickness(1), Padding = new Thickness(7, 2, 7, 3) });
            Line(g, label, right);
            var s = new Slide { Value = (value - min) / (double)(max - min), Margin = new Thickness(1, -4, 1, 8) };
            s.Changed = (v, done) =>
            {
                int n = min + (int)Math.Round(v * (max - min));
                number.Text = show(n);
                if (done && n != value) set(n);
            };
            g.Children.Add(s);
        }

        void Swatch(Panel g, string label, string own, Color now, Action<string> set)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Background = Brushes.Transparent };
            if (!string.IsNullOrEmpty(own)) row.Children.Add(Ui.Button("\uE7A7", "恢复默认", () => set(""), 24, 11));
            string hex = "#" + now.R.ToString("X2") + now.G.ToString("X2") + now.B.ToString("X2");
            var name = Ui.Text(hex, 11.5, Theme.Sub); name.Margin = new Thickness(6, 0, 10, 0); row.Children.Add(name);
            var dot = new Border { Width = 24, Height = 24, CornerRadius = new CornerRadius(12), Background = new SolidColorBrush(now), BorderBrush = Theme.Track, BorderThickness = new Thickness(1), Cursor = Cursors.Hand };
            Ui.Click(dot, () => Held(() =>
            {
                using (var d = new WF.ColorDialog { FullOpen = true, Color = System.Drawing.Color.FromArgb(now.R, now.G, now.B) })
                {
                    Native.SetForegroundWindow(hwnd);
                    if (d.ShowDialog(new DialogOwner { Handle = hwnd }) == WF.DialogResult.OK) set("#" + d.Color.R.ToString("X2") + d.Color.G.ToString("X2") + d.Color.B.ToString("X2"));
                }
            }));
            row.Children.Add(dot);
            Line(g, label, row);
        }
        class DialogOwner : WF.IWin32Window { public IntPtr Handle { get; set; } }

        ContextMenu FontMenu(Action<string> set)
        {
            var m = Menu();
            m.Items.Add(Ui.Item("默认字体", () => set(""), string.IsNullOrEmpty(Store.C.Font)));
            var have = new HashSet<string>(System.Drawing.FontFamily.Families.Select(f => f.Name));
            foreach (string x in new[] { "微软雅黑", "Microsoft YaHei UI", "等线", "DengXian", "HarmonyOS Sans SC", "MiSans", "霞鹜文楷", "LXGW WenKai", "思源黑体", "Source Han Sans SC", "楷体", "KaiTi", "仿宋", "宋体" })
            {
                string f = x;
                if (have.Contains(f)) m.Items.Add(Ui.Item(f, () => set(f), Store.C.Font == f));
            }
            m.Items.Add(Ui.Item("其他字体…", () => Held(() =>
            {
                using (var d = new WF.FontDialog { ShowEffects = false })
                    try { if (d.ShowDialog(new DialogOwner { Handle = hwnd }) == WF.DialogResult.OK) set(d.Font.FontFamily.Name); }
                    catch (ArgumentException e) { Ui.Say("这个字体用不了：" + e.Message); }
            })));
            return m;
        }
    }
}
