using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace EdgeDock
{
    // The soft shadow around the panel. It is blurred once in a small size; corners and edges of that picture are put
    // together for any size, because blurring a whole panel took longer than several frames.
    class Shade : FrameworkElement
    {
        static string made; static BitmapSource[] parts; static double corner;

        public Shade(double radius, double k, bool dark)
        {
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor); // edges are the same all along
            string key = radius + "|" + k + "|" + dark;
            if (made != key) { Make(radius, k, dark); made = key; }
        }

        static void Make(double radius, double k, bool dark)
        {
            int c = (int)Math.Ceiling((52 + radius) * k), size = 2 * c + 2; double s = size / k;
            corner = c / k;
            var b = new Border { CornerRadius = new CornerRadius(radius), Background = dark ? Brushes.Black : Brushes.Gray, Margin = new Thickness(24), Effect = new DropShadowEffect { BlurRadius = 24, ShadowDepth = 3, Opacity = 0.28, Direction = 270 } };
            // Only what lies outside the panel, so that a see-through panel does not show its own shadow.
            var cut = new Grid { Children = { b }, Clip = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(new Rect(-10, -10, s + 20, s + 20)), new RectangleGeometry(new Rect(23.8, 23.8, s - 47.6, s - 47.6), radius, radius)) };
            cut.Measure(new Size(s, s)); cut.Arrange(new Rect(0, 0, s, s)); cut.UpdateLayout();
            var all = new RenderTargetBitmap(size, size, 96 * k, 96 * k, PixelFormats.Pbgra32); all.Render(cut);
            int[] at = { 0, c, c + 2 }, len = { c, 2, c };
            parts = new BitmapSource[9];
            for (int i = 0; i < 9; i++) if (i != 4) { var p = new WriteableBitmap(new CroppedBitmap(all, new Int32Rect(at[i % 3], at[i / 3], len[i % 3], len[i / 3]))); p.Freeze(); parts[i] = p; }
        }

        protected override void OnRender(DrawingContext d)
        {
            double w = ActualWidth, h = ActualHeight, c = corner;
            if (w < 2 * c || h < 2 * c) return;
            double[] x = { 0, c, w - c }, y = { 0, c, h - c }, ww = { c, w - 2 * c, c }, hh = { c, h - 2 * c, c };
            for (int i = 0; i < 9; i++) if (i != 4) d.DrawImage(parts[i], new Rect(x[i % 3], y[i / 3], ww[i % 3], hh[i / 3]));
        }
    }

    class Taller : IValueConverter
    {
        public object Convert(object v, Type t, object p, CultureInfo c) { return (double)v + 48; }
        public object ConvertBack(object v, Type t, object p, CultureInfo c) { throw new NotSupportedException(); }
    }
}
