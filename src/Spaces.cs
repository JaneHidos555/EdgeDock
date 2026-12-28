using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Automation;
using WF = System.Windows.Forms;

namespace EdgeDock
{
    // A set of programs, web pages and folders with the places of their windows, to be brought back with one click.
    public class Space { public string Id, Name; public bool Clear, Shut; public List<SpaceItem> Items = new List<SpaceItem>(); } // Clear: put all other windows away, Shut: what was closed stays closed
    public class SpaceItem
    {
        public string Kind, Name, Title, Exe, Aumid, Open; // Kind: app, web, folder, file. Open: what is started
        public string Profile, Root; public List<string> Urls, Titles; // of a browser
        public int[] Rect, Area; public string Screen; public int State; // left, top, width, height in pixels; State 1: maximized, 2: minimized
        public bool Behind; // was covered by others
        public int Pick; // 0: as it comes, 1: wanted, 2: not wanted
        [System.Web.Script.Serialization.ScriptIgnore] public bool Unseen { get { return State == 2 || Behind; } }
        [System.Web.Script.Serialization.ScriptIgnore] public bool Out { get { return Pick == 2 || Pick == 0 && Unseen; } } // one works with what one sees
    }

    public partial class Scanner
    {
        [StructLayout(LayoutKind.Sequential)] struct PLACEMENT { public int size, flags, show, minX, minY, maxX, maxY, left, top, right, bottom; }
        [DllImport("user32.dll")] static extern bool GetWindowPlacement(IntPtr h, ref PLACEMENT p);
        [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
        [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr h, int show);

        static Task<T> Apart<T>(Func<T> f)
        {
            var done = new TaskCompletionSource<T>();
            var t = new Thread(() => { try { done.SetResult(f()); } catch (Exception e) { done.SetException(e); } }) { IsBackground = true };
            t.SetApartmentState(ApartmentState.STA); t.Start(); return done.Task;
        }

        // ---------- keeping ----------

        public Task<List<SpaceItem>> Capture() { return Apart<List<SpaceItem>>(() => Capture(w => true)); }
        List<SpaceItem> Capture(Func<IntPtr, bool> only)
        {
            var l = new List<SpaceItem>(); var folders = Folders(); var open = Windows().Where(w => !Floats(w.H)).ToList(); var hidden = Covered(open.Select(w => w.H).ToList());
            foreach (var w in open.Where(x => only(x.H)))
            {
                int from = l.Count; Keep(w, l, folders);
                foreach (var i in l.Skip(from)) i.Behind = hidden.Contains(w.H);
            }
            return l;
        }
        void Keep(Win w, List<SpaceItem> l, List<KeyValuePair<IntPtr, string>> folders)
        {
            if (Native.Class(w.H) == "CabinetWClass")
            {
                foreach (var f in folders.Where(x => x.Key == w.H)) l.Add(Placed(new SpaceItem { Kind = "folder", Name = f.Value.StartsWith("::") ? w.Title : Util.FileTitle(f.Value), Open = f.Value }, w.H));
                return;
            }
            if (w.Exe.EndsWith("\\explorer.exe", StringComparison.OrdinalIgnoreCase)) return;
            string own = Native.WindowAumid(w.H); var app = own == null ? null : Apps.All.FirstOrDefault(a => a.Id == own); // a web page kept as an app has a name of its own
            if (Browsers.Contains(w.Proc) && (app == null || Named.Same(app.To, w.Exe)))
            {
                if (Hidden.IsMatch(w.Title)) return; // never written down
                var web = Web(w); if (web != null) l.Add(Placed(web, w.H));
                return;
            }
            string exe = w.Exe, name = app != null ? app.Name : Named.Of(w.Exe, w.Pid, w.Aumid, w.H);
            if (string.IsNullOrEmpty(w.Aumid) && app == null)
            {
                exe = Named.Main(w.Exe, name);
                if (Named.IsHost(exe)) return; // could not be started again by itself
                if (exe != w.Exe && l.Any(x => x.Kind == "app" && Named.Same(x.Exe, exe))) return; // a helper of one that is there
            }
            if (app == null) app = Apps.All.Where(a => a.Id != null && string.Equals(a.To, exe, StringComparison.OrdinalIgnoreCase)).OrderBy(a => a.Name.Length).FirstOrDefault();
            l.Add(Placed(new SpaceItem { Kind = "app", Name = name, Title = w.Title, Exe = w.Exe, Aumid = w.Aumid, Open = !string.IsNullOrEmpty(w.Aumid) ? "shell:AppsFolder\\" + w.Aumid : app != null ? app.Open : exe }, w.H));
        }

        // Little bars that float above everything (the island of another program) are no part of what one works with.
        static bool Floats(IntPtr h)
        {
            int ex = Native.GetWindowLong(h, -20); if ((ex & 8) != 0 && (ex & 0x80020) != 0) return true;
            if ((Native.GetWindowLong(h, -16) & 0x40000) != 0 || Native.IsIconic(h) || IsZoomed(h)) return false;
            // Without a frame and of a fixed size: such a bar too, unless it fills the screen like a game.
            Native.RECT w, c; Native.GetWindowRect(h, out w); if (!GetClientRect(h, out c) || c.R != w.R - w.L || c.B != w.B - w.T) return false;
            var b = WF.Screen.FromHandle(h).Bounds; return c.R < b.Width || c.B < b.Height;
        }
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h, out Native.RECT r);

