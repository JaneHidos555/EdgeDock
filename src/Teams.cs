using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using WF = System.Windows.Forms;

namespace EdgeDock
{
    // A few programs that belong together. Their windows lie on one another in the same place, and keys leaf through them like tabs.
    public class Team
    {
        public string Id, Name; public List<SpaceItem> Items = new List<SpaceItem>(); // Name null: made of the names in it
        public SpaceItem Place; // where its windows were last. In Rect the part one sees, without the invisible rim
        [System.Web.Script.Serialization.ScriptIgnore] public string Title { get { return string.IsNullOrEmpty(Name) ? string.Join(" + ", Items.Select(i => i.Name)) : Name; } }
    }

    public partial class Scanner
    {
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, int what);
        readonly object leaf = new object(); volatile int teamTurn; long teamFront; // the one shown last while others are still on their way

        // ---------- what can be put together ----------

        public Task<List<SpaceItem>> Candidates()
        {
            return Apart<List<SpaceItem>>(() =>
            {
                var l = new List<SpaceItem>(); var folders = Folders();
                foreach (var w in Windows().Where(x => !Floats(x.H)))
                {
                    string own = Native.WindowAumid(w.H); var app = own == null ? null : Apps.All.FirstOrDefault(a => a.Id == own);
                    // Here a browser counts as a program: its pages are not leafed through.
                    if (Browsers.Contains(w.Proc) && (app == null || Named.Same(app.To, w.Exe))) l.Add(new SpaceItem { Kind = "app", Name = Named.Of(w.Exe), Exe = w.Exe, Open = w.Exe });
                    else Keep(w, l, folders);
                }
                foreach (var i in l) { i.Rect = i.Area = null; i.Screen = i.Title = null; i.State = 0; }
                return l.GroupBy(TeamKey).Select(g => g.First()).ToList();
            });
        }
        public static string TeamKey(SpaceItem i) { return i.Kind == "folder" ? "folder:" + (i.Open ?? "").TrimEnd('\\').ToLowerInvariant() : Util.AppKey(i.Exe ?? i.Open, i.Aumid); }

        // ---------- which windows are whose ----------

        // The window that is furthest in front, or the one that has been in it all along.
        Dictionary<SpaceItem, IntPtr> Members(Team t, Dictionary<SpaceItem, IntPtr> known)
        {
            var d = new Dictionary<SpaceItem, IntPtr>(); var open = Windows().Where(w => !Floats(w.H)).ToList(); var used = new HashSet<IntPtr>();
            var folders = t.Items.Any(i => i.Kind == "folder") ? Folders() : new List<KeyValuePair<IntPtr, string>>();
            Func<SpaceItem, IntPtr, bool> fits = (i, h) =>
            {
                if (used.Contains(h)) return false; var w = open.FirstOrDefault(x => x.H == h); if (w == null) return false;
                if (i.Kind == "folder") return folders.Any(f => f.Key == h && TeamKey(new SpaceItem { Kind = "folder", Open = f.Value }) == TeamKey(i));
                return !string.IsNullOrEmpty(i.Aumid) ? i.Aumid == w.Aumid : Named.Same(i.Exe, w.Exe);
            };
            foreach (var i in t.Items)
            {
                IntPtr h; if (known == null || !known.TryGetValue(i, out h) || !fits(i, h)) h = open.Select(w => w.H).FirstOrDefault(x => fits(i, x));
                if (h != IntPtr.Zero) { d[i] = h; used.Add(h); }
            }
            return d;
        }

        // ---------- one place for all ----------

        static Native.RECT Bare(IntPtr h) { Native.RECT r; if (DwmGetWindowAttribute(h, 9, out r, 16) != 0) Native.GetWindowRect(h, out r); return r; }
        static SpaceItem PlaceOf(IntPtr h)
        {
            var p = Placed(new SpaceItem(), h);
            if (p.State == 0) { var r = Bare(h); p.Rect = new[] { r.L, r.T, r.R - r.L, r.B - r.T }; }
            return p;
        }
        static bool Until(Func<bool> done, int ms) { var q = System.Diagnostics.Stopwatch.StartNew(); while (!done()) { if (q.ElapsedMilliseconds > ms) return false; Thread.Sleep(10); } return true; }
        static void Align(IntPtr h, SpaceItem p)
        {
            var r = Spot(p); int style = Native.GetWindowLong(h, -16); bool stiff = (style & 0x50000) == 0; // neither a frame to pull nor a button for the full screen
#if WIN7
            if (Native.IsIconic(h)) Native.Unfold(h);
#endif
            if (Native.IsIconic(h)) { ShowWindowAsync(h, 4); if (!Until(() => !Native.IsIconic(h), 500)) { ShowWindowAsync(h, 9); Until(() => !Native.IsIconic(h), 500); } }
            bool full = p.State == 1 && !stiff;
            if (full && IsZoomed(h) && WF.Screen.FromHandle(h).DeviceName == WF.Screen.FromRectangle(r).DeviceName) return;
            if (IsZoomed(h)) { ShowWindowAsync(h, 4); if (!Until(() => !IsZoomed(h), 200)) { ShowWindowAsync(h, 9); Until(() => !IsZoomed(h), 400); } }
            for (int n = 0; n < 3; n++) // on another screen it takes the new scale first
            {
                Native.RECT w; Native.GetWindowRect(h, out w); var b = Bare(h); var to = r;
                if (stiff) to = new System.Drawing.Rectangle(r.X + (r.Width - (b.R - b.L)) / 2, Math.Max(WF.Screen.FromRectangle(r).WorkingArea.Top, r.Y + (r.Height - (b.B - b.T)) / 2), b.R - b.L, b.B - b.T);
                if (Math.Abs(b.L - to.X) < 2 && Math.Abs(b.T - to.Y) < 2 && Math.Abs(b.R - to.Right) < 2 && Math.Abs(b.B - to.Bottom) < 2) break;
                Native.SetWindowPos(h, IntPtr.Zero, to.X - (b.L - w.L), to.Y - (b.T - w.T), to.Width + (w.R - w.L) - (b.R - b.L), to.Height + (w.B - w.T) - (b.B - b.T), 0x4014u | (stiff ? 1u : 0u));
                Thread.Sleep(30);
            }
            if (full) { ShowWindowAsync(h, 3); Until(() => IsZoomed(h), 400); }
        }
        static bool Foremost(IntPtr h) { return GetAncestor(Native.GetForegroundWindow(), 3) == h; }
        // For a click on a window: it has to be there afterwards. Some do not come to the front when asked, and some lie where nobody can see
        // them, beyond the edge of the screen (a note that is kept hidden there, or a screen that is no longer plugged in).
        public static void Bring(IntPtr h)
        {
            Native.POINT c; Native.GetCursorPos(out c); Native.Activate(h);
            System.Threading.Tasks.Task.Run(() =>
            {
                try
                {
                    bool there = Until(() => There9(h), 700); if (Native.IsHungAppWindow(h)) return;
                    if (!there) { Otherwise(h); return; }
                    if (!Until(() => Foremost(h), 250)) Raise(new List<IntPtr> { h });
                    if (OnScreen(h) || Until(() => OnScreen(h), 600) || !Foremost(h)) return; // may be sliding in by itself
                    Native.RECT r; Native.GetWindowRect(h, out r); var a = WF.Screen.FromPoint(new System.Drawing.Point(c.X, c.Y)).WorkingArea;
                    Native.SetWindowPos(h, IntPtr.Zero, a.Left + Math.Max(0, (a.Width - (r.R - r.L)) / 2), a.Top + Math.Max(0, (a.Height - (r.B - r.T)) / 2), 0, 0, 0x4015);
                }
                catch (Exception e) { Util.Log(e); }
            });
        }
        static bool There9(IntPtr h) { Native.RECT r; return Native.IsWindowVisible(h) && !Native.IsIconic(h) && Native.GetWindowRect(h, out r) && r.R - r.L >= 40 && r.B - r.T >= 40; }
        // Some programs (Foxmail) have an empty window that only stands for them, with the real one behind it or hidden. Asked the way
        // the taskbar asks it, else by its icon beside the clock, else by starting the program again, which brings the one that runs.
        static void Otherwise(IntPtr h)
        {
            uint pid; Native.GetWindowThreadProcessId(h, out pid); string exe = Named.PathOf(pid); if (exe == null) return; string aumid = Native.WindowAumid(h);
            Func<IntPtr> real = () => { IntPtr f = IntPtr.Zero; Native.EnumWindows((x, l) => { uint p; Native.GetWindowThreadProcessId(x, out p); if (p != pid || !There9(x) || (Native.GetWindowLong(x, -20) & 0x08000000) != 0 || Native.Title(x).Length == 0) return true; f = x; return false; }, IntPtr.Zero); return f; };
            Func<int, bool> came = ms => { IntPtr f = IntPtr.Zero; if (!Until(() => (f = real()) != IntPtr.Zero, ms)) return false; Native.Activate(f); if (!Until(() => Foremost(f), 250)) Raise(new List<IntPtr> { f }); return true; };
            if (came(50)) return;
            Native.PostMessage(h, 0x112, new IntPtr(0xF120), IntPtr.Zero); if (came(700)) return;
            if (Recall.Back(exe, aumid) || came(100)) return;
            Util.Start(exe); came(3000);
        }
        // Enough of it to be found.
        internal static bool OnScreen(IntPtr h)
        {
            if (Native.IsIconic(h)) return false; var r = Bare(h); int w = Math.Min(24, (r.R - r.L) / 2), t = Math.Min(24, (r.B - r.T) / 2);
            return WF.Screen.AllScreens.Any(s => { var x = System.Drawing.Rectangle.Intersect(s.Bounds, System.Drawing.Rectangle.FromLTRB(r.L, r.T, Math.Max(r.L, r.R), Math.Max(r.T, r.B))); return x.Width >= w && x.Height >= t; });
        }
        static void ToFront(IntPtr h) { Native.Activate(h); if (!Until(() => Foremost(h), 200) && !Native.IsHungAppWindow(h)) Raise(new List<IntPtr> { h }); }

