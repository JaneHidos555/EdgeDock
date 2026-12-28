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
        static readonly string[][] Signs =
        {
            new[] { "学习和工作", "\uE8A5", "\uE82D", "\uE7BE", "\uE70F", "\uE943", "\uE9D9", "\uE8EF", "\uE787", "\uE8FD", "\uE9D2", "\uE821", "\uE8F1", "\uE74E", "\uE896", "\uE72E", "\uE8EC" },
            new[] { "生活", "\uE80F", "\uE77B", "\uE716", "\uE8BD", "\uE715", "\uEB51", "\uE734", "\uE719", "\uE8C7", "\uE709", "\uE804", "\uE706", "\uE708", "\uE774", "\uE707", "\uE7C1" },
            new[] { "影音和游戏", "\uE8B9", "\uE722", "\uE714", "\uE8D6", "\uE7F6", "\uE720", "\uE7FC", "\uE790" }
        };
        static GlyphTypeface signFace; static bool signTried;
        // The font for Windows 7 has not all of them.
        static bool HasSign(string s) { if (!signTried) { signTried = true; new Typeface(Theme.Icons, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal).TryGetGlyphTypeface(out signFace); } return signFace == null || signFace.CharacterToGlyphMap.ContainsKey(s[0]); }

        static bool Labelled { get { return Store.C.ShelfNames || Slender; } }
        static void Label(bool on) { Store.C.ShelfNames = on; }
        static bool AsFolder(ShelfItem it) { return it.IsGroup || it.Path != null && Directory.Exists(it.Path); }
        static string Caption(ShelfItem it)
        {
            if (IsApp(it) || !AsFolder(it)) return it.Title;
            string known = it.IsGroup || !string.IsNullOrEmpty(it.Name) ? null : Known.FirstOrDefault(x => x.StartsWith(it.Title + "|", StringComparison.OrdinalIgnoreCase));
            return known == null ? it.Title : known.Split((char)124)[1];
        }

        static readonly string[] Known = { "Downloads|下载", "Desktop|桌面", "Documents|文档", "Pictures|图片", "Music|音乐", "Videos|视频" };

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
            var pane = GlassIcon.Plain(c, it.Sign, folder, size, K); if (it.Sign != null || !IsApp(it)) return pane;
            var own = Ui.Img(size * 0.56); Icons.Shell(own, it.Path); own.HorizontalAlignment = HorizontalAlignment.Center; own.VerticalAlignment = VerticalAlignment.Center; var on = new Grid { Width = size, Height = size }; on.Children.Add(pane); on.Children.Add(own); return on;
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

            string tint = it.Tint ?? Tints[0]; Color now; try { now = (Color)ColorConverter.ConvertFromString(tint); } catch (FormatException) { now = Colors.Goldenrod; }

            // How it will look, on a little of its own colour.
            var show = new StackPanel { Margin = new Thickness(0, 14, 0, 14) };
            var face = Face(it, 84); face.HorizontalAlignment = HorizontalAlignment.Center; show.Children.Add(face);
            var title = Ui.Text(Caption(it), 14, Theme.Text, true); title.HorizontalAlignment = HorizontalAlignment.Center; title.Margin = new Thickness(8, 6, 8, 0); show.Children.Add(title);
            byte haze = (byte)(Theme.Dark ? 46 : 54); p.Children.Add(new Border { Margin = new Thickness(0, 4, 0, 0), CornerRadius = new CornerRadius(16), Child = show, Background = new LinearGradientBrush(Color.FromArgb(haze, now.R, now.G, now.B), Color.FromArgb((byte)(haze / 4), now.R, now.G, now.B), 90) });

            // Every colour as the thing itself.
            Heading(p, "颜色");
            var colours = new System.Windows.Controls.Primitives.UniformGrid { Columns = 6, Margin = new Thickness(6) };
            foreach (string x in Tints)
            {
                string t = x; bool on = t == it.Tint; var c = (Color)ColorConverter.ConvertFromString(t);
                FrameworkElement look = GlassIcon.Plain(c, null, AsFolder(it) && !app, 34, K);
                look.HorizontalAlignment = HorizontalAlignment.Center; look.VerticalAlignment = VerticalAlignment.Center;
                var b = Ui.Hoverable(look, 12, on ? Theme.Active : null); b.Height = 48; b.Margin = new Thickness(2); b.BorderThickness = new Thickness(1.5); b.BorderBrush = on ? Theme.Accent : Brushes.Transparent; b.Tag = "tint:" + t;
                Ui.Click(b, () => { DropPicture(it); it.Tint = t; done(); });
                colours.Children.Add(b);
            }
            Group(p).Children.Add(colours);

            Heading(p, "符号"); var card = Group(p); var fill = new LinearGradientBrush(Mix(now, Colors.White, 0.2), now, 90); bool pale = 0.3 * now.R + 0.59 * now.G + 0.11 * now.B > 175;
            foreach (var set in Signs)
            {
                var head2 = Ui.Text(set[0], 11.5, Theme.Sub); head2.Margin = new Thickness(12, set == Signs[0] ? 9 : 5, 0, 2); card.Children.Add(head2);
                var many = new System.Windows.Controls.Primitives.UniformGrid { Columns = 8, Margin = new Thickness(6, 0, 6, set == Signs[Signs.Length - 1] ? 8 : 2) };
                foreach (string x in set.Skip(1).Where(HasSign))
                {
                    string t = x; bool on = t == it.Sign;
                    var b = Ui.Hoverable(Ui.Glyph(t, 17, on ? pale ? new SolidColorBrush(Mix(now, Colors.Black, 0.62)) : Brushes.White : Theme.Text), 11, on ? fill : null); b.Height = 38; b.Margin = new Thickness(1.5); b.Tag = "sign:" + t;
                    // A second click takes it off.
                    Ui.Click(b, () => { DropPicture(it); it.Sign = on ? null : t; done(); });
                    many.Children.Add(b);
                }
                card.Children.Add(many);
            }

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
            if (!app) Toggle(g, "文件架图标显示名字", Labelled, v => { Label(v); done(); });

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
                var r = Ui.Ask("显示的名字", new[] { "只改这里的显示，不改文件夹本身；留空就恢复原名" }, new[] { Caption(it) });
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