        // Puts windows before all others, the first one foremost. Windows ignores a plain request while another program is in use.
        static void Raise(List<IntPtr> l)
        {
            l = l.Where(h => h != IntPtr.Zero && Native.IsWindow(h) && !Native.IsIconic(h)).ToList(); if (l.Count == 0) return;
            for (int n = 0; n < 3 && !InFront(l); n++)
            {
                foreach (var h in Enumerable.Reverse(l))
                {
                    if (n > 0) Native.Activate(h);
                    bool pinned = (Native.GetWindowLong(h, -20) & 8) != 0;
                    Native.SetWindowPos(h, new IntPtr(-1), 0, 0, 0, 0, 0x4013); if (!pinned) Native.SetWindowPos(h, new IntPtr(-2), 0, 0, 0, 0, 0x4013);
                    Thread.Sleep(15);
                }
                Native.Activate(l[0]); Thread.Sleep(120);
            }
        }
        // Are they the first ordinary windows, in this order?
        static bool InFront(List<IntPtr> l)
        {
            int at = 0; bool ok = true;
            Native.EnumWindows((h, p) =>
            {
                if (at < l.Count && h == l[at]) { at++; return at < l.Count; }
                int cloaked, ex = Native.GetWindowLong(h, -20); if (!l.Contains(h) && (!Native.IsWindowVisible(h) || Native.IsIconic(h) || (ex & 0x08000088) != 0)) return true;
                Native.RECT r; Native.GetWindowRect(h, out r); if (r.R - r.L < 60 || r.B - r.T < 40) return true;
                if (DwmGetCloak(h, 14, out cloaked, 4) == 0 && cloaked != 0) return true;
                ok = false; return false;
            }, IntPtr.Zero);
            return ok && at == l.Count;
        }
        [DllImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute")] static extern int DwmGetCloak(IntPtr h, int what, out int v, int size);

        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int what, out Native.RECT r, int size);
        // Windows of which next to nothing can be seen. The list goes from the front to the back.
        static HashSet<IntPtr> Covered(List<IntPtr> all)
        {
            var shown = all.Where(h => !Native.IsIconic(h)).ToList();
            var rects = shown.Select(h =>
            {
                Native.RECT r; if (DwmGetWindowAttribute(h, 9, out r, 16) != 0) Native.GetWindowRect(h, out r); // without the invisible rim
                return System.Drawing.Rectangle.Intersect(System.Drawing.Rectangle.FromLTRB(r.L, r.T, r.R, r.B), WF.Screen.FromHandle(h).Bounds);
            }).ToList();
            // A big one behind the others shows a small part of itself, and is still plain to see.
            return new HashSet<IntPtr>(shown.Where((h, n) => { double part = Seen(rects, n); var b = WF.Screen.FromHandle(h).Bounds; return part < 0.2 && part * rects[n].Width * rects[n].Height < 0.08 * b.Width * b.Height; }));
        }
        // How much of one of them is left free by those in front of it, 0 to 1.
        static double Seen(List<System.Drawing.Rectangle> rects, int n)
        {
            var me = rects[n]; double whole = (double)me.Width * me.Height; if (whole <= 0) return 0;
            var left = new List<System.Drawing.Rectangle> { me };
            foreach (var o in rects.Take(n))
            {
                var next = new List<System.Drawing.Rectangle>();
                foreach (var r in left)
                {
                    var x = System.Drawing.Rectangle.Intersect(r, o); if (x.Width <= 0 || x.Height <= 0) { next.Add(r); continue; }
                    if (x.Top > r.Top) next.Add(System.Drawing.Rectangle.FromLTRB(r.Left, r.Top, r.Right, x.Top));
                    if (x.Bottom < r.Bottom) next.Add(System.Drawing.Rectangle.FromLTRB(r.Left, x.Bottom, r.Right, r.Bottom));
                    if (x.Left > r.Left) next.Add(System.Drawing.Rectangle.FromLTRB(r.Left, x.Top, x.Left, x.Bottom));
                    if (x.Right < r.Right) next.Add(System.Drawing.Rectangle.FromLTRB(x.Right, x.Top, r.Right, x.Bottom));
                }
                left = next;
            }
            return left.Sum(r => (double)r.Width * r.Height) / whole;
        }

