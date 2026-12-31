using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using WF = System.Windows.Forms;

namespace EdgeDock
{
    // The strip of small icons at the left of a team's window. It lies right behind that window and reaches a little under it, so it
    // looks like a part of it and other windows cover both alike. Windows tells when the window moves; nothing is asked in between.
    public partial class TeamStrip : Window
    {
        public const double Wide = 36; const double Under = 12, Cell = 32;
        delegate void WinEvent(IntPtr hook, uint ev, IntPtr h, int obj, int child, uint thread, uint time);
        [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint from, uint to, IntPtr module, WinEvent act, uint pid, uint thread, uint flags);
        [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, int what);
        [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
        [DllImport("gdi32.dll")] static extern uint GetPixel(IntPtr dc, int x, int y);

        readonly PanelWindow owner; readonly IntPtr hwnd; readonly WinEvent heard; readonly IntPtr front; IntPtr own1, own2, cur; uint curPid;
        readonly Border face = new Border(); readonly DispatcherTimer later; bool dark = Theme.Dark, gone; int place = -1; // 0 left of the window, 1 right of it, 2 on it, 3 where it was carried
        public Team Team { get; private set; }
        public IntPtr Current { get { return cur; } }

        public TeamStrip(PanelWindow panel, Team t, bool stands = false)
        {
            owner = panel; Team = t; light = stands; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = null; ShowInTaskbar = false; ShowActivated = false; ResizeMode = ResizeMode.NoResize;
            Title = "Portside"; FontFamily = Theme.Font; UseLayoutRounding = true; Content = face; Width = Wide; Height = 100; TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            hwnd = new WindowInteropHelper(this).EnsureHandle(); Native.SetWindowLong(hwnd, -20, Native.GetWindowLong(hwnd, -20) | 0x08000000 | 0x80); // never takes the keyboard away
            heard = Hear; front = SetWinEventHook(3, 3, IntPtr.Zero, heard, 0, 0, 2);
            later = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(140) }; later.Tick += (s, e) => { later.Stop(); Check(); Shade(); };
            Drags(); PreviewMouseRightButtonUp += (s, e) => { e.Handled = true; owner.SettingsOnly(this); };
            Closed += (s, e) => { gone = true; later.Stop(); UnhookWinEvent(front); Loose(); };
            if (light) Stand();
        }

        void Loose() { if (own1 != IntPtr.Zero) UnhookWinEvent(own1); if (own2 != IntPtr.Zero) UnhookWinEvent(own2); own1 = own2 = IntPtr.Zero; curPid = 0; }
        static bool There(IntPtr h) { return h != IntPtr.Zero && Native.IsWindow(h) && Native.IsWindowVisible(h) && !Native.IsIconic(h); }

        void Hear(IntPtr hook, uint ev, IntPtr h, int obj, int child, uint thread, uint time)
        {
            if (gone || obj != 0 || h == hwnd) return; if (light) { if (ev == 3) Again(); return; }
            if (ev == 3) { var r = GetAncestor(h, 3); if (owner.WindowsOf(Team).ContainsValue(r)) Follow(r); return; }
            if (h != cur) return;
            if (ev == 0x800B || ev == 0x17) { if (There(cur)) Lay(false); else Again(); }
            else if (ev == 0x16 || ev == 0x8001 || ev == 0x8002 || ev == 0x8003) Again();
        }
        void Again() { later.Stop(); later.Start(); }

        public void Use(Team t) { Team = t; place = -1; Fill(); if (light) LayLight(); Check(); }

        // The window that is in front now.
        internal void Follow(IntPtr h)
        {
            bool other = h != cur; cur = h; uint pid; Native.GetWindowThreadProcessId(h, out pid);
            if (pid != curPid) { Loose(); curPid = pid; own1 = SetWinEventHook(0x16, 0x17, IntPtr.Zero, heard, pid, 0, 2); own2 = SetWinEventHook(0x8001, 0x800B, IntPtr.Zero, heard, pid, 0, 2); }
            if (other) Fill();
            if (There(h)) Lay(true); Again();
        }
        // Put away or closed: on to the one of the team that is seen now.
        void Check()
        {
            if (gone || drag > 1) return; if (light) { LookLight(); return; } var all = owner.WindowsOf(Team).Values.ToList();
            if (There(cur) && all.Contains(cur)) { Lay(false); return; }
            IntPtr next = IntPtr.Zero; Native.EnumWindows((h, p) => { if (!all.Contains(h) || !There(h)) return true; next = h; return false; }, IntPtr.Zero);
            if (next != IntPtr.Zero) { Follow(next); return; }
            if (IsVisible) Hide(); if (all.Count > 0 && !all.Any(Native.IsWindow)) Close();
        }

        void Lay(bool order)
        {
            if (light) { LayLight(); return; } if (drag > 1) return;
            var b = Scanner.Seen(cur); double k = Factor; int x, y, w = (int)Math.Round(Wide * k), under = (int)Math.Round(Under * k), now = Usual(b, k, out x, out y); if (Store.C.StripFree) { now = 3; Kept(b, k, out x, out y); }
            if (now != place) { place = now; Fill(); order = true; }
            bool on = place >= 2; double least = Need * k; int wide = on ? w : w + under, tall = on ? (int)least : Math.Max((int)least, b.B - b.T);
            Screens.Fit(this, hwnd, k);
            if (on && !order && Buried) // the window came up over it, as it does when it fills the screen or stops to
            {
                IntPtr over = GetWindow(cur, 3);
                if (over == IntPtr.Zero || over == hwnd || GetAncestor(Native.GetForegroundWindow(), 3) == cur || (Native.GetWindowLong(over, -20) & 8) != 0) order = true;
                else Native.SetWindowPos(hwnd, over, 0, 0, 0, 0, 0x13); // others lie on the window: just above it, not above them
            }
            if (order && on) { Native.SetWindowPos(hwnd, new IntPtr(-1), x, y, wide, tall, 0x10); Native.SetWindowPos(hwnd, new IntPtr(-2), 0, 0, 0, 0, 0x13); }
            else Native.SetWindowPos(hwnd, order ? cur : IntPtr.Zero, x, y, wide, tall, order ? 0x10u : 0x14u);
            if (!IsVisible) { Show(); if (!on) Native.SetWindowPos(hwnd, cur, x, y, wide, tall, 0x10); }
        }
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, int what);
        bool Buried { get { var h = hwnd; for (int n = 0; n < 1000 && h != IntPtr.Zero; n++) { h = GetWindow(h, 3); if (h == cur) return true; } return false; } }
        double Need { get { return Team.Items.Count * Cell + (light ? 1 : 2) * 28 + 30; } }

        // Light beside a light window, dark beside a dark one.
        void Shade()
        {
            if (gone || light || drag > 1 || !There(cur) || GetAncestor(Native.GetForegroundWindow(), 3) != cur) return;
            var b = Scanner.Seen(cur); int n = 0, bright = 0; IntPtr dc = Native.GetDC(IntPtr.Zero);
            try { foreach (double y in new[] { 0.04, 0.1, 0.3, 0.5, 0.7 }) { uint c = GetPixel(dc, b.L + 10, b.T + (int)((b.B - b.T) * y)); if (c == 0xFFFFFFFF) continue; n++; if (0.3 * (c & 255) + 0.59 * (c >> 8 & 255) + 0.11 * (c >> 16 & 255) > 128) bright++; } }
            finally { Native.ReleaseDC(IntPtr.Zero, dc); }
            if (n == 0) return; bool now = bright * 2 < n; if (now != dark) { dark = now; Fill(); }
        }

