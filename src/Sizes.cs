using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace EdgeDock
{
    // How large the icons are, each kind for itself.
    public partial class PanelWindow
    {
        static int Between(int v, int a, int b) { return Math.Max(a, Math.Min(b, v)); }
        static double ShelfPx { get { int n = Between(Store.C.ShelfSize, 26, 54); return Board ? Math.Min(40, Math.Round(n * 32 / 42.0)) : n; } }
        static double TilePx { get { return Between(Store.C.TileSize, 18, 48); } }
        static double FilePx { get { return Between(Store.C.FileSize, 32, 110); } }
        static double TrayPx { get { return Between(Store.C.TraySize, 13, 30); } }
        internal static double StripBy { get { return Between(Store.C.StripSize, 70, 180) / 100.0; } }
        // The room between them. Part of it belongs to the button, the rest lies outside of it.
        static double ShelfGap { get { return Between(Store.C.ShelfGap, 4, 40); } }
        static double TileGap { get { return Between(Store.C.TileGap, 6, 32); } }
        static double TrayGap { get { return Between(Store.C.TrayGap, 3, 26); } }
        static double ShelfIn { get { return Math.Min(12, Math.Round(ShelfGap * 2 / 3)); } }
        static double ShelfTall(double px) { return Labelled ? px + 16 + Math.Round(ShelfIn / 2) : px + ShelfIn; }
        static Thickness ShelfOut
        {
            get
            {
                double m = ShelfGap - ShelfIn, wide = Math.Max(0, 3 + Math.Round((ShelfGap - 18) / 2)), top = Math.Floor(m / 3);
                return Slender ? new Thickness(1, 0, 3, Math.Max(0, Math.Round((ShelfGap - 18) / 2))) : Lies ? new Thickness(1, 0, wide, 0) : new Thickness(0, top, 0, m - top);
            }
        }
        static double ShelfWide { get { return Math.Max(Labelled ? 62 : ShelfPx + 8, (Pole ? 72 : 76) + (ShelfGap - 18) * 1.4); } } // on the island

        // The buttons of the panel itself. The bar of the island is only so high.
        static double ToolBy { get { return Math.Min(Isle ? 1.08 : 1.25, Between(Store.C.ToolSize, 70, 125) / 100.0); } }
        static void Tool(FrameworkElement e) { if (e != null && ToolBy != 1) e.LayoutTransform = new ScaleTransform(ToolBy, ToolBy); }

        void IconSizes(Panel p)
        {
            var c = Store.C; Action apply = () => { Store.Save(); Relayout(); }; Func<int, string> px = v => v + "px", part = v => v + "%";
            Heading(p, "图标大小"); var g = Group(p);
            Range(g, "文件架", Between(c.ShelfSize, 26, 54), 26, 54, 42, px, v => { c.ShelfSize = v; apply(); });
            Range(g, "应用和网站", (int)TilePx, 18, 48, 28, px, v => { c.TileSize = v; apply(); });
            Range(g, "文件夹里的文件", (int)FilePx, 32, 110, 60, px, v => { c.FileSize = v; apply(); });
            Range(g, "托盘图标", (int)TrayPx, 13, 30, 17, px, v => { c.TraySize = v; apply(); });
            Range(g, "暂存、搜索、设置等按钮", Between(c.ToolSize, 70, 125), 70, 125, 100, part, v => { c.ToolSize = v; apply(); });
            StripRange(g);

            Heading(p, "紧凑程度"); g = Group(p); var sets = new[] { new[] { 9, 8, 6 }, new[] { 18, 14, 11 }, new[] { 28, 22, 18 } };
            Choice(g, "一起调", new[] { "紧凑", "标准", "宽松" }, Array.FindIndex(sets, s => s[0] == c.ShelfGap && s[1] == c.TileGap && s[2] == c.TrayGap), i => { c.ShelfGap = sets[i][0]; c.TileGap = sets[i][1]; c.TrayGap = sets[i][2]; apply(); });
            Range(g, "文件架间距", (int)ShelfGap, 4, 40, 18, px, v => { c.ShelfGap = v; apply(); });
            Range(g, "应用和网站间距", (int)TileGap, 6, 32, 14, px, v => { c.TileGap = v; apply(); });
            Range(g, "托盘图标间距", (int)TrayGap, 3, 26, 11, px, v => { c.TrayGap = v; apply(); });
        }
        void StripRange(Panel g)
        {
            Range(g, "窗口旁边的小图标条", Between(Store.C.StripSize, 70, 180), 70, 180, 100, v => v + "%", v => { Store.C.StripSize = v; Store.Save(); if (lightStrip != null) lightStrip.Use(lightStrip.Team); StripChanged(); ShowSettings(); });
        }
    }
}