        static SpaceItem Placed(SpaceItem i, IntPtr h)
        {
            var sc = WF.Screen.FromHandle(h); Native.RECT r; Native.GetWindowRect(h, out r); int l = r.L, t = r.T, w = r.R - r.L, b = r.B - r.T;
            i.State = Native.IsIconic(h) ? 2 : IsZoomed(h) ? 1 : 0;
            if (i.State > 0)
            {
                var p = new PLACEMENT { size = Marshal.SizeOf(typeof(PLACEMENT)) }; GetWindowPlacement(h, ref p);
                if (i.State == 2) sc = WF.Screen.FromRectangle(new System.Drawing.Rectangle(p.left, p.top, p.right - p.left, p.bottom - p.top));
                l = p.left + sc.WorkingArea.Left - sc.Bounds.Left; t = p.top + sc.WorkingArea.Top - sc.Bounds.Top; w = p.right - p.left; b = p.bottom - p.top; // counted from the free area
            }
            var a = sc.WorkingArea; i.Rect = new[] { l, t, w, b }; i.Area = new[] { a.Left, a.Top, a.Width, a.Height }; i.Screen = sc.DeviceName; return i;
        }

        // Folder windows; each tab counts.
        static List<KeyValuePair<IntPtr, string>> Folders()
        {
            var l = new List<KeyValuePair<IntPtr, string>>();
            try
            {
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
                foreach (dynamic w in shell.Windows())
                    try { string path = w.Document.Folder.Self.Path; if (!string.IsNullOrEmpty(path)) l.Add(new KeyValuePair<IntPtr, string>(new IntPtr(Convert.ToInt64(w.HWND)), path)); }
                    catch (Exception e) { if (!(e is COMException || e is Microsoft.CSharp.RuntimeBinder.RuntimeBinderException || e is NullReferenceException)) throw; } // closing, or no folder
            }
            catch (COMException e) { Util.Log(e); }
            return l;
        }

        // ---------- the pages of a browser ----------

        // Windows tells only the titles of the tabs. The address stands in the bar of the one in front, so each comes to the front for a moment.
        public static string OtherRoot; // for trying things out with a browser of one's own
        static readonly Regex Hidden = new Regex("InPrivate|Incognito|无痕|隐身|隐私浏览");

        static bool IsPage(string url) { return url != null && (url.StartsWith("http://") || url.StartsWith("https://") || url.StartsWith("file:///")); }
        static string Plain(string title) { return Unread.Replace(TabNoise.Replace(title ?? "", ""), "").Trim(); }
        // A browser that has just started does not tell its tabs at the first asking.
        static List<Item> Tabs(IntPtr h)
        {
            var l = new List<Item>();
            for (int n = 0; n < 3 && l.Count == 0; n++) { if (n > 0) Thread.Sleep(250); try { l = ReadTabs(h); } catch (ElementNotAvailableException) { } catch (COMException) { } }
            return l;
        }