        // ---------- opening and leafing ----------

        // Puts the windows of a team on one another and starts what is missing. Returns what did not come.
        public Task<List<string>> Gather(Team t, IntPtr front, Dictionary<SpaceItem, IntPtr> known, WF.Screen sc, double room = 0, Action there = null, SpaceItem want = null)
        {
            int turn = ++teamTurn; teamFront = 0; if (there == null) there = () => { };
            return Apart<List<string>>(() =>
            {
                var lost = new List<string>(); Dictionary<SpaceItem, IntPtr> at; IntPtr first;
                Action<SpaceItem, IntPtr> note = (i, h) => { lock (known) known[i] = h; };
                lock (leaf)
                {
                    if (turn != teamTurn) return lost;
                    front = GetAncestor(front, 3); at = Members(t, Copy(known)); foreach (var x in at) note(x.Key, x.Value);
                    first = at.Values.Contains(front) ? front : t.Items.Where(at.ContainsKey).Select(i => at[i]).FirstOrDefault();
                    var from = at.Values.Contains(front) && !Native.IsIconic(front) ? front : IntPtr.Zero;
                    if (from != IntPtr.Zero || t.Place == null)
                    {
                        if (from == IntPtr.Zero) from = Windows().Select(w => w.H).FirstOrDefault(h => at.Values.Contains(h) && !Native.IsIconic(h));
                        t.Place = from != IntPtr.Zero ? PlaceOf(from) : Middle(sc);
                    }
                    // Beside the window there has to be room for the icons.
                    if (room > 0 && t.Place.State == 0) { var s = Spot(t.Place); var a = WF.Screen.FromRectangle(s).WorkingArea; int less = a.Left + (int)Math.Ceiling(room * Screens.ScaleAt(a)) - s.X; if (less > 0 && s.Width - less > 300) t.Place = new SpaceItem { Screen = WF.Screen.FromRectangle(s).DeviceName, Area = new[] { a.Left, a.Top, a.Width, a.Height }, Rect = new[] { s.X + less, s.Y, s.Width - less, s.Height } }; }
                    foreach (var h in at.Values) Align(h, t.Place);
                    if (first != IntPtr.Zero) { Raise(new[] { first }.Concat(at.Values.Where(h => h != first)).ToList()); ToFront(first); }
                }
                if (at.Count > 0) there();
                var missing = t.Items.Where(i => !at.ContainsKey(i)).ToList(); if (missing.Count == 0) return lost;
                foreach (var i in missing.ToList()) { string why = Begin(i); if (why != null) { lost.Add(why); missing.Remove(i); } }
                var fresh = new List<IntPtr>();
                for (int n = 0; n < 100 && missing.Count > 0; n++)
                {
                    Thread.Sleep(200); if (turn != teamTurn) return new List<string>();
                    var now = Members(t, Copy(known));
                    foreach (var i in missing.Where(now.ContainsKey).ToList()) { missing.Remove(i); at[i] = now[i]; note(i, now[i]); fresh.Add(now[i]); lock (leaf) Align(now[i], t.Place); there(); }
                }
                foreach (var i in missing) lost.Add(i.Name + "（没等到窗口）");
                // Many programs go to a place of their own right after they have opened: look again, twice.
                for (int n = 0; n < 2; n++) { Thread.Sleep(n == 0 ? 500 : 900); if (turn != teamTurn) return lost; lock (leaf) foreach (var h in fresh) if (Native.IsWindow(h) && !Native.IsIconic(h)) Align(h, t.Place); }
                if (first == IntPtr.Zero) first = t.Items.Where(at.ContainsKey).Select(i => at[i]).FirstOrDefault(Native.IsWindow);
                IntPtr asked; if (want != null && at.TryGetValue(want, out asked)) first = asked;
                long shown = Interlocked.Read(ref teamFront); if (shown != 0) first = new IntPtr(shown); // changed over meanwhile
                // Only when nobody has gone on to something else meanwhile.
                lock (leaf) if (turn == teamTurn && first != IntPtr.Zero && at.Values.Any(Foremost)) ToFront(first);
                return lost;
            });
        }
        // Null: it is on its way.
        static string Begin(SpaceItem i)
        {
            if (i.Kind == "folder" && !i.Open.StartsWith("::") && !Directory.Exists(i.Open)) return i.Name + "（文件夹不在了）";
            if (i.Kind != "folder" && Recall.Back(i.Exe, i.Aumid)) return null;
            return (i.Kind == "folder" ? Launch("explorer.exe", i.Open.StartsWith("::") ? "shell:" + i.Open : "\"" + i.Open + "\"") : Launch(i.Open, null)) ? null : i.Name + "（打不开）";
        }
        // One program comes to the front, or is started. From: the window of the team it takes the place of, otherwise it stays where it is.
        int oneTurn;
        public Task<string> Single(Team t, SpaceItem i, IntPtr from, Dictionary<SpaceItem, IntPtr> known, Action there)
        {
            int mine = ++oneTurn; if (there == null) there = () => { };
            return Apart<string>(() =>
            {
                IntPtr h; SpaceItem place = null; Dictionary<SpaceItem, IntPtr> at;
                Func<bool> look = () => { at = Members(t, Copy(known)); lock (known) foreach (var x in at) known[x.Key] = x.Value; return at.TryGetValue(i, out h); };
                h = IntPtr.Zero; at = null;
                lock (leaf)
                {
                    bool has = look(); if (from != IntPtr.Zero && at.Values.Contains(from) && !Native.IsIconic(from) && !(has && h == from)) t.Place = place = PlaceOf(from);
                    if (has) { if (place != null) Align(h, place); Interlocked.Exchange(ref teamFront, h.ToInt64()); ToFront(h); there(); return null; }
                }
                string why = Begin(i); if (why != null) return why;
                for (int n = 0; n < 100; n++)
                {
                    if (n > 0) Thread.Sleep(200); if (mine != oneTurn) return null; // on to another one
                    bool has; lock (leaf) { has = look(); if (has && place != null) Align(h, place); } if (!has) continue;
                    there(); if (place == null) return null;
                    // Many programs go to a place of their own right after they have opened.
                    for (int k = 0; k < 2; k++) { Thread.Sleep(k == 0 ? 500 : 900); if (mine != oneTurn || !Native.IsWindow(h) || Native.IsIconic(h)) return null; lock (leaf) Align(h, place); }
                    return null;
                }
                return null;
            });
        }
        static Dictionary<SpaceItem, IntPtr> Copy(Dictionary<SpaceItem, IntPtr> d) { lock (d) return new Dictionary<SpaceItem, IntPtr>(d); }
        static SpaceItem Middle(WF.Screen sc)
        {
            var a = sc.WorkingArea; int w = (int)(a.Width * 0.7), h = (int)(a.Height * 0.8);
            return new SpaceItem { Screen = sc.DeviceName, Area = new[] { a.Left, a.Top, a.Width, a.Height }, Rect = new[] { a.Left + (a.Width - w) / 2, a.Top + (a.Height - h) / 2, w, h } };
        }