        public void Fill()
        {
            if (drag > 1) { stale = true; return; } cells.Clear(); if (light) { dots.Clear(); owner.StripRedrawn(); dark = Theme.Dark; place = 3; }
            Brush text = new SolidColorBrush(dark ? Color.FromRgb(0xE6, 0xE6, 0xE8) : Color.FromRgb(0x3A, 0x3A, 0x3E)), over = new SolidColorBrush(dark ? Color.FromArgb(0x2C, 255, 255, 255) : Color.FromArgb(0x1C, 0, 0, 0));
            var open = owner.WindowsOf(Team); var top = new StackPanel(); var side = place == 1 || place == 2 && owner.OnLeft || place == 3 && (light ? PanelWindow.Side == PanelWindow.AtRight : Store.C.StripRight) ? PlacementMode.Left : PlacementMode.Right;
            var bar = new Border { Height = 12, Background = Brushes.Transparent, Cursor = Cursors.SizeAll, Child = new Border { Width = 14, Height = 3, CornerRadius = new CornerRadius(1.5), Background = text, Opacity = 0.35, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
            Ui.Tip(bar, light ? "按住拖动，双击回到屏幕右边。右键打开设置" : place == 3 ? "按住拖动，双击放回窗口旁边" : "按住拖到别处", side); grip = bar; top.Children.Add(bar);
            foreach (var x in Team.Items)
            {
                var i = x; IntPtr h; bool has = open.TryGetValue(i, out h) && Native.IsWindow(h), on = has && h == cur; var icon = owner.TeamFace(i, 20); icon.HorizontalAlignment = HorizontalAlignment.Center; icon.VerticalAlignment = VerticalAlignment.Center; icon.Opacity = has ? 1 : 0.4;
                var b = Cellar(light ? Dotted(icon, i) : icon, on ? over : null, over, 28); b.Margin = new Thickness(0, 0, 0, Cell - 28); b.Tag = i; Ui.Tip(b, has ? i.Name : i.Name + "（没打开，点一下打开）", side); Ui.Click(b, () => { if (light) PressLight(i); else owner.ShowOf(Team, i); }); top.Children.Add(b); cells.Add(b); if (light) owner.StripPeek(this, b, i, has);
            }
            var foot = new StackPanel { Margin = new Thickness(0, 0, 0, 6), VerticalAlignment = VerticalAlignment.Bottom };
            var pick = Cellar(Ui.Glyph("\uE710", 11, text), null, over, 24); Ui.Tip(pick, "增减软件", side); Ui.Click(pick, () => owner.PickTeam(Team)); pick.Margin = new Thickness(0, 0, 0, 2); foot.Children.Add(pick);
            var shut = Cellar(Ui.Glyph("\uE711", 10, text), null, over, 24); Ui.Tip(shut, "收起这条，窗口不动", side); Ui.Click(shut, Close); if (!light) foot.Children.Add(shut);
            var g = new Grid { Width = Wide, HorizontalAlignment = place == 1 ? HorizontalAlignment.Right : HorizontalAlignment.Left }; g.Children.Add(top); g.Children.Add(foot);
            face.Child = g; face.Background = new SolidColorBrush(dark ? Color.FromRgb(0x26, 0x27, 0x2A) : Color.FromRgb(0xEC, 0xEC, 0xEE)); face.BorderBrush = new SolidColorBrush(dark ? Color.FromArgb(0x38, 255, 255, 255) : Color.FromArgb(0x2A, 0, 0, 0)); face.BorderThickness = new Thickness(1);
            face.CornerRadius = place == 1 ? new CornerRadius(0, 10, 10, 0) : place >= 2 ? new CornerRadius(12) : new CornerRadius(10, 0, 0, 10);
        }
        static Border Cellar(UIElement inside, Brush normal, Brush over, double size)
        {
            var b = new Border { Child = inside, Width = size, Height = size, CornerRadius = new CornerRadius(8), Background = normal ?? Brushes.Transparent, Cursor = Cursors.Hand, HorizontalAlignment = HorizontalAlignment.Center };
            b.MouseEnter += (s, e) => b.Background = over; b.MouseLeave += (s, e) => b.Background = normal ?? Brushes.Transparent; return b;
        }
    }

    public partial class Scanner
    {
        internal static Native.RECT Seen(IntPtr h) { return Bare(h); }
    }

    public partial class PanelWindow
    {
        TeamStrip strip;
        internal static double ScaleAtScreen(System.Drawing.Rectangle wa) { return ScaleOf(wa); }
        internal bool OnLeft { get { return Side == 0; } }
        internal Dictionary<SpaceItem, IntPtr> WindowsOf(Team t) { lock (teamWindows) return t.Items.Where(teamWindows.ContainsKey).ToDictionary(i => i, i => teamWindows[i]); }

        void ShowStrip(Team t, SpaceItem at = null)
        {
            if (Store.C.NoStrip || Store.C.Light || !TeamsOn || lastTeam != t || !WindowsOf(t).Values.Any(Native.IsWindow)) return;
            if (strip == null) { var w = strip = new TeamStrip(this, t); w.Closed += (s, e) => { if (strip == w) strip = null; }; }
            strip.Use(t); IntPtr h; if (at != null && WindowsOf(t).TryGetValue(at, out h)) strip.Follow(h);
        }
        void StripChanged() { if (strip == null) return; if (Store.C.NoStrip || !TeamsOn || !Store.C.Teams.Contains(strip.Team)) strip.Close(); else strip.Use(strip.Team); }
        internal void ShowOf(Team t, SpaceItem i) { OpenOne(t, i, IntPtr.Zero); } // every window keeps its own size and place

        // ---------- the same key twice ----------

        [StructLayout(LayoutKind.Sequential)] struct RAWDEVICE { public ushort page, usage; public int flags; public IntPtr target; }
        [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterRawInputDevices(RAWDEVICE[] d, int n, int size);
        [DllImport("user32.dll")] static extern int GetRawInputData(IntPtr h, int what, byte[] data, ref int size, int head);
        readonly byte[] rawKey = new byte[64]; bool tapHeld, tapClean, tapSecond; DateTime tapDown, tapUp; bool tapListens;

        // Only while it is wanted. Nothing is held up by it, and nothing but this one key is looked at.
        void ListenTaps()
        {
            bool want = (TeamsOn && Store.C.TeamCall < 2 || DialMouse) && !Store.C.Light; if (want == tapListens) return;
            if (RegisterRawInputDevices(new[] { new RAWDEVICE { page = 1, usage = 6, flags = want ? 0x100 : 1, target = want ? hwnd : IntPtr.Zero } }, 1, Marshal.SizeOf(typeof(RAWDEVICE)))) tapListens = want;
        }
        // The same for the buttons of the mouse, only while the teams are on the screen.
        internal static void ListenPresses(IntPtr to) { RegisterRawInputDevices(new[] { new RAWDEVICE { page = 1, usage = 2, flags = to != IntPtr.Zero ? 0x100 : 1, target = to } }, 1, Marshal.SizeOf(typeof(RAWDEVICE))); }
        internal static bool RawPress(IntPtr l)
        {
            var b = new byte[64]; int size = b.Length, head = 8 + 2 * IntPtr.Size; if (GetRawInputData(l, 0x10000003, b, ref size, head) <= 0 || BitConverter.ToInt32(b, 0) != 0) return false;
            return (BitConverter.ToUInt16(b, head + 4) & 0x155) != 0; // any button going down
        }
        void RawKey(IntPtr l)
        {
            int size = rawKey.Length, head = 8 + 2 * IntPtr.Size; if (GetRawInputData(l, 0x10000003, rawKey, ref size, head) <= 0 || BitConverter.ToInt32(rawKey, 0) != 1) return;
            bool up = (rawKey[head + 2] & 1) != 0; int key = BitConverter.ToUInt16(rawKey, head + 6), mine = Store.C.TeamCall == 1 ? 0x11 : 0x12; var now = DateTime.UtcNow;
            if (key == 0x12 && !up && DialMouse) DialHook.Arm(); if (!TeamsOn || Store.C.TeamCall > 1) return;
            if (key != mine) { if (!up) { tapClean = false; tapUp = DateTime.MinValue; } return; } // with another key it means something else
            if (!up) { if (tapHeld) return; tapHeld = tapClean = true; tapDown = now; tapSecond = (now - tapUp).TotalMilliseconds < 380; return; }
            bool tap = tapHeld && tapClean && (now - tapDown).TotalMilliseconds < 280; tapHeld = false; if (!tap) { tapUp = DateTime.MinValue; return; }
            if (!tapSecond) { tapUp = now; return; }
            tapUp = DateTime.MinValue; Native.POINT c; Native.GetCursorPos(out c); // in a game the key belongs to the game
            if (teamWindow == null && Native.ForegroundIsFullscreen(WF.Screen.FromPoint(new System.Drawing.Point(c.X, c.Y)).Bounds)) return;
            ToggleTeams();
        }
    }
}