        static SpaceItem Web(Win w)
        {
            var tabs = Tabs(w.H); var top = tabs.FirstOrDefault(t => t.Selected); var bar = Bar(w.H); if (bar == null) return null;
            var i = new SpaceItem { Kind = "web", Name = Named.Of(w.Exe), Title = top == null ? w.Title : Plain(top.Title), Exe = w.Exe, Open = w.Exe, Root = OtherRoot, Urls = new List<string>(), Titles = new List<string>() };
            var m = Regex.Match(Native.WindowAumid(w.H) ?? "", @"\.(Default|Profile)(\d*)$"); if (m.Success) i.Profile = (m.Groups[1].Value + " " + m.Groups[2].Value).Trim(); // Chrome.UserData.Profile2
            string last = Value(bar), front = last;
            Action<string, string> add = (title, text) => { string u = Address(text); if (u == null) return; i.Urls.Add(u); i.Titles.Add(Plain(title)); };
            if (tabs.Count < 2) add(i.Title, last);
            else
                try
                {
                    foreach (var t in tabs.Take(60))
                    {
                        if (t == top) { add(t.Title, front); continue; }
                        Choose(t.El); string now = null; // the bar follows a moment later
                        for (int n = 0; n < 16; n++) { Thread.Sleep(30); now = Value(bar); if (now != last && n > 0) break; }
                        last = now; add(t.Title, now);
                    }
                }
                catch (ElementNotAvailableException) { } catch (COMException) { } catch (InvalidOperationException) { }
                finally { try { if (top != null) Choose(top.El); } catch (ElementNotAvailableException) { } catch (COMException) { } catch (InvalidOperationException) { } }
            return i.Urls.Count == 0 ? null : i;
        }
        static void Choose(AutomationElement tab) { object p; if (tab.TryGetCurrentPattern(SelectionItemPattern.Pattern, out p)) ((SelectionItemPattern)p).Select(); }
        static string Value(AutomationElement bar) { object v; return bar.TryGetCurrentPattern(ValuePattern.Pattern, out v) ? ((ValuePattern)v).Current.Value.Trim() : ""; }
        static string Address(string s)
        {
            if (IsPage(s)) return s;
            if (Regex.IsMatch(s, @"^[A-Za-z]:[/\\]")) { Uri f; return Uri.TryCreate(s, UriKind.Absolute, out f) ? f.AbsoluteUri : null; }
            return Regex.IsMatch(s, @"^(localhost|[^\s/:]+\.[^\s/:]+|\d+\.\d+\.\d+\.\d+)(:\d+)?([/?#]\S*)?$") ? "https://" + s : null; // https is left out there
        }
        static AutomationElement Bar(IntPtr h)
        {
            try
            {
                var walk = TreeWalker.ControlViewWalker; var stack = new Stack<AutomationElement>(); stack.Push(AutomationElement.FromHandle(h));
                for (int seen = 0; stack.Count > 0 && seen < 1500; seen++)
                {
                    var e = stack.Pop(); var type = e.Current.ControlType; if (type == ControlType.Document || type == ControlType.TabItem) continue;
                    object v; if (type == ControlType.Edit && e.TryGetCurrentPattern(ValuePattern.Pattern, out v)) return e;
                    var kids = new List<AutomationElement>(); for (var k = walk.GetFirstChild(e); k != null; k = walk.GetNextSibling(k)) kids.Add(k);
                    for (int n = kids.Count - 1; n >= 0; n--) stack.Push(kids[n]);
                }
            }
            catch (ElementNotAvailableException) { } catch (COMException) { }
            return null;
        }
        // ---------- bringing back ----------