        // The next window of the team that is in use, in the place where the present one is. Returns that team, null: nothing to leaf through.
        public Task<Team> Leaf(List<Team> all, Team last, int way, Dictionary<SpaceItem, IntPtr> known)
        {
            return Apart<Team>(() =>
            {
                lock (leaf)
                {
                    IntPtr front = GetAncestor(Native.GetForegroundWindow(), 3); Team t = null; List<IntPtr> l = null;
                    foreach (var x in all.OrderBy(x => x == last ? 0 : 1))
                    {
                        var at = Members(x, Copy(known)); // the window in front is the one that is meant, if the program has several
                        foreach (var i in x.Items) if (front != IntPtr.Zero && at.ContainsKey(i) && at[i] != front && !at.Values.Contains(front) && Members(new Team { Items = { i } }, new Dictionary<SpaceItem, IntPtr> { { i, front } }).Values.Contains(front)) at[i] = front;
                        var hs = x.Items.Where(at.ContainsKey).Select(i => at[i]).ToList();
                        if (hs.Count == 0 || !hs.Contains(front) && x != last) continue;
                        if (t != null && !hs.Contains(front)) continue;
                        t = x; l = hs; lock (known) foreach (var y in at) known[y.Key] = y.Value;
                        if (hs.Contains(front)) break;
                    }
                    if (t == null) return null;
                    int n = l.IndexOf(front);
                    if (n < 0) { var h = Windows().Select(w => w.H).First(l.Contains); if (Native.IsIconic(h) && t.Place != null) Align(h, t.Place); ToFront(h); return t; } // back to it first
                    if (l.Count < 2) return t;
                    var to = l[(n + way + l.Count) % l.Count]; t.Place = PlaceOf(front); Align(to, t.Place); Interlocked.Exchange(ref teamFront, to.ToInt64()); ToFront(to); return t;
                }
            });
        }
    }

    public partial class PanelWindow
    {
        const int TeamMost = 6;
        readonly Dictionary<SpaceItem, IntPtr> teamWindows = new Dictionary<SpaceItem, IntPtr>(); Team lastTeam; TeamWindow teamWindow; bool picking;
        bool TeamsOn { get { return !Store.C.Hidden.Contains("teams"); } }

        // ---------- called up beside the mouse ----------

        void ToggleTeams()
        {
            if (teamWindow != null) { teamWindow.Go(true); return; }
            Native.POINT c; Native.GetCursorPos(out c); ShowTeams(c, Native.GetForegroundWindow());
        }
        void ShowTeams(Native.POINT c, IntPtr before)
        {
            if (teamWindow != null) teamWindow.Go(false);
            var w = new TeamWindow(this, before); teamWindow = w; w.Closed += (s, e) => { if (teamWindow == w) teamWindow = null; };
            var area = WF.Screen.FromPoint(new System.Drawing.Point(c.X, c.Y)).WorkingArea; w.Come(c, area, ScaleOf(area));
        }

        public async void OpenTeam(Team t, IntPtr before, SpaceItem want = null)
        {
            lastTeam = t; Native.POINT c; Native.GetCursorPos(out c); List<string> lost;
            try { lost = await scanner.Gather(t, before, teamWindows, WF.Screen.FromPoint(new System.Drawing.Point(c.X, c.Y)), Store.C.NoStrip || Store.C.StripFree ? 0 : TeamStrip.Wide * StripBy * Store.C.Zoom / 100.0, () => Dispatcher.BeginInvoke(new Action(() => ShowStrip(t))), want); }
            catch (Exception e) { Util.Log(e); lost = new List<string> { e.Message }; }
            Store.Save(); if (shown) scanner.Wake();
            if (lost.Count > 0) Held(() => Ui.Say("「" + t.Title + "」里这些没有打开：\n\n" + string.Join("\n", lost)));
        }
        // Only this one. The icons of the others are beside it then.
        public async void OpenOne(Team t, SpaceItem i, IntPtr from)
        {
            lastTeam = t; string lost;
            try { lost = await scanner.Single(t, i, from, teamWindows, () => Dispatcher.BeginInvoke(new Action(() => ShowStrip(t, i)))); }
            catch (Exception e) { Util.Log(e); lost = i.Name + "：" + e.Message; }
            if (shown) scanner.Wake(); if (lost != null) Held(() => Ui.Say("没有打开：" + lost));
        }
        async void LeafTeam(int way)
        {
            if (Store.C.Teams.Count == 0) return;
            try { var t = await scanner.Leaf(Store.C.Teams.ToList(), lastTeam, way, teamWindows); if (t != null) { if (lastTeam != t || strip == null) { lastTeam = t; ShowStrip(t); } } else if (teamWindow == null) ToggleTeams(); }
            catch (Exception e) { Util.Log(e); }
        }

        // ---------- making and changing ----------

        public FrameworkElement TeamFace(SpaceItem i, double size)
        {
            if (i.Kind != "folder") return FaceFor(new Alert { Exe = i.Exe ?? i.Open, Name = i.Name, Aumid = i.Aumid }, size);
            var img = Ui.Img(size); Icons.Shell(img, i.Open.StartsWith("::") ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe") : i.Open); return img;
        }
        static SpaceItem TeamItem(AppItem a) { return new SpaceItem { Kind = "app", Name = a.Name, Exe = a.Exe ?? a.Path, Aumid = a.Aumid, Open = !string.IsNullOrEmpty(a.Aumid) ? "shell:AppsFolder\\" + a.Aumid : File.Exists(a.Path) ? a.Path : a.Exe }; }
        static bool TeamSame(SpaceItem a, SpaceItem b) { return Scanner.TeamKey(a) == Scanner.TeamKey(b) || a.Kind == "app" && b.Kind == "app" && string.IsNullOrEmpty(a.Aumid) && !string.IsNullOrEmpty(a.Exe) && string.Equals(a.Exe, b.Exe, StringComparison.OrdinalIgnoreCase); }
        static SpaceItem TeamItem(AppEntry a)
        {
            // A web page kept as an app is started by a helper of the browser: it goes by its own name.
            Func<string, bool> program = f => !string.IsNullOrEmpty(f) && f.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && !f.EndsWith("_proxy.exe", StringComparison.OrdinalIgnoreCase) && File.Exists(f);
            string exe = program(a.To) ? a.To : program(a.File) ? a.File : null; return new SpaceItem { Kind = "app", Name = a.Name, Exe = exe, Aumid = exe == null ? a.Id : null, Open = a.Open };
        }
        static SpaceItem TeamItem(SpaceItem i) { return new SpaceItem { Kind = i.Kind == "web" ? "app" : i.Kind, Name = i.Name, Exe = i.Exe, Aumid = i.Aumid, Open = i.Kind == "web" ? i.Exe : i.Open }; }

        void TeamsChanged() { SetHotkey(); StripChanged(); if (lightStrip != null) lightStrip.Use(Store.C.LightTeam); SpacesChanged(); if (shown && !moving) RebuildGrid(); if (settingsOpen && shown) ShowSettings(); }
        public void RenameTeam(Team t) { Held(() => { var r = Ui.Ask("改名", new[] { "名称，留空就用软件的名字" }, new[] { t.Name ?? "" }); if (r == null) return; t.Name = r[0].Length == 0 ? null : r[0]; TeamsChanged(); }); }
        public void RemoveTeam(Team t) { Held(() => { if (!Ui.Sure("删除编组", "删除「" + t.Title + "」？只删这个编组，软件和窗口都不动。", "删除")) return; Store.C.Teams.Remove(t); if (lastTeam == t) lastTeam = null; TeamsChanged(); }); }
        public ContextMenu TeamMenu(Team t, Action first)
        {
            var m = Menu(); m.Items.Add(Ui.Item("全部打开", () => { first(); OpenTeam(t, IntPtr.Zero); })); m.Items.Add(Ui.Item("选择软件…", () => { first(); PickTeam(t); }));
            m.Items.Add(Ui.Item("改名…", () => { first(); RenameTeam(t); })); m.Items.Add(Ui.Item("删除", () => { first(); RemoveTeam(t); }));
            Dress(m); return m;
        }
        // In the menu of an app on the panel.
        MenuItem TeamsFor(AppItem a)
        {
            var m = new MenuItem { Header = "加入编组" };
            foreach (var x in Store.C.Teams.Where(t => t.Items.Count < TeamMost && !t.Items.Any(i => Scanner.TeamKey(i) == a.Key))) { var t = x; m.Items.Add(Ui.Item(t.Title, () => { t.Items.Add(TeamItem(a)); TeamsChanged(); })); }
            m.Items.Add(Ui.Item("新建编组…", () => PickTeam(null, TeamItem(a)))); return m;
        }

        // Which programs, in the order in which they are clicked. After(true): something was made.
        public async void PickTeam(Team t, SpaceItem with = null, Action<bool> after = null)
        {
            if (picking) return; picking = true; bool made = false;
            try
            {
                if (Apps.All.Count == 0) await Apps.Refresh();
                var all = await scanner.Candidates(); var chosen = t != null ? t.Items.ToList() : new List<SpaceItem>(); if (with != null) chosen.Add(with);
                Action<SpaceItem> also = i => { if (!all.Any(x => Scanner.TeamKey(x) == Scanner.TeamKey(i))) all.Add(i); };
                foreach (var i in Enumerable.Reverse(chosen)) { int k = all.FindIndex(x => Scanner.TeamKey(x) == Scanner.TeamKey(i)); if (k >= 0) all.RemoveAt(k); all.Insert(0, i); }
                foreach (var a in Store.C.Apps) also(TeamItem(a));
                foreach (var f in Store.C.Shelf.Where(f => !f.IsGroup && Directory.Exists(f.Path))) also(new SpaceItem { Kind = "folder", Name = f.Title, Open = f.Path });
                Held(() => made = PickDialog(t, all, chosen));
            }
            catch (Exception e) { Util.Log(e); Held(() => Ui.Say("没能读出打开的软件：" + e.Message)); }
            finally { picking = false; }
            if (after != null) after(made);
        }
        bool PickDialog(Team t, List<SpaceItem> all, List<SpaceItem> chosen)
        {
            int most = t != null && t == Store.C.LightTeam ? LightMost : TeamMost; var p = new StackPanel(); var ok = new Button { Content = "保存", IsDefault = true }; var no = new Button { Content = "取消", IsCancel = true };
            p.Children.Add(Note("点选 1 到 " + most + " 个，图标按点的顺序排。没列出来的，输名字搜。"));
            var find = new TextBox { Margin = new Thickness(1, 8, 1, 0) }; p.Children.Add(find); var tiles = new WrapPanel { Margin = new Thickness(0, 0, 6, 0) }; Action fill = null; List<SpaceItem> seen = all; string asked = "";
            Action<SpaceItem> pick = i => { if (!chosen.Remove(i) && chosen.Count < most) { chosen.Add(i); if (!all.Contains(i)) all.Insert(0, i); } fill(); };
            fill = () =>
            {
                tiles.Children.Clear(); ok.IsEnabled = chosen.Count > 0; ok.Opacity = ok.IsEnabled ? 1 : 0.5;
                string q = find.Text.Trim();
                if (q.Length == 0) seen = all;
                else if (q != asked || seen == all) // those in the list and everything that is installed
                    seen = all.Where(x => x.Name.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0).Concat(Apps.Find(q).Select(a => TeamItem(a)).Select(x => all.FirstOrDefault(y => TeamSame(x, y)) ?? x)).GroupBy(Scanner.TeamKey).Select(x => x.First()).ToList();
                asked = q; if (seen.Count == 0) { var none = Ui.Text("没找到「" + q + "」", 12.5, Theme.Sub); none.Margin = new Thickness(9, 8, 0, 8); tiles.Children.Add(none); }
                foreach (var x in seen)
                {
                    var i = x; int n = chosen.IndexOf(i); var d = new DockPanel { Width = 142 };
                    var icon = TeamFace(i, 22); icon.Margin = new Thickness(0, 0, 8, 0); DockPanel.SetDock(icon, Dock.Left); d.Children.Add(icon);
                    if (n >= 0) { var no2 = Ui.Text((n + 1).ToString(), 12, Theme.Accent, true); no2.Margin = new Thickness(6, 0, 0, 0); DockPanel.SetDock(no2, Dock.Right); d.Children.Add(no2); }
                    d.Children.Add(Ui.Text(i.Name, 12.5, Theme.Text));
                    var b = Ui.Hoverable(d, 9, n >= 0 ? Theme.Active : null); b.Padding = new Thickness(8, 6, 8, 6); b.Margin = new Thickness(2); b.BorderThickness = new Thickness(1); b.BorderBrush = n >= 0 ? Theme.Accent : Brushes.Transparent; b.Tag = i; b.Cursor = Cursors.Hand;
                    Ui.Click(b, () => { pick(i); }); tiles.Children.Add(b);
                }
            };
            fill(); find.TextChanged += (s, e) => fill();
            find.PreviewKeyDown += (s, e) => { if (e.Key != Key.Enter || find.Text.Trim().Length == 0) return; e.Handled = true; if (seen.Count > 0) { pick(seen[0]); find.Text = ""; } };
            var list = Scroll(tiles); list.Height = 264; list.Margin = new Thickness(0, 8, -8, 0); p.Children.Add(list); Fade(list);
            // A workspace has done the choosing already.
            var spaces = Store.C.Spaces.Select(s => new { s, l = s.Items.Where(i => !i.Out && i.Kind != "file").Select(i => TeamItem(i)).GroupBy(Scanner.TeamKey).Select(g => g.First()).Take(TeamMost).ToList() }).Where(x => x.l.Count > 1).Take(5).ToList();
            if (spaces.Count > 0)
            {
                var row = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) }; var from = Ui.Text("照工作区选", 12.5, Theme.Sub); from.Margin = new Thickness(1, 0, 6, 0); row.Children.Add(from);
                foreach (var x in spaces) { var s = x; var b = Pill(s.s.Name); b.Margin = new Thickness(2); Ui.Click(b, () => { chosen.Clear(); foreach (var i in s.l) { var have = all.FirstOrDefault(y => Scanner.TeamKey(y) == Scanner.TeamKey(i)); if (have == null) all.Insert(0, have = i); chosen.Add(have); } fill(); }); row.Children.Add(b); }
                p.Children.Add(row);
            }
            var w = Ui.Dialog(t == null ? "新建编组" : "选择软件", p, no, ok); ok.Click += (s, e) => w.DialogResult = true; w.Loaded += (s, e) => find.Focus();
            if (w.ShowDialog() != true || chosen.Count < 1) return false;
            if (t == null) Store.C.Teams.Add(t = new Team { Id = Guid.NewGuid().ToString("N") });
            t.Items = chosen; TeamsChanged(); return true;
        }

        // ---------- in the pages ----------

        void TeamsPage(Panel p)
        {
            DialPage(p); Heading(p, "应用编组"); var g = Group(p); Block(g, "使用应用编组", "teams"); if (!TeamsOn) return;
            Heading(p, "呼出和切换"); g = Group(p); TeamKeys(g);
            TeamList(p, "我的编组");
        }
        void TeamList(Panel p, string head = "应用编组")
        {
            if (!TeamsOn) return; var c = Store.C;
            Heading(p, head); var g = Group(p);
            foreach (var x in c.Teams)
            {
                var t = x; var tools = new StackPanel { Orientation = Orientation.Horizontal };
                tools.Children.Add(Ui.Button("\uE70F", "选择软件", () => PickTeam(t), 28, 12)); tools.Children.Add(Ui.Button("\uE711", "删除", () => RemoveTeam(t), 28, 11));
                var d = Line(g, t.Title, tools); d.Background = Brushes.Transparent; d.Cursor = Cursors.Hand; d.ContextMenu = TeamMenu(t, () => { });
                var faces = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(1, 0, 10, 0) }; foreach (var i in t.Items.Take(3)) { var f = TeamFace(i, 20); f.Margin = new Thickness(0, 0, 3, 0); faces.Children.Add(f); }
                DockPanel.SetDock(faces, Dock.Left); d.Children.Insert(0, faces); Ui.Click(d, () => { OpenTeam(t, IntPtr.Zero); Leave(); });
            }
            Link(g, "\uE710", "新建编组…", () => PickTeam(null));
            string call = c.TeamCall < 2 ? "连按两下 " + (c.TeamCall == 1 ? "Ctrl" : "Alt") + "，编组就出现在鼠标旁边。" : c.TeamCall == 3 && c.TeamKey != 0 ? "按 " + KeyName(c.TeamMods, c.TeamKey) + "，编组就出现在鼠标旁边。" : "";
            var note = Note(call + "点里面的图标，就打开那一个软件。点上面的一组是全部打开，窗口叠在同一个位置。" + (c.NoStrip ? "" : "打开后点窗口左边的小图标来切换。"));
            note.Margin = new Thickness(8, 10, 8, 0); p.Children.Add(note);
        }
        void TeamKeys(Panel g)
        {
            if (!TeamsOn) return; var c = Store.C; bool any = c.Teams.Count > 0;
            Action<string, int, int, int, bool> line = (label, which, mods, key, works) => { var k = Pill(KeyName(mods, key) + (key != 0 && !works ? "（被占用）" : "")); Ui.Click(k, () => AskHotkey(which)); Line(g, label, k); };
            int[] ways = { 0, 1, 3, 2 };
            Choice(g, "呼出编组", new[] { "双击 Alt", "双击 Ctrl", "自定义", "关" }, Array.IndexOf(ways, c.TeamCall), i =>
            {
                int was = c.TeamCall; c.TeamCall = ways[i]; if (c.TeamCall == 3 && c.TeamKey == 0) { AskHotkey(4); if (c.TeamKey == 0) c.TeamCall = was; }
                Store.Save(); SetHotkey(); ShowSettings();
            });
            if (c.TeamCall != 2) Choice(g, "呼出时的样子", new[] { "磨砂", "液态玻璃" }, c.TeamLook == 1 ? 1 : 0, i => { c.TeamLook = i; Store.Save(); ShowSettings(); });
            if (c.TeamCall == 3) line("自定义的按键", 4, c.TeamMods, c.TeamKey, TeamKeyWorks);
            Toggle(g, "窗口旁边的吸附小图标条", !c.NoStrip, v => { c.NoStrip = !v; Store.Save(); if (v && lastTeam != null) ShowStrip(lastTeam); else StripChanged(); ShowSettings(); }, "从编组打开软件后，贴在窗口旁边，点图标就切换。");
            line("编组里切到下一个", 2, c.NextMods, c.NextKey, NextKeyWorks || !any); line("编组里切到上一个", 3, c.PrevMods, c.PrevKey, PrevKeyWorks || !any);
        }
    }

    // The teams as pills of frosted glass, fanned out above the mouse.
    public class TeamWindow : Window
    {
        const double Tall = 42, Cell = 36, Pitch = 53, First = 52, Away = 44, Edge = 26, Aside = 60; const int Most = 8;
        class Pill { public Border Face; public FrameworkElement Whole; public Action Act; public double W, X, Y, Tilt; public ScaleTransform Size = new ScaleTransform(); public TranslateTransform At = new TranslateTransform(); public Transform All; }
        readonly PanelWindow owner; readonly IntPtr hwnd, before; readonly Canvas all = new Canvas(); readonly List<Pill> pills = new List<Pill>(); readonly System.Windows.Shapes.Rectangle glass = new System.Windows.Shapes.Rectangle(); int at = -1; bool gone, menu, moves; double hubX, hubY; readonly bool clear = Store.C.TeamLook == 1;
        Border drop; DispatcherTimer dropLater, watch; DateTime came; int fetched; IntPtr seen;

        public TeamWindow(PanelWindow panel, IntPtr front)
        {
            owner = panel; before = front; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = null; ShowInTaskbar = false; Topmost = true; ResizeMode = ResizeMode.NoResize;
            Title = "Portside"; FontFamily = Theme.Font; Content = all; Width = Height = 10; TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal); // tilted
            hwnd = new WindowInteropHelper(this).EnsureHandle(); Native.SetWindowLong(hwnd, -20, Native.GetWindowLong(hwnd, -20) | 0x80);
            // Right after it has come Windows may take the keyboard away again without anybody having clicked: it is fetched back.
            Deactivated += (s, e) =>
            {
                if (menu || gone) return;
                if ((DateTime.UtcNow - came).TotalMilliseconds > 400 || Native.GetAsyncKeyState(1) < 0) { Go(false); return; }
                if (fetched++ < 2) Dispatcher.BeginInvoke(new Action(() => { if (!gone && !IsActive) { Native.Activate(hwnd); Activate(); } }), DispatcherPriority.Background);
            };
            PreviewKeyDown += (s, e) => Pressed(e);
            // Every press beside the pills puts them away, on their shadow too. WPF may think it has the keyboard when it has not,
            // so neither that nor asking now and then is relied on: Windows reports each press.
            HwndSource.FromHwnd(hwnd).AddHook((IntPtr h, int m, IntPtr w, IntPtr l, ref bool done) => { if (m == 0xFF && PanelWindow.RawPress(l)) Clicked(); return IntPtr.Zero; });
            PanelWindow.ListenPresses(hwnd);
            // And so does another window that comes to the front, or Esc while something else has the keyboard.
            watch = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) }; watch.Tick += (s, e) =>
            {
                if (menu) { seen = IntPtr.Zero; return; }
                IntPtr f = Native.GetForegroundWindow(); if (f == hwnd || f == IntPtr.Zero || (DateTime.UtcNow - came).TotalMilliseconds < 400) return;
                if (Native.GetAsyncKeyState(27) < 0 || seen != IntPtr.Zero && f != seen) { Go(false); return; }
                seen = f;
            };
            watch.Start();
            Closed += (s, e) => { watch.Stop(); if (dropLater != null) dropLater.Stop(); };
        }

        void Clicked()
        {
            if (gone || menu || !IsVisible) return; Native.POINT c; Native.GetCursorPos(out c); var p = all.PointFromScreen(new Point(c.X, c.Y));
            if (!pills.Any(x => Holds(x.Face, p)) && !(drop != null && Holds(drop, p))) Go(false);
        }
        bool Holds(FrameworkElement f, Point p) { var t = all.TransformToDescendant(f); return t != null && new Rect(f.RenderSize).Contains(t.Transform(p)); }

        // back: the window that was in front gets the keyboard again.
        public void Go(bool back)
        {
            if (gone) return; gone = true; watch.Stop(); PanelWindow.ListenPresses(IntPtr.Zero); owner.TeamsGone(this); all.IsHitTestVisible = false; if (back && IsActive && before != IntPtr.Zero) Native.Activate(before);
            if (!moves) { Close(); return; }
            // Together again, into the plus.
            var time = TimeSpan.FromMilliseconds(130); IEasingFunction ease = new CubicEase { EasingMode = EasingMode.EaseIn };
            foreach (var p in pills) Run(p, 0.6, hubX + (p.X - hubX) * 0.55, hubY + (p.Y - hubY) * 0.55, time, TimeSpan.Zero, ease);
            var fade = new DoubleAnimation(0, time); fade.Completed += (s, e) => Close(); all.BeginAnimation(OpacityProperty, fade);
        }
        static void Run(Pill p, double size, double x, double y, TimeSpan time, TimeSpan begin, IEasingFunction ease)
        {
            Action<Animatable, DependencyProperty, double> go = (o, d, v) => o.BeginAnimation(d, new DoubleAnimation(v, time) { BeginTime = begin, EasingFunction = ease });
            go(p.Size, ScaleTransform.ScaleXProperty, size); go(p.Size, ScaleTransform.ScaleYProperty, size); go(p.At, TranslateTransform.XProperty, x); go(p.At, TranslateTransform.YProperty, y);
        }

        public void Come(Native.POINT c, System.Drawing.Rectangle area, double scale)
        {
            Action make = () => { Go(false); owner.PickTeam(null, null, made => { if (made) Dispatcher.BeginInvoke(new Action(() => owner.TeamsAgain(c, before))); }); };
            var teams = Store.C.Teams.Take(Most).ToList();
            if (teams.Count == 0) { var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center }; var g = Ui.Glyph("\uE710", 13, Theme.Text); g.Margin = new Thickness(0, 0, 8, 0); row.Children.Add(g); row.Children.Add(Ui.Text("添加常用软件", 13, Theme.Text)); Add(row, new Thickness(15, 0, 17, 0), make); }
            else { var b = Add(Ui.Glyph("\uE710", 15, Theme.Text), new Thickness(0), make); b.Face.Width = Tall; }
            foreach (var x in teams)
            {
                var t = x; var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                // Each icon opens its own program. The cells touch, so that nothing lies between them.
                Action<SpaceItem> one = i => { Go(false); owner.OpenOne(t, i, IntPtr.Zero); }; Action whole = () => { Go(false); owner.OpenTeam(t, before); };
                foreach (var y in t.Items)
                {
                    var i = y; var f = owner.TeamFace(i, 26); f.HorizontalAlignment = HorizontalAlignment.Center; f.VerticalAlignment = VerticalAlignment.Center; var big = new ScaleTransform(); f.RenderTransformOrigin = new Point(0.5, 0.5); f.RenderTransform = big;
                    var cell = new Border { Width = Cell, Height = Tall - 3, Background = Brushes.Transparent, Child = f, Tag = i }; Ui.Tip(cell, i.Name, System.Windows.Controls.Primitives.PlacementMode.Top);
                    cell.MouseEnter += (s, e) => big.ScaleX = big.ScaleY = 1.18; cell.MouseLeave += (s, e) => big.ScaleX = big.ScaleY = 1; Ui.Click(cell, () => one(i)); row.Children.Add(cell);
                }
                if (!string.IsNullOrEmpty(t.Name)) { var n = Ui.Text(t.Name, 12.5, Theme.Text); n.MaxWidth = 110; n.Margin = new Thickness(4, 0, 11, 0); Ui.Tip(n, "全部打开", System.Windows.Controls.Primitives.PlacementMode.Top); Ui.Click(n, whole); row.Children.Add(n); }
                var b = Add(row, new Thickness(4, 0, 4, 0), whole, () => { if (t.Items.Count > 0) one(t.Items[Math.Max(0, Math.Min(t.Items.Count - 1, (int)(Mouse.GetPosition(row).X / Cell)))]); }); b.Face.Tag = t;
                b.Face.MouseRightButtonUp += (s, e) =>
                {
                    e.Handled = true; menu = true; var m = owner.TeamMenu(t, () => Go(false)); m.PlacementTarget = b.Face; m.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
                    m.Closed += (o, a) => { menu = false; if (!IsActive) Go(false); }; m.IsOpen = true;
                };
            }

            // The plus is next to the mouse, the teams go on from there, each tilted a little more. Without room above it is turned over.
            int count = teams.Count; double reach = Away + Tall / 2 + (count == 0 ? 0 : First + (count - 1) * Pitch) + Tall + Edge, left = 0, right = 0, top = 0, bottom = 0;
            int way = c.Y - reach * scale >= area.Top || c.Y - area.Top > area.Bottom - c.Y ? -1 : 1; bool first = true;
            for (int n = 0; n < pills.Count; n++)
            {
                var p = pills[n]; p.Whole.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity)); p.W = Math.Ceiling(p.Whole.DesiredSize.Width); int k = n - 1;
                if (n > 0) { p.Tilt = -way * Math.Min(16, 3.5 + 3.4 * k); p.X = Tall / 2 + 3 + 4 * k + k * k - p.W / 2; p.Y = way * (First + k * Pitch); }
                double r = p.Tilt * Math.PI / 180, w = (Math.Abs(p.W * Math.Cos(r)) + Math.Abs(Tall * Math.Sin(r))) / 2, h = (Math.Abs(p.W * Math.Sin(r)) + Math.Abs(Tall * Math.Cos(r))) / 2;
                if (first || p.X - w < left) left = p.X - w; if (first || p.X + w > right) right = p.X + w; if (first || p.Y - h < top) top = p.Y - h; if (first || p.Y + h > bottom) bottom = p.Y + h; first = false;
            }
            left -= Edge; right += count > 0 ? Aside : Edge; top -= Edge; bottom += Edge; hubX = -left; hubY = -top; Width = Math.Ceiling(right - left); Height = Math.Ceiling(bottom - top);
            int px = (int)Math.Max(area.Left, Math.Min(area.Right - Width * scale, c.X + left * scale)), py = (int)Math.Max(area.Top, Math.Min(area.Bottom - Height * scale, c.Y + (way * (way < 0 ? Away : Away + 8) + top) * scale)), pw = (int)Math.Ceiling(Width * scale), ph = (int)Math.Ceiling(Height * scale);

            glass.Width = Width; glass.Height = Height; Brush liquid = null;
            if (clear)
            {
                var drops = pills.Select(p => new Liquid.Drop { X = (p.X + hubX) * scale, Y = (p.Y + hubY) * scale, W = p.W * scale, H = Tall * scale, Turn = p.Tilt }).ToArray(); liquid = Liquid.Make(px, py, pw, ph, scale, Theme.Dark, drops);
                // Signs and names have to stand out from whatever is behind.
                if (liquid != null) for (int n = 0; n < pills.Count; n++) { bool deep = drops[n].Light < 135; var ink = new SolidColorBrush(deep ? Colors.White : Color.FromRgb(0x14, 0x16, 0x1A)); foreach (var x in Words(pills[n].Face)) { x.Foreground = ink; if (x.FontFamily != Theme.Icons) x.FontWeight = FontWeights.SemiBold; } }
            }
            var behind = liquid != null ? null : Glass.Capture(px, py, pw, ph, scale);
            glass.Fill = liquid ?? (behind == null ? new SolidColorBrush(Theme.Dark ? Color.FromRgb(0x3A, 0x3B, 0x3F) : Color.FromRgb(0xE4, 0xE4, 0xE8)) : behind.Render(0, 0, pw, ph, 0, scale, Theme.Dark, true, Theme.Dark ? 0.7 : 0.5, null)); Glass.Forget();
            var shape = new GeometryGroup { FillRule = FillRule.Nonzero }; all.Children.Insert(pills.Count, glass); moves = !Store.C.NoMotion && SystemParameters.ClientAreaAnimation;
            foreach (var p in pills)
            {
                p.X += hubX; p.Y += hubY; var t = new TransformGroup(); t.Children.Add(new TranslateTransform(-p.W / 2, -Tall / 2)); t.Children.Add(p.Size); t.Children.Add(new RotateTransform(p.Tilt)); t.Children.Add(p.At); p.All = t;
                p.At.X = p.X; p.At.Y = p.Y; p.Whole.RenderTransform = t; shape.Children.Add(new RectangleGeometry(new Rect(0.5, 0.5, p.W - 1, Tall - 1), Tall / 2, Tall / 2, t)); var under = (Border)all.Children[pills.IndexOf(p)]; under.Width = p.W; under.RenderTransform = t;
                if (clear) { under.Width = p.W - 2; under.Height = Tall - 2; under.Margin = new Thickness(1); under.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 20, ShadowDepth = 4, Direction = 270, Opacity = 0.22 }; }
            }
            glass.Clip = shape;
            Native.SetWindowPos(hwnd, IntPtr.Zero, px, py, 0, 0, 0x15); Screens.Fit(this, hwnd, scale); Native.SetWindowPos(hwnd, new IntPtr(-1), px, py, 0, 0, 0x11);
            if (moves)
            {
                all.Opacity = 0; all.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(120)));
                for (int n = 0; n < pills.Count; n++) { var p = pills[n]; p.Size.ScaleX = p.Size.ScaleY = 0.6; p.At.X = hubX + (p.X - hubX) * 0.4; p.At.Y = hubY + (p.Y - hubY) * 0.4; Run(p, 1, p.X, p.Y, TimeSpan.FromMilliseconds(260), TimeSpan.FromMilliseconds(14 * n), new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.4 }); }
            }
            came = DateTime.UtcNow; Show(); Native.Activate(hwnd); Activate();
        }

        // First the shadows, then one sheet of glass cut to all the shapes, then what is on it.
        Pill Add(UIElement inside, Thickness pad, Action act, Action press = null)
        {
            var round = new CornerRadius(Tall / 2); var p = new Pill { Act = act }; int n = pills.Count;
            all.Children.Insert(n, new Border { Height = Tall, CornerRadius = round, Background = new SolidColorBrush(Theme.Dark ? Color.FromRgb(0x3A, 0x3B, 0x3F) : Color.FromRgb(0xDA, 0xDA, 0xDE)), Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 16, ShadowDepth = 3, Direction = 270, Opacity = 0.25 } });
            var b = p.Face = new Border { Height = Tall, Background = Brushes.Transparent, BorderThickness = new Thickness(1.5), CornerRadius = round, Padding = pad, Child = inside, Cursor = Cursors.Hand }; p.Whole = b;
            b.MouseEnter += (s, e) => Mark(n); b.MouseLeave += (s, e) => { if (at == n && !(drop != null && drop.IsMouseOver)) Mark(-1); };
            Ui.Click(b, press ?? act); all.Children.Add(b); pills.Add(p); Edges(p, false); return p;
        }
        static IEnumerable<TextBlock> Words(DependencyObject o)
        {
            var t = o as TextBlock; if (t != null) { yield return t; yield break; }
            foreach (var c in LogicalTreeHelper.GetChildren(o)) { var d = c as DependencyObject; if (d != null) foreach (var x in Words(d)) yield return x; }
        }
        void Edges(Pill p, bool on)
        {
            if (clear) { p.Face.BorderBrush = Brushes.Transparent; p.Face.Background = on ? new SolidColorBrush(Color.FromArgb(0x38, 255, 255, 255)) : Brushes.Transparent; return; } // the glass has its own rim
            var rim = new LinearGradientBrush { StartPoint = new Point(0.1, 0), EndPoint = new Point(0.9, 1) }; double much = on ? 1 : Theme.Dark ? 0.5 : 0.92; // light gathers along the rim
            foreach (var s in new[] { new[] { 1.0, 0 }, new[] { 0.45, 0.35 }, new[] { on ? 0.7 : 0.2, 0.6 }, new[] { 0.85, 1.0 } }) rim.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(255 * much * s[0]), 255, 255, 255), s[1])); p.Face.BorderBrush = rim;
            p.Face.Background = on ? new SolidColorBrush(Color.FromArgb((byte)(Theme.Dark ? 0x22 : 0x4C), 255, 255, 255)) : (Brush)new LinearGradientBrush(Color.FromArgb((byte)(Theme.Dark ? 0x26 : 0x66), 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90);
        }
        void Mark(int n)
        {
            if (gone) return; at = n; for (int i = 0; i < pills.Count; i++) Edges(pills[i], i == n);
            if (dropLater != null) dropLater.Stop(); if (drop != null && drop.Tag != (n < 0 ? null : pills[n])) { all.Children.Remove(drop); drop = null; }
            if (n < 1 || drop != null) return;
            dropLater = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) }; dropLater.Tick += (s, e) => { dropLater.Stop(); if (at == n && !gone) Offer(pills[n]); }; dropLater.Start();
        }
        // Resting on one offers to take it apart.
        void Offer(Pill p)
        {
            var t = (Team)p.Face.Tag; double size = 32, r = p.Tilt * Math.PI / 180, far = p.W / 2 + 2 + size / 2;
            var b = drop = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size / 2), Tag = p, Cursor = Cursors.Hand, Background = new SolidColorBrush(Theme.Dark ? Color.FromRgb(0x4A, 0x4B, 0x50) : Color.FromRgb(0xD4, 0xD4, 0xD8)), BorderBrush = new SolidColorBrush(Color.FromArgb(0x70, 255, 255, 255)), BorderThickness = new Thickness(1) };
            var word = Ui.Text("解散", 10.5, Theme.Text); word.HorizontalAlignment = HorizontalAlignment.Center; b.Child = word;
            Canvas.SetLeft(b, p.X + far * Math.Cos(r) - size / 2); Canvas.SetTop(b, p.Y + far * Math.Sin(r) - size / 2);
            b.MouseLeave += (s, e) => { if (!p.Face.IsMouseOver) Mark(-1); }; Ui.Click(b, () => { Go(true); owner.DropTeam(t); });
            all.Children.Add(b); if (moves) b.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(120)));
        }

        // The plus is the first one, the teams follow.
        void Pressed(KeyEventArgs e)
        {
            var k = e.Key == Key.System ? e.SystemKey : e.Key == Key.ImeProcessed ? e.ImeProcessedKey : e.Key; int n = k >= Key.D1 && k <= Key.D9 ? k - Key.D1 : k >= Key.NumPad1 && k <= Key.NumPad9 ? k - Key.NumPad1 : -1, last = pills.Count;
            if (k == Key.Escape) Go(true);
            else if (k == Key.Up || k == Key.Tab) Mark(at < 0 ? Math.Min(1, last - 1) : (at + 1) % last);
            else if (k == Key.Down) Mark(at <= 0 ? last - 1 : at - 1);
            else if (k == Key.Enter || k == Key.Space) { if (at >= 0) pills[at].Act(); }
            else if (n >= 0 && n + 1 < last) pills[n + 1].Act();
            else return;
            e.Handled = true;
        }
    }

    public partial class PanelWindow
    {
        public void TeamsAgain(Native.POINT c, IntPtr before) { ShowTeams(c, before); }
        public void TeamsGone(TeamWindow w) { if (teamWindow == w) teamWindow = null; }
        public void DropTeam(Team t) { Store.C.Teams.Remove(t); if (lastTeam == t) lastTeam = null; TeamsChanged(); } // the windows stay as they are
    }
}
