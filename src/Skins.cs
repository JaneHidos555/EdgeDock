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
    // Own looks for things on the shelf, so that one folder can be told from the next: a colour, a sign or a picture.
    public partial class PanelWindow
    {
        ShelfItem skinFor; // whose look the flyout is showing
        static readonly string[] Tints = { "#F5B83D", "#F2874B", "#E5605E", "#E67FA5", "#9C7BD8", "#5B8DEF", "#38A9C9", "#3FAE7A", "#8DB84A", "#A98467", "#7D8794", "#3B3F46" };
        static readonly string[] Signs = { "\uE8A5", "\uE82D", "\uE7BE", "\uE70F", "\uE8B9", "\uE714", "\uE8D6", "\uE943", "\uE896", "\uE74E", "\uE821", "\uE80F", "\uE77B", "\uE716", "\uE8BD", "\uE715", "\uE787", "\uE734", "\uEB51", "\uE7FC", "\uE719", "\uE9D9", "\uE8C7", "\uE72E" };

        // Programs can have such a look too. Only a colour: their own icon on a coloured plate, so that three alike can be told apart.
        static bool IsApp(ShelfItem it) { return Store.C.Faces.ContainsValue(it); }
        FrameworkElement AppFace(string key, string icon, double size)
        {
            ShelfItem it;
            if (key != null && Store.C.Faces.TryGetValue(key, out it) && Dressed(it)) return Face(it, size);
            var i = Ui.Img(size); Icons.Shell(i, icon); return i;
        }
        void DressApp(string key, string icon, string name)
        {
            foreach (string k in Store.C.Faces.Where(x => !Dressed(x.Value)).Select(x => x.Key).ToList()) Store.C.Faces.Remove(k); // looked at, but nothing chosen
            ShelfItem it;
            if (!Store.C.Faces.TryGetValue(key, out it)) Store.C.Faces[key] = it = new ShelfItem();
            it.Path = icon; it.Name = name; ShowSkin(it);
        }
        static readonly System.Collections.Generic.Dictionary<string, ImageSource> ownPictures = new System.Collections.Generic.Dictionary<string, ImageSource>();

        static bool Dressed(ShelfItem it) { return it.Tint != null || it.Sign != null || PictureOf(it) != null; }
        static string PictureOf(ShelfItem it) { return it.Picture == null ? null : System.IO.Path.Combine(Store.Dir, "icons", it.Picture); }

        FrameworkElement Face(ShelfItem it, double size)
        {
            string pic = PictureOf(it);
            if (pic != null)
            {
                ImageSource src;
                if (!ownPictures.TryGetValue(pic, out src)) ownPictures[pic] = src = File.Exists(pic) ? Icons.Decode(File.ReadAllBytes(pic)) : null; // the list is drawn often
                if (src != null)
                    return new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size * 0.22), Background = new ImageBrush(src) { Stretch = Stretch.UniformToFill } };
            }
            if (it.Tint == null && it.Sign == null)
            {
                if (!it.IsGroup) { var i = Ui.Img(size); Icons.Shell(i, it.Path); return i; }
                if (it.Items.Count == 0) return Ui.Glyph("\uE8B7", 22, Theme.Sub);
                var u = new System.Windows.Controls.Primitives.UniformGrid { Rows = 2, Columns = 2, Width = size, Height = size };
                foreach (string p in it.Items.Take(4)) { var i = Ui.Img(size * 0.43); Icons.Shell(i, p); u.Children.Add(i); }
                return u;
            }

            Color c;
            try { c = (Color)ColorConverter.ConvertFromString(it.Tint ?? Tints[0]); } catch (FormatException) { c = Colors.Goldenrod; }
            bool folder = it.IsGroup || Directory.Exists(it.Path);
            var g = new Grid { Width = 48, Height = 48 };
            if (folder)
            {
                g.Children.Add(new System.Windows.Shapes.Path { Data = Geometry.Parse("M4,13 A4,4 0 0 1 8,9 H18 L22.5,13.5 H40 A4,4 0 0 1 44,17.5 V30 H4 Z"), Fill = new SolidColorBrush(Mix(c, Colors.Black, 0.2)) });
                g.Children.Add(new System.Windows.Shapes.Path { Data = Geometry.Parse("M4,21 A3,3 0 0 1 7,18 H41 A3,3 0 0 1 44,21 V37 A4,4 0 0 1 40,41 H8 A4,4 0 0 1 4,37 Z"), Fill = new LinearGradientBrush(Mix(c, Colors.White, 0.22), c, 90) });
            }
            else g.Children.Add(new Border { Margin = new Thickness(5), CornerRadius = new CornerRadius(10), Background = new LinearGradientBrush(Mix(c, Colors.White, 0.22), c, 90) });
            if (it.Sign == null && IsApp(it))
            {
                var i = Ui.Img(27); Icons.Shell(i, it.Path); g.Children.Add(i);
            }
            if (it.Sign != null)
            {
                bool glyph = it.Sign.Length == 1 && it.Sign[0] >= '\uE000' && it.Sign[0] <= '\uF8FF';
                var ink = 0.3 * c.R + 0.59 * c.G + 0.11 * c.B > 175 ? new SolidColorBrush(Mix(c, Colors.Black, 0.68)) : Brushes.White;
                int n = new System.Globalization.StringInfo(it.Sign).LengthInTextElements;
                g.Children.Add(new TextBlock
                {
                    Text = it.Sign, FontFamily = glyph ? Theme.Icons : Theme.Font, FontSize = glyph ? 17 : n == 1 ? 18 : n == 2 ? 14.5 : 10.5, FontWeight = glyph ? FontWeights.Normal : FontWeights.Bold, Foreground = ink,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, folder ? 11 : 0, 0, 0)
                });
            }
            return new Viewbox { Width = size, Height = size, Child = g };
        }
        static Color Mix(Color a, Color b, double t) { return Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t)); }

        void ShowSkin(ShelfItem it)
        {
            bool app = IsApp(it);
            if (!app && !Store.C.Shelf.Contains(it)) { CloseFlyout(); return; }
            bool opening = !flyShown;
            double at = skinFor == it && flyScroll != null ? flyScroll.VerticalOffset : 0;
            flyItem = skinFor = it; settingsOpen = stashOpen = centerOpen = launchOpen = notesOpen = false;
            var p = new StackPanel { Margin = new Thickness(14, 0, 14, 16) };
            Action done = SaveShelf;
            if (app) done = () => { Store.Save(); signature = null; Apply(snap); ShowSkin(it); };

            var show = new StackPanel { Margin = new Thickness(0, 6, 0, 2) };
            var face = Face(it, 76); face.HorizontalAlignment = HorizontalAlignment.Center; show.Children.Add(face);
            var title = Ui.Text(it.Title, 13, Theme.Text, true); title.HorizontalAlignment = HorizontalAlignment.Center; title.Margin = new Thickness(8, 8, 8, 0); show.Children.Add(title);
            p.Children.Add(show);

            Heading(p, "颜色");
            var row = new WrapPanel { Margin = new Thickness(6, 6, 0, 6) };
            foreach (string x in Tints)
            {
                string t = x; bool on = t == it.Tint;
                var dot = new Border { Width = 30, Height = 30, CornerRadius = new CornerRadius(15), Background = (Brush)new BrushConverter().ConvertFromString(t), Child = on ? Ui.Glyph("\uE73E", 13, Brushes.White) : null };
                var b = new Border { Width = 38, Height = 38, CornerRadius = new CornerRadius(19), BorderThickness = new Thickness(2), BorderBrush = on ? Theme.Accent : Brushes.Transparent, Child = dot, Margin = new Thickness(3), Background = Brushes.Transparent, Cursor = Cursors.Hand };
                Ui.Click(b, () => { DropPicture(it); it.Tint = t; done(); });
                row.Children.Add(b);
            }
            Group(p).Children.Add(row);

            Heading(p, "符号");
            row = new WrapPanel { Margin = new Thickness(3, 4, 0, 4) };
            foreach (string x in Signs)
            {
                string t = x; bool on = t == it.Sign;
                var b = Ui.Hoverable(Ui.Glyph(t, 17, on ? Theme.Accent : Theme.Text), 10, on ? Theme.Active : null);
                b.Width = b.Height = 38; b.Margin = new Thickness(1.2);
                Ui.Click(b, () => { DropPicture(it); it.Sign = on ? null : t; done(); }); // a second click takes it off
                row.Children.Add(b);
            }
            Group(p).Children.Add(row);

            Heading(p, "自己来");
            var g = Group(p);
            Link(g, "\uE8D2", "写一两个字…", () => Held(() =>
            {
                var r = Ui.Ask("图标上的文字", new[] { "最多 4 个字，也可以是表情" }, new[] { it.Sign != null && !(it.Sign[0] >= '\uE000' && it.Sign[0] <= '\uF8FF') ? it.Sign : "" });
                if (r == null) return;
                var info = new System.Globalization.StringInfo(r[0]);
                DropPicture(it); it.Sign = r[0].Length == 0 ? null : info.LengthInTextElements > 4 ? info.SubstringByTextElements(0, 4) : r[0]; done();
            }));
            Link(g, "\uE8B9", "用自己的图片…", () => Held(() =>
            {
                var d = new Microsoft.Win32.OpenFileDialog { Title = "选择图片", Filter = "图片|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.ico;*.webp" };
                if (d.ShowDialog() == true && !TakePicture(it, d.FileName)) Ui.Say("这张图片打不开，换一张试试。"); else done();
            }));
            if (!it.IsGroup && !app) Link(g, "\uE8AC", "改显示的名字…", () => RenameShelf(it));
            if (Dressed(it)) Link(g, "\uE72C", "恢复原来的图标", () => { DropPicture(it); it.Tint = it.Sign = null; done(); });
            if (!app) Toggle(g, "图标下面显示名字", Store.C.ShelfNames, v => { Store.C.ShelfNames = v; done(); });

            var head = new DockPanel { Margin = new Thickness(18, 14, 12, 4) };
            var close = Ui.Button("\uE711", "关闭", CloseFlyout, 30, 12); DockPanel.SetDock(close, Dock.Right);
            head.Children.Add(close); head.Children.Add(Ui.Text("换图标", 15, Theme.Text, true));
            var box = new DockPanel(); DockPanel.SetDock(head, Dock.Top); box.Children.Add(head);
            var sv = flyScroll = Scroll(p); sv.Loaded += (s, e) => sv.ScrollToVerticalOffset(at);
            box.Children.Add(sv);
            OpenFlyout(box, opening);
        }

        // Only the name on the shelf; the folder itself keeps its own.
        void RenameShelf(ShelfItem it)
        {
            Held(() =>
            {
                var r = Ui.Ask("显示的名字", new[] { "只改这里的显示，不改文件夹本身；留空就恢复原名" }, new[] { it.Title });
                if (r == null) return;
                it.Name = r[0].Length == 0 || r[0] == Util.FileTitle(it.Path) ? null : r[0]; SaveShelf();
            });
        }

        // Keeps a small copy, so the original may be moved or deleted.
        static bool TakePicture(ShelfItem it, string file)
        {
            try
            {
                var src = Icons.Decode(File.ReadAllBytes(file)) as BitmapSource;
                if (src == null) return false;
                double k = Math.Min(1, 192.0 / Math.Min(src.PixelWidth, src.PixelHeight));
                string dir = System.IO.Path.Combine(Store.Dir, "icons"), name = "shelf-" + Guid.NewGuid().ToString("N") + ".png";
                Directory.CreateDirectory(dir);
                var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(new TransformedBitmap(src, new ScaleTransform(k, k))));
                using (var o = File.Create(System.IO.Path.Combine(dir, name))) enc.Save(o);
                DropPicture(it); it.Picture = name;
                return true;
            }
            catch (Exception e) { Util.Log(e); return false; }
        }
        static void DropPicture(ShelfItem it)
        {
            string f = PictureOf(it); it.Picture = null;
            if (f != null) ownPictures.Remove(f);
            if (f != null) try { File.Delete(f); } catch (IOException) { }
        }
    }
}