        // Returns what did not come. Nothing is ever closed; what is open already is only put in its place.
        // Null: all of them are closed and are to stay so.
        public Task<List<string>> Restore(Space s) { 
            halt = false;
            return Apart<List<string>>(() => { try { return Restore(s, h => true); } catch (OperationCanceledException) { return new List<string>(); } });
        }
        // Another one is wanted now: this one is left as it is, whatever it was waiting for.
        volatile bool halt; public void HaltRestore() { halt = true; }
        void Pause(int ms) { var q = System.Diagnostics.Stopwatch.StartNew(); do { if (halt) throw new OperationCanceledException(); Thread.Sleep((int)Math.Max(1, Math.Min(15, ms - q.ElapsedMilliseconds))); } while (q.ElapsedMilliseconds < ms); }
        List<string> Restore(Space s, Func<IntPtr, bool> others)
        {
            s = new Space { Name = s.Name, Clear = s.Clear, Shut = s.Shut, Items = s.Items.Where(i => !i.Out).ToList() };
            var lost = new List<string>(); var used = new HashSet<IntPtr>(); var at = new Dictionary<SpaceItem, IntPtr>(); var open = Windows(); var folders = Folders();
            Action<SpaceItem, IntPtr> take = (i, h) => { at[i] = h; used.Add(h); Put(i, h); };
            Func<SpaceItem, Win, bool> fits = (i, w) => !used.Contains(w.H) && (!string.IsNullOrEmpty(i.Aumid) ? i.Aumid == w.Aumid : Named.Same(i.Exe, w.Exe));

            var apps = s.Items.Where(i => i.Kind == "app").ToList();
            foreach (var i in apps) { var w = open.FirstOrDefault(x => fits(i, x) && x.Title == i.Title); if (w != null) take(i, w.H); }
            foreach (var i in apps.Where(x => !at.ContainsKey(x))) { var w = open.FirstOrDefault(x => fits(i, x)); if (w != null) take(i, w.H); }
            foreach (var i in s.Items.Where(x => x.Kind == "folder")) { var f = folders.FirstOrDefault(x => string.Equals(x.Value, i.Open, StringComparison.OrdinalIgnoreCase)); if (f.Value != null) take(i, f.Key); }
            var webs = s.Items.Where(i => i.Kind == "web").ToList();
            if (webs.Count > 0)
            {
                // A window with most of these pages in it is the one that was kept.
                var there = open.Where(w => Browsers.Contains(w.Proc) && webs.Any(i => Named.Same(i.Exe, w.Exe)) && !Hidden.IsMatch(w.Title)).Select(w => new { w, t = Tabs(w.H).Select(x => Plain(x.Title)).ToList() }).ToList();
                // The pair that is most alike first: two windows may well show some of the same pages.
                Func<SpaceItem, List<string>, double> like = (i, t) =>
                {
                    var left = t.ToList(); int n = 0;
                    foreach (string x in i.Titles ?? new List<string>()) { int k = x.Length == 0 ? -1 : left.FindIndex(y => y == x || y.StartsWith(x)); if (k >= 0) { left.RemoveAt(k); n++; } }
                    return n * 2 <= i.Urls.Count ? 0 : (double)n / (i.Urls.Count + t.Count - n);
                };
                foreach (var b in webs.SelectMany(i => there.Where(x => Named.Same(i.Exe, x.w.Exe)).Select(x => new { i, x.w, n = like(i, x.t) })).Where(x => x.n > 0).OrderByDescending(x => x.n))
                    if (!at.ContainsKey(b.i) && !used.Contains(b.w.H)) take(b.i, b.w.H);
            }
            if (s.Shut) { if (at.Count == 0) return null; s.Items.RemoveAll(i => !at.ContainsKey(i)); apps.RemoveAll(i => !at.ContainsKey(i)); }
            var away = new List<IntPtr>();
            if (s.Clear) foreach (var w in open.Where(w => others(w.H) && !Floats(w.H) && !used.Contains(w.H) && !Native.IsIconic(w.H))) { away.Add(w.H); Native.PostMessage(w.H, 0x112, new IntPtr(0xF020), IntPtr.Zero); }

            Func<List<IntPtr>> order = () => s.Items.Where(i => i.State != 2 && at.ContainsKey(i)).Select(i => at[i]).Distinct().ToList();
            Raise(order()); bool all = s.Items.All(i => at.ContainsKey(i)); // what is there already shows at once
            var before = new HashSet<IntPtr>(open.Select(w => w.H)); var asked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var i in apps.Where(x => !at.ContainsKey(x)))
            {
                if (!asked.Add(i.Open)) continue; // a second window comes by itself or not at all
                if (Recall.Back(i.Exe, i.Aumid)) continue;
                if (!Launch(i.Open, null)) { lost.Add(i.Name + "（打不开）"); at[i] = IntPtr.Zero; } Pause(120);
            }
            Action look = () =>
            {
                var now = Windows(); foreach (var i in apps.Where(x => !at.ContainsKey(x)).ToList()) { var w = now.FirstOrDefault(x => fits(i, x) && !before.Contains(x.H) && x.Title == i.Title) ?? now.FirstOrDefault(x => fits(i, x) && !before.Contains(x.H)); if (w != null) take(i, w.H); }
            };
            foreach (var i in s.Items.Where(x => x.Kind == "file")) if (!File.Exists(i.Open) && !Directory.Exists(i.Open) || !Launch(i.Open, null)) lost.Add(i.Name + "（文件不在了）");
            // One after the other: only so it is clear which window is whose.
            Action<SpaceItem> bring = i =>
            {
                if (i.Kind == "folder" && !i.Open.StartsWith("::") && !Directory.Exists(i.Open)) { lost.Add(i.Name + "（文件夹不在了）"); return; }
                string args = null; if (i.Kind == "web") { args = Arguments(i); if (args == null) return; }
                var had = new HashSet<IntPtr>(Windows().Select(w => w.H));
                if (i.Kind == "web" ? !Launch(File.Exists(i.Exe) ? i.Exe : Path.GetFileName(i.Exe), args) : !Launch("explorer.exe", i.Open.StartsWith("::") ? "shell:" + i.Open : "\"" + i.Open + "\"")) { lost.Add(i.Name + "（打不开）"); return; }
                for (int n = 0; n < 60 && !at.ContainsKey(i); n++)
                {
                    Pause(200); look();
                    if (i.Kind == "folder") { var f = Folders().FirstOrDefault(x => string.Equals(x.Value, i.Open, StringComparison.OrdinalIgnoreCase)); if (f.Value != null) take(i, f.Key); }
                    else { var w = Windows().FirstOrDefault(x => !had.Contains(x.H) && !used.Contains(x.H) && Named.Same(x.Exe, i.Exe)); if (w != null) take(i, w.H); }
                }
                if (!at.ContainsKey(i)) lost.Add(i.Name + "（没等到窗口）");
            };
            foreach (var i in s.Items.Where(x => (x.Kind == "web" || x.Kind == "folder") && !at.ContainsKey(x)).ToList()) bring(i);
            for (int n = 0; n < 80 && apps.Any(i => !at.ContainsKey(i)); n++) { Pause(250); look(); if (n > 24 && apps.Where(i => !at.ContainsKey(i)).All(i => at.Any(x => x.Key != i && x.Key.Kind == "app" && x.Key.Open == i.Open))) break; }
            foreach (var g in apps.Where(i => !at.ContainsKey(i)).GroupBy(i => i.Name)) lost.Add(g.Key + (at.Any(x => x.Key.Kind == "app" && x.Key.Open == g.First().Open) ? "（只开了一个窗口）" : "（没等到窗口）"));

