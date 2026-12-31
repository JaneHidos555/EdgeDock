using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using WF = System.Windows.Forms;

namespace EdgeDock
{
    // A small live picture of a window, drawn by Windows itself as in the taskbar.
    // It needs an ordinary window: Windows does not paint such pictures into a see-through one like the panel.
    public partial class PeekWindow : Window
    {
        [StructLayout(LayoutKind.Sequential)] struct PROPS { public int flags; public Native.RECT to, from; public byte opacity; public int visible, clientOnly; }
        [DllImport("dwmapi.dll")] static extern int DwmRegisterThumbnail(IntPtr dest, IntPtr src, out IntPtr id);
        [DllImport("dwmapi.dll")] static extern int DwmUnregisterThumbnail(IntPtr id);
        [DllImport("dwmapi.dll")] static extern int DwmQueryThumbnailSourceSize(IntPtr id, out Native.SIZE s);
        [DllImport("dwmapi.dll")] static extern int DwmUpdateThumbnailProperties(IntPtr id, ref PROPS p);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int size);

        internal static bool Dead; const string NoPicture = "暂时没有画面，切过去看一次就有"; // Dead: for trying out how it is without live pictures
        const double MaxW = 380, MaxH = 250, Pad = 10, Head = 30;
        readonly IntPtr hwnd; IntPtr picture;
        public string Source { get; private set; }

        public PeekWindow()
        {
            WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; ShowActivated = false; Topmost = true; IsHitTestVisible = false;
            Width = Height = 10; Title = "Portside";
            hwnd = new WindowInteropHelper(this).EnsureHandle();
            Native.SetWindowLong(hwnd, -20, Native.GetWindowLong(hwnd, -20) | 0x08000000 | 0x80);
            int round = 2; DwmSetWindowAttribute(hwnd, 33, ref round, 4);
        }

        // Then left is the middle of what is pointed at, and middle the rim of the panel.
        static void Beyond(int at, int rim, int w, int h, System.Drawing.Rectangle area, out int x, out int y)
        {
            x = Math.Max(area.Left + 6, Math.Min(at - w / 2, area.Right - w - 6)); y = Math.Max(area.Top + 6, Math.Min(Ui.Over < 0 ? rim - h : rim, area.Bottom - h - 6));
        }
        // left and middle are screen pixels.
        public void Show(Row row, int left, int middle, System.Drawing.Rectangle area, double scale)
        {
            Drop(); Choosing = IsHitTestVisible = false; IntPtr h = row.Peek; string title = row.Title;
            // Without Aero (Windows 7) there is no live picture: then the one seen last.
            bool none = Dead || DwmRegisterThumbnail(hwnd, h, out picture) != 0; if (none) picture = IntPtr.Zero;
            Source = row.Shot;
            Native.SIZE s = new Native.SIZE(); if (!none) DwmQueryThumbnailSourceSize(picture, out s);
            bool usable = !row.Behind && !Native.IsIconic(h) && s.W > 40 && s.H > 60; // a minimized window may have nothing left but its caption
            var old = usable ? null : Shots.Get(row.Shot); // as it was last seen
            double f = usable ? Math.Min(1 / scale, Math.Min(MaxW / s.W, MaxH / s.H)) : 0;
            double w = usable ? Math.Max(180, s.W * f) : old != null ? Math.Max(200, old.PixelWidth / 1.5) : 270, ph = usable ? s.H * f : old != null ? old.PixelHeight / 1.5 + 22 : 26;

            Background = new SolidColorBrush(Theme.Back);
            var p = new StackPanel();
            var t = Ui.Text(title, 12.5, Theme.Text, true); t.FontFamily = Theme.Font; t.Height = Head - 4; t.Margin = new Thickness(Pad + 2, 6, Pad, 0); t.Padding = new Thickness(0, 2, 0, 0);
            p.Children.Add(t);
            if (old != null) p.Children.Add(new Image { Source = old, Width = old.PixelWidth / 1.5, Height = old.PixelHeight / 1.5, Margin = new Thickness(0, 4, 0, 0) });
            if (!usable) { var n = Ui.Text(old != null ? "上次看到的画面" : row.Behind ? "后台标签页，切过去看一次就有画面" : none ? NoPicture : "窗口已最小化，暂时没有画面", 12, Theme.Sub); n.FontFamily = Theme.Font; n.Margin = new Thickness(Pad + 2, 2, Pad, 0); p.Children.Add(n); }
            Content = p;
            int W = (int)Math.Round((w + 2 * Pad) * scale), H = (int)Math.Round((Head + 4 + ph + Pad) * scale);
            int x = Ui.Flip ? Math.Max(area.Left + 4, left - W) : Math.Min(left, area.Right - W - 4), y = Math.Max(area.Top + 6, Math.Min(middle - H / 2, area.Bottom - H - 6)); if (Ui.Over != 0) Beyond(left, middle, W, H, area, out x, out y);
            Native.SetWindowPos(hwnd, new IntPtr(-1), x, y, W, H, 0x10);
            Screens.Fit(this, hwnd, scale);
            Width = W / scale; Height = H / scale;
            Native.SetWindowPos(hwnd, new IntPtr(-1), x, y, W, H, 0x10);
            if (usable)
            {
                int pw = (int)(s.W * f * scale), px = (W - pw) / 2, py = (int)((Head + 4) * scale);
                var r = new PROPS { flags = 1 | 4 | 8, opacity = 255, visible = 1, to = new Native.RECT { L = px, T = py, R = px + pw, B = py + (int)(ph * scale) } };
                DwmUpdateThumbnailProperties(picture, ref r);
            }
            if (!IsVisible) Show();
            Native.SetWindowPos(hwnd, new IntPtr(-1), x, y, W, H, 0x10);
        }

        void Drop() { if (picture != IntPtr.Zero) DwmUnregisterThumbnail(picture); picture = IntPtr.Zero; Source = null; foreach (var x in others) DwmUnregisterThumbnail(x); others.Clear(); }
        public void Off() { Drop(); Choosing = false; if (IsVisible) Hide(); Content = null; }
    }

    public partial class PanelWindow
    {
        PeekWindow peek; DispatcherTimer peekTimer; FrameworkElement peekRow; Row peekFor;

        // Called for every row that stands for a visible window.
        void Peekable(FrameworkElement b, Row r)
        {
            b.MouseEnter += (s, e) => AimPeek(b, r, null);
            b.MouseLeave += (s, e) => { if (peekRow != b) return; peekRow = null; peekLeft = DateTime.UtcNow; LaterEndPeek(); };
            b.PreviewMouseDown += (s, e) => { EndPeek(); Native.GetCursorPos(out clicked); };
        }

        Native.POINT clicked = new Native.POINT { X = int.MinValue };
        void AimPeek(FrameworkElement b, Row r, RunningApp app)
        {
            Native.POINT c; Native.GetCursorPos(out c);
            if (Math.Abs((long)c.X - clicked.X) < 5 && Math.Abs((long)c.Y - clicked.Y) < 5) return;
            clicked.X = int.MinValue;
            peekRow = b; peekFor = r; peekApp = app;
            if (peekTimer == null) { peekTimer = new DispatcherTimer(); peekTimer.Tick += (x, y) => { peekTimer.Stop(); ShowPeek(); }; }
            string aim = app != null ? "app:" + app.Key : r.Shot; bool again = aim == peekAim && peekTimer.IsEnabled && (DateTime.UtcNow - peekLeft).TotalMilliseconds < 200; peekAim = aim;
            if (again) return; // only lost for an instant: the time goes on
            peekTimer.Stop();
            if (peek != null && peek.IsVisible && peek.Source == (app != null ? "app:" + app.Key : r.Shot)) return; // the list was redrawn under the mouse
            // Quick from one to the next, but on the way to the windows of a program the mouse passes other icons.
            peekTimer.Interval = TimeSpan.FromMilliseconds(peek != null && peek.IsVisible ? (peek.Choosing ? 260 : 60) : 380);
            peekTimer.Start();
        }

        void MakePeek()
        {
            if (peek != null || (Store.C.NoPeek && Store.C.NoAppPeek)) return;
            peek = new PeekWindow();
            peek.MouseEnter += (s, e) => { if (peekTimer != null) peekTimer.Stop(); };
            peek.MouseLeave += (s, e) => LaterEndPeek();
        }

        string peekAim; DateTime peekLeft;
        void ShowPeek()
        {
            var b = peekRow;
            if (b == null && shown && (DateTime.UtcNow - peekLeft).TotalMilliseconds < 200) { peekTimer.Interval = TimeSpan.FromMilliseconds(30); peekTimer.Start(); return; }
            if (b != null && shown && moving && b.IsVisible) { peekTimer.Interval = TimeSpan.FromMilliseconds(60); peekTimer.Start(); return; } // still arriving: in a moment
            if (b == null || !shown || hold > 0 || !b.IsVisible || (peekApp == null && !Native.IsWindow(peekFor.Peek))) return;
            var side = flyShown ? flyout : panel;
            int left = (int)side.PointToScreen(new Point(OnRight ? -10 : side.ActualWidth + 10, 0)).X, middle = (int)b.PointToScreen(new Point(0, b.ActualHeight / 2)).Y;
            if (Flat) { left = (int)b.PointToScreen(new Point(b.ActualWidth / 2, 0)).X; middle = (int)panel.PointToScreen(new Point(0, Side == AtTop ? panel.ActualHeight + 10 : -10)).Y; }
            MakePeek();
            if (peekApp != null) { ShowAppPeek(left, middle, WindowsOf(peekApp)); return; }
            peek.Show(peekFor, left, middle, area, scale);
        }

        // A short grace period: moving to the next row, or a redraw of the list, should not make it flicker.
        async void LaterEndPeek()
        {
            var left = peekLeft; await System.Threading.Tasks.Task.Delay(peek != null && peek.Choosing ? 400 : 130); if (left != peekLeft) return; // came back meanwhile
            Native.POINT c; Native.GetCursorPos(out c);
            if (peekRow == null && !(peek != null && peek.Under(c))) EndPeek();
        }

        void EndPeek()
        {
            peekRow = null;
            if (peekTimer != null) peekTimer.Stop();
            if (peek != null) peek.Off();
        }

        // After the list was drawn anew the old row is gone without the mouse having left it.
        void CheckPeek()
        {
            if (peekRow == null || peekStrip || peekRow.IsDescendantOf(this)) return;
            peekRow = null; LaterEndPeek();
        }

        // ---------- shortcut ----------

        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, int mods, int key);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);
        public bool HotkeyWorks { get; private set; }
        public bool AppKeyWorks { get; private set; }
        public bool TeamKeyWorks { get; private set; }
        public bool NextKeyWorks { get; private set; }
        public bool PrevKeyWorks { get; private set; }
        static readonly int[] KeyIds = { 1, 3, 5, 6, 4, 7 }; // panel, launcher, next and previous in a team, the teams, the dial
        static readonly string[] KeyTitles = { "呼出快捷键", "启动台快捷键", "编组里切到下一个", "编组里切到上一个", "呼出编组", "呼出轮盘" };

        public void SetHotkey()
        {
            foreach (int id in KeyIds) UnregisterHotKey(hwnd, id);
            if (Store.C.Light) { AppKeyWorks = HotkeyWorks = TeamKeyWorks = NextKeyWorks = PrevKeyWorks = DialKeyWorks = false; ListenTaps(); ReadyDial(); return; } // nothing they could call up
            AppKeyWorks = Store.C.AppKey != 0 && !Store.C.Hidden.Contains("apps") && RegisterHotKey(hwnd, 3, Store.C.AppMods | 0x4000, Store.C.AppKey);
            var c = Store.C; HotkeyWorks = c.HotKey != 0 && RegisterHotKey(hwnd, 1, c.HotMods | 0x4000, c.HotKey);
            ListenTaps(); TeamKeyWorks = c.TeamCall == 3 && c.TeamKey != 0 && TeamsOn && RegisterHotKey(hwnd, 4, c.TeamMods | 0x4000, c.TeamKey);
            DialKeyWorks = c.DialKey != 0 && RegisterHotKey(hwnd, 7, c.DialMods | 0x4000, c.DialKey); ReadyDial();
            // Taken from other programs only when there is something to leaf through.
            bool any = TeamsOn && c.Teams.Count > 0;
            NextKeyWorks = c.NextKey != 0 && any && RegisterHotKey(hwnd, 5, c.NextMods | 0x4000, c.NextKey);
            PrevKeyWorks = c.PrevKey != 0 && any && RegisterHotKey(hwnd, 6, c.PrevMods | 0x4000, c.PrevKey);
        }

        IntPtr Hook(IntPtr h, int m, IntPtr w, IntPtr l, ref bool handled)
        {
            if (m == 0x312 && w.ToInt32() == 1) { handled = true; TogglePanel(); }
            if (m == ClipUpdate) ClipChanged();
            if (m == 0x312 && w.ToInt32() == 3) { handled = true; Launch(); }
            if (m == 0xFF) RawKey(l);
            if (m == 0x312 && w.ToInt32() == 4) { handled = true; ToggleTeams(); }
            if (m == 0x312 && (w.ToInt32() == 5 || w.ToInt32() == 6)) { handled = true; LeafTeam(w.ToInt32() == 5 ? 1 : -1); }
            if (m == 0x312 && w.ToInt32() == 7) { handled = true; DialByKey(); }
            if (m == 6 && (w.ToInt64() & 0xFFFF) == 0) KeepFocusOut(true); // another window is in front again
            return IntPtr.Zero;
        }

        void TogglePanel()
        {
            if (shown && alone) { Unfold(); entered = false; return; }
            if (shown) { if (hold == 0) HidePanel(); return; }
            Native.POINT c; Native.GetCursorPos(out c);
            ShowPanel(WF.Screen.FromPoint(new System.Drawing.Point(c.X, c.Y)));
            entered = false; // stays a little longer, so that the mouse can get there
        }

        public static string KeyName(int mods, int key)
        {
            if (key == 0) return "未设置";
            string k = KeyInterop.KeyFromVirtualKey(key).ToString();
            if (key == 0xC0) k = "~";
            else if (key >= 0x30 && key <= 0x39) k = ((char)key).ToString();
            else if (key == 0x20) k = "空格";
            else if (key >= 0x25 && key <= 0x28) k = "←↑→↓".Substring(key - 0x25, 1);
            return ((mods & 2) != 0 ? "Ctrl + " : "") + ((mods & 1) != 0 ? "Alt + " : "") + ((mods & 4) != 0 ? "Shift + " : "") + ((mods & 8) != 0 ? "Win + " : "") + k;
        }

        static void KeyOf(int which, ref int mods, ref int key, bool set)
        {
            var c = Store.C;
            if (which == 0) { if (set) { c.HotMods = mods; c.HotKey = key; } mods = c.HotMods; key = c.HotKey; }
            else if (which == 1) { if (set) { c.AppMods = mods; c.AppKey = key; } mods = c.AppMods; key = c.AppKey; }
            else if (which == 2) { if (set) { c.NextMods = mods; c.NextKey = key; } mods = c.NextMods; key = c.NextKey; }
            else if (which == 4) { if (set) { c.TeamMods = mods; c.TeamKey = key; } mods = c.TeamMods; key = c.TeamKey; }
            else if (which == 5) { if (set) { c.DialMods = mods; c.DialKey = key; } mods = c.DialMods; key = c.DialKey; }
            else { if (set) { c.PrevMods = mods; c.PrevKey = key; } mods = c.PrevMods; key = c.PrevKey; }
        }
        void AskHotkey(int which)
        {
            Held(() =>
            {
                int mods = 0, key = 0; KeyOf(which, ref mods, ref key, false);
                UnregisterHotKey(hwnd, KeyIds[which]); // so that the present keys can be pressed here too
                var text = new TextBlock { Text = KeyName(mods, key), FontSize = 22, FontWeight = FontWeights.SemiBold, Foreground = Theme.Text, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 18, 0, 4) };
                var hint = new TextBlock { Text = "直接按下新的组合键，要带 Ctrl、Alt 或 Win", FontSize = 13, Foreground = Theme.Sub, TextWrapping = TextWrapping.Wrap };
                var ok = new Button { Content = "确定", IsDefault = true, Focusable = false };
                var none = new Button { Content = "不用快捷键", Focusable = false };
                var p = new StackPanel(); p.Children.Add(hint); p.Children.Add(text);
                var w = Ui.Dialog(KeyTitles[which], p, none, ok);
                w.PreviewKeyDown += (s, e) =>
                {
                    e.Handled = true;
                    var k = e.Key == Key.System ? e.SystemKey : e.Key == Key.ImeProcessed ? e.ImeProcessedKey : e.Key;
                    if (k == Key.Escape) { w.DialogResult = false; return; }
                    if (k == Key.LeftCtrl || k == Key.RightCtrl || k == Key.LeftAlt || k == Key.RightAlt || k == Key.LeftShift || k == Key.RightShift || k == Key.LWin || k == Key.RWin) return;
                    var m = Keyboard.Modifiers; int v = KeyInterop.VirtualKeyFromKey(k);
                    int now = ((m & ModifierKeys.Alt) != 0 ? 1 : 0) | ((m & ModifierKeys.Control) != 0 ? 2 : 0) | ((m & ModifierKeys.Shift) != 0 ? 4 : 0) | ((m & ModifierKeys.Windows) != 0 ? 8 : 0);
                    if ((now & 11) == 0 && !(v >= 0x70 && v <= 0x87)) { hint.Text = "单独一个键会影响打字，请加上 Ctrl、Alt 或 Win"; return; }
                    if (RegisterHotKey(hwnd, 2, now | 0x4000, v)) { UnregisterHotKey(hwnd, 2); mods = now; key = v; text.Text = KeyName(mods, key); hint.Text = "可以用，点确定保存"; }
                    else hint.Text = KeyName(now, v) + " 已被别的程序占用，换一个试试";
                };
                ok.Click += (s, e) => w.DialogResult = true;
                none.Click += (s, e) => { key = 0; mods = 0; w.DialogResult = true; };
                if (w.ShowDialog() == true) { KeyOf(which, ref mods, ref key, true); Store.Save(); }
                SetHotkey();
            });
            Relayout(); // the icon names its keys
            if (settingsOpen) ShowSettings();
        }
    }
}
