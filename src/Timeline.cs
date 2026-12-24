using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace EdgeDock
{
    // One tick per entry, oldest on top. Ticks near the mouse grow; the one under it is previewed.
    public class Timeline : FrameworkElement
    {
        const double Column = 34, Right = 8;
        public List<StashItem> Items;
        public int First, Last;               // entries visible in the list right now
        public Action<int, double> Hover;     // entry and its height on the axis, -1 when the mouse has left
        public Action<int> Pick;
        int over = -1;
        static readonly Brush Red = Frozen(Color.FromRgb(0xD8, 0x55, 0x4C)); static Brush Frozen(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

        public Timeline() { Width = Column; Cursor = Cursors.Hand; }

        double Step { get { return Items.Count == 0 ? 10 : Math.Min(10, (ActualHeight - 16) / Items.Count); } }
        double Top { get { return (ActualHeight - Step * Items.Count) / 2; } }
        public double At(int i) { return Top + (i + 0.5) * Step; }

        public int Find(double y)
        {
            if (Items.Count == 0 || y < Top - 8 || y > Top + Step * Items.Count + 8) return -1;
            return Math.Max(0, Math.Min(Items.Count - 1, (int)Math.Floor((y - Top) / Step)));
        }

        public void Point(int i)
        {
            if (i == over) return;
            over = i; InvalidateVisual();
            if (Hover != null) Hover(i, i < 0 ? 0 : At(i));
        }

        protected override void OnMouseMove(MouseEventArgs e) { Point(Find(e.GetPosition(this).Y)); }
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            int i = Find(e.GetPosition(this).Y);
            e.Handled = true;
            if (i >= 0 && Pick != null) Pick(i);
        }

        protected override void OnRender(DrawingContext d)
        {
            d.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize)); // the gaps react to the mouse too
            double step = Step, thick = Math.Max(1, Math.Min(2, step * 0.5));
            for (int i = 0; i < Items.Count; i++)
            {
                bool mark = Items[i].Mark;
                bool open = Items[i].Signs != null && Items[i].Signs.Contains(Emoji.Open), done = Items[i].Signs != null && Items[i].Signs.Contains(Emoji.Done);
                double w = mark || open ? 12 : done ? 4 : 7;
                if (over >= 0)
                {
                    double far = Math.Abs(i - over) * Math.Max(step, 3) / 10; // tightly packed ticks share the bulge
                    w = Math.Max(w, 7 + 17 * Math.Exp(-far * far / 3.2));
                }
                Brush b = i == over ? Theme.Text : open ? Red : mark ? Theme.Accent : i >= First && i <= Last ? Theme.Sub : Theme.Track;
                d.DrawRectangle(b, null, new Rect(Column - Right - w, At(i) - thick / 2, w, thick));
            }
        }
    }
}