            // Many programs go to a place of their own right after they have opened: look again, twice.
            for (int n = 0; n < 2; n++) { Pause(n == 0 ? 500 : 900); foreach (var x in at.Where(x => x.Value != IntPtr.Zero)) if (!InPlace(x.Key, x.Value)) { all = false; Put(x.Key, x.Value); }
                if (n == 0) foreach (var h in away) if (Native.IsWindow(h) && Native.IsWindowVisible(h) && !Native.IsIconic(h)) ShowWindowAsync(h, 7); } // draws its frame itself and did not listen
            // A browser asked while it is still closing takes the window down with it: once more.
            foreach (var i in at.Where(x => x.Value != IntPtr.Zero && !Native.IsWindow(x.Value)).Select(x => x.Key).ToList()) { at.Remove(i); if (s.Shut) continue; if (i.Kind == "app") lost.Add(i.Name + "（窗口又关掉了）"); else { bring(i); IntPtr h; Pause(700); if (at.TryGetValue(i, out h)) { if (!Native.IsWindow(h)) lost.Add(i.Name + "（窗口又关掉了）"); else if (!InPlace(i, h)) Put(i, h); } } }
            Pause(150); foreach (var x in at.Where(x => x.Value != IntPtr.Zero && !InPlace(x.Key, x.Value) && Native.IsWindow(x.Value))) if (!Resized(x.Key, x.Value)) lost.Add(x.Key.Name + "（位置没能改，可能是用管理员身份打开的）");
            if (!all) Raise(order()); // new ones came in between
            return lost;
        }

        static string Arguments(SpaceItem i)
        {
            var l = new List<string>(); foreach (string u in i.Urls ?? new List<string>()) { Uri x; if (IsPage(u) && Uri.TryCreate(u, UriKind.Absolute, out x)) l.Add("\"" + x.AbsoluteUri + "\""); }
            if (l.Count == 0) return null;
            bool fox = i.Exe.EndsWith("firefox.exe", StringComparison.OrdinalIgnoreCase); var s = new StringBuilder();
            if (!fox && !string.IsNullOrEmpty(i.Root)) s.Append("--user-data-dir=\"" + i.Root + "\" --no-first-run ");
            if (!fox && !string.IsNullOrEmpty(i.Profile) && i.Profile.IndexOf('"') < 0) s.Append("--profile-directory=\"" + i.Profile + "\" ");
            s.Append(fox ? "-new-window" : "--new-window"); foreach (string u in l) if (s.Length + u.Length < 30000) s.Append(" " + u);
            return s.ToString();
        }
        static bool Launch(string file, string args)
        {
            try { using (System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(file, args ?? "") { UseShellExecute = true })) { } return true; }
            catch (Exception e) { if (!(e is System.ComponentModel.Win32Exception || e is FileNotFoundException)) throw; return false; }
        }

        // The place on the screen of today: another size or resolution scales it, a screen that is gone gives way to the first.
        static System.Drawing.Rectangle Spot(SpaceItem i)
        {
            var sc = WF.Screen.AllScreens.FirstOrDefault(x => x.DeviceName == i.Screen) ?? WF.Screen.PrimaryScreen; var a = sc.WorkingArea; var r = i.Rect; var o = i.Area;
            if (a.Left == o[0] && a.Top == o[1] && a.Width == o[2] && a.Height == o[3]) return new System.Drawing.Rectangle(r[0], r[1], r[2], r[3]);
            double kx = (double)a.Width / o[2], ky = (double)a.Height / o[3];
            return new System.Drawing.Rectangle(a.Left + (int)Math.Round((r[0] - o[0]) * kx), a.Top + (int)Math.Round((r[1] - o[1]) * ky), (int)Math.Round(r[2] * kx), (int)Math.Round(r[3] * ky));
        }
        static void Put(SpaceItem i, IntPtr h)
        {
            if (i.Rect == null) return;
            if (i.State == 2) { if (!Native.IsIconic(h)) Native.Minimize(h); return; }
            var r = Spot(i); bool big = IsZoomed(h);
            if (i.State == 1 && big && WF.Screen.FromHandle(h).DeviceName == WF.Screen.FromRectangle(r).DeviceName) return;
            if (big || Native.IsIconic(h)) { ShowWindowAsync(h, 4); if (Native.IsIconic(h)) ShowWindowAsync(h, 9); for (int n = 0; n < 20 && (IsZoomed(h) || Native.IsIconic(h)); n++) Thread.Sleep(25); if (IsZoomed(h)) { ShowWindowAsync(h, 9); Thread.Sleep(60); } }
            for (int n = 0; n < 2; n++) { Native.SetWindowPos(h, IntPtr.Zero, r.X, r.Y, r.Width, r.Height, 0x4014); Thread.Sleep(40); } // on another screen it takes the new scale first
            if (i.State == 1) ShowWindowAsync(h, 3);
        }
        static bool InPlace(SpaceItem i, IntPtr h)
        {
            if (i.Rect == null) return true; if (i.State == 2) return Native.IsIconic(h);
            if (Native.IsIconic(h) || IsZoomed(h) != (i.State == 1)) return false;
            var r = Spot(i); if (i.State == 1) return WF.Screen.FromHandle(h).DeviceName == WF.Screen.FromRectangle(r).DeviceName;
            Native.RECT n; Native.GetWindowRect(h, out n); return Math.Abs(n.L - r.X) < 4 && Math.Abs(n.T - r.Y) < 4 && Math.Abs(n.R - r.Right) < 4 && Math.Abs(n.B - r.Bottom) < 4;
        }
        // At the right place but of its own size: some cannot be made any size one likes.
        static bool Resized(SpaceItem i, IntPtr h) { Native.RECT n; Native.GetWindowRect(h, out n); var r = Spot(i); return i.State == 0 && Math.Abs(n.L - r.X) < 4 && Math.Abs(n.T - r.Y) < 4; }
    }
}