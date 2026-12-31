using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Automation;

namespace EdgeDock
{
    public class Row
    {
        public string App; public string Title, Time, Icon, Glyph; public bool Active; public Action Open;
        public Action Close;  // for browser tabs
        public IntPtr Peek;   // window whose picture shows this row: itself, or the browser when the tab is in front
        public string Shot;   // under what name its last picture is kept
        public bool Behind;   // a tab that is not in front: Windows has no live picture of it
        public bool Busy; public bool Stay; // clicking it leaves the panel open
        public bool Ai;       // window of an AI program: no X, to not lose a conversation by a slip
        public Row Copy() { return (Row)MemberwiseClone(); }
        public IntPtr Window; // set for rows that stand for a whole window, which can be closed from here
        public string Key;   // how the row is remembered in the settings file
        public string Id;    // the tab or window behind it, only valid while it is open
        public string Home;  // the section it belongs to by itself
        public bool Button, Idle, Acts, Warn; public double Part = -1; public string Short; public DateTime? Until, From; // only rows of plugins, see PluginPlaces
        public string Tint, SubTint; /* colours of its own */ public string Remind; public DateTime? Wake; /* calls for attention; when the plugin is to run again */ public string Kind, Name, Unit; public double Min, Max, Step; public List<string[]> Of; public object Value; public Action<object, bool> Set; // one that can be set, see PluginLive
    }
    public class Section { public List<Row> Wins = new List<Row>(); /* its windows, for when the group is not wanted */ public string Title, Icon, Glyph, Kind, App; // App: key of the program
        public List<Row> Rows = new List<Row>(); }
    public class RunningApp { public string Key, Name, Exe, Aumid; public List<IntPtr> Windows = new List<IntPtr>(); }
    public class Snapshot
    {
        public List<RunningApp> Apps = new List<RunningApp>();
        public List<Section> Sections = new List<Section>();
        // Which programs run and with which windows: all the icons depend on.
        public string AppSignature() { return string.Join(";", Apps.Select(a => a.Key + "|" + string.Join(",", a.Windows))); }
        public string Signature()
        {
            var s = new StringBuilder();
            foreach (var a in Apps) s.Append(a.Key).Append('|').Append(a.Windows.Count).Append(';');
            foreach (var c in Sections)
            {
                s.Append('\n').Append(c.Title);
                foreach (var r in c.Rows.Concat(c.Wins)) s.Append('\t').Append(r.Key).Append(r.Id).Append(r.Title).Append(r.Time).Append(r.Active).Append(r.Behind);
            }
            return s.ToString();
        }
    }

    // Collects open windows, browser tabs, ChatGPT conversations and Obsidian notes.
    // Everything is read locally through Windows; nothing leaves the machine.
    public partial class Scanner
    {
        class Win { public IntPtr H; public string Title, Exe, Aumid, Proc; public uint Pid; }
        class Item { public string Title, Id; public bool Selected; public AutomationElement El; }

        public static bool IsBrowser(string exe) { return exe != null && Browsers.Contains(Path.GetFileNameWithoutExtension(exe).ToLowerInvariant()); }
        static readonly string[] Browsers = { "chrome", "msedge", "brave", "firefox", "vivaldi", "opera", "chromium", "arc", "zen", "librewolf", "waterfox", "floorp", "thorium", "360se", "360se6", "360chrome", "360chromex", "qqbrowser", "sogouexplorer", "2345explorer", "lbbrowser", "maxthon", "quark" };
        static readonly Regex TabNoise = new Regex(@" - (高?内存用量|内存使用量|(High )?[Mm]emory usage).*$");

        static readonly Regex Unread = new Regex(@"^\(\d+\+?\)\s*");

        public event Action<Snapshot> Updated;
        public volatile bool Active;
        readonly AutoResetEvent wake = new AutoResetEvent(true);
        readonly Dictionary<IntPtr, List<Item>> tabs = new Dictionary<IntPtr, List<Item>>();
        readonly Dictionary<IntPtr, List<Item>> chats = new Dictionary<IntPtr, List<Item>>();
        readonly Dictionary<string, string> names = new Dictionary<string, string>();
        readonly uint myPid = (uint)Process.GetCurrentProcess().Id;
        IntPtr lastFg;
        public IntPtr Front { get { return lastFg; } }

        public void Start()
        {
            var t = new Thread(Loop) { IsBackground = true };
            t.SetApartmentState(ApartmentState.MTA);
            t.Start();
        }
        public void Wake() { wake.Set(); }

        void Loop()
        {
            for (int round = 0; ; round++)
            {
                // While the panel is hidden nothing is scanned.
                if (!Active || wake.WaitOne(0)) { if (!Active) wake.WaitOne(); round = 0; }
                else if (wake.WaitOne(1500)) round = 0;
                try
                {
                    var wins = Windows();
                    Publish(wins);
                    if (round % 3 != 0) continue; // windows every 1.5 s, looking inside the apps every 4.5 s
                    foreach (var w in wins)
                    {
                        if (Native.IsHungAppWindow(w.H)) continue;
                        try
                        {
                            if (Browsers.Contains(w.Proc))
                            {
                                var now = ReadTabs(w.H); if (!now.Any(t => t.Selected) && Array.IndexOf(Browsers, w.Proc) > 5) now.Clear(); /* not what it takes for tabs */ Remember(tabs, w.H, now);
                                var top = now.FirstOrDefault(t => t.Selected);
                                if (top != null) Shots.Take(w.H, "t" + w.H + "|" + top.Id, top.Title);
                            }
                            else if (w.Proc == "chatgpt") Remember(chats, w.H, ReadChats(w.H));
                        }
                        catch (ElementNotAvailableException) { }
                        catch (System.Runtime.InteropServices.COMException) { }
                        if (w.H == lastFg && !Browsers.Contains(w.Proc)) Shots.Take(w.H, "w" + w.H, null);
                    }
                    Publish(wins);
                }
                catch (Exception e) { Util.Log(e); }
            }
        }

        // A minimized app may report nothing; keep what was seen last.
        static void Remember(Dictionary<IntPtr, List<Item>> d, IntPtr h, List<Item> l) { if (l.Count > 0) d[h] = l; }

        void Publish(List<Win> wins)
        {
            IntPtr fg = Native.GetForegroundWindow();
            if (wins.Any(w => w.H == fg)) lastFg = fg;
            else if (lastFg != IntPtr.Zero && Native.IsIconic(lastFg)) lastFg = IntPtr.Zero; // put away, and nothing else came to the front
            var s = new Snapshot();
            foreach (var w in wins)
            {
                string key = Util.AppKey(w.Exe, w.Aumid);
                var a = s.Apps.FirstOrDefault(x => x.Key == key);
                if (a == null) s.Apps.Add(a = new RunningApp { Key = key, Name = AppName(w), Exe = w.Exe, Aumid = w.Aumid });
                a.Windows.Add(w.H);
            }
            s.Apps = s.Apps.OrderBy(a => a.Name).ToList();

            var other = new Section { Title = "其他窗口", Kind = "other" };
            foreach (var g in wins.GroupBy(w => Util.AppKey(w.Exe, w.Aumid)).OrderBy(g => Rank(g.First().Proc)).ThenBy(g => AppName(g.First())))
            {
                var first = g.First();
                string icon = IconPath(first);
                var sec = new Section { Title = AppName(first), Icon = icon, App = Util.AppKey(first.Exe, first.Aumid), Kind = Browsers.Contains(first.Proc) ? "browser" : first.Proc == "chatgpt" ? "chat" : "note" };
                foreach (var w in g.OrderBy(x => x.H.ToInt64()))
                {
                    IntPtr h = w.H; List<Item> list;
                    if (tabs.TryGetValue(h, out list))
                        foreach (var t in list)
                        {
                            var el = t.El; string title = t.Title, id = t.Id;
                            sec.Rows.Add(new Row { Close = () => CloseTab(h, id), Peek = h, Behind = !t.Selected, Shot = "t" + h + "|" + id, Title = t.Title, Key = "tab:" + Unread.Replace(t.Title, ""), Id = t.Id, Glyph = "\uE774", Active = t.Selected && h == lastFg, Open = () => OpenTab(h, el, title) });
                        }
                    else if (chats.TryGetValue(h, out list))
                        foreach (var t in list)
                        {
                            var el = t.El; string title = t.Title;
                            sec.Rows.Add(new Row { Title = t.Title, Key = "chat:" + t.Title, Glyph = "\uE8BD", Open = () => OpenChat(h, el, title) });
                        }
                }
                if (first.Proc == "obsidian") sec.Rows.AddRange(Notes());
                var into = sec.Rows.Count > 0 ? sec.Wins : other.Rows; if (sec.Rows.Count > 0) s.Sections.Add(sec);
                foreach (var w in g.OrderBy(x => x.H.ToInt64()))
                {
                    IntPtr h = w.H;
                    string key = w.Proc == "explorer" ? "win:explorer|" + w.Title : "win:" + Util.AppKey(w.Exe, w.Aumid);
                    into.Add(new Row { Title = w.Title, Key = key, Id = "w" + h, Window = h, Peek = h, Shot = "w" + h, Ai = w.Proc == "claude" || w.Proc == "chatgpt", Icon = icon, App = Util.AppKey(w.Exe, w.Aumid), Active = h == lastFg, Open = () => Bring(h) });
                }
            }
            if (other.Rows.Count > 0) s.Sections.Add(other);
            var used = new HashSet<string>();
            foreach (var sec in s.Sections)
                foreach (var r in sec.Rows.Concat(sec.Wins))
                {
                    r.Home = sec.Title;
                    string k = r.Key;
                    for (int n = 2; !used.Add(r.Key); n++) r.Key = k + "#" + n;
                }
            var u = Updated; if (u != null) u(s);
        }

        static int Rank(string p) { return Browsers.Contains(p) ? 0 : p == "chatgpt" ? 1 : p == "obsidian" ? 2 : 3; }
        static string IconPath(Win w) { return Util.IconOf(w.Exe, w.Aumid); }

        string AppName(Win w)
        {
            if (w.Proc == "applicationframehost") return w.Title;
            string n;
            if (w.Aumid != null && IsBrowser(w.Exe) && Util.IsPage(w.Aumid)) return Util.PageName(w.Aumid) ?? Unread.Replace(w.Title, "");
            if (names.TryGetValue(w.Exe, out n)) return n;
            try { n = FileVersionInfo.GetVersionInfo(w.Exe).FileDescription; } catch (Exception) { }
            if (!string.IsNullOrEmpty(w.Aumid) && File.Exists(w.Exe) && !Util.HasIcon(w.Exe)) n = Native.AppTitle(w.Aumid) ?? n; // "Muse", not "Muse.Root"
            if (string.IsNullOrWhiteSpace(n) || w.Proc == "chatgpt") n = Path.GetFileNameWithoutExtension(w.Exe);
            return names[w.Exe] = n.Trim();
        }

        List<Win> Windows()
        {
            var r = new List<Win>();
            Native.EnumWindows((h, l) =>
            {
                if (!Native.IsWindowVisible(h)) return true;
                int ex = Native.GetWindowLong(h, -20), cloaked;
                if ((ex & 0x80) != 0 || (ex & 0x08000000) != 0) return true;                       // tool / no-activate windows
                if (Native.GetWindow(h, 4) != IntPtr.Zero && (ex & 0x40000) == 0) return true;     // owned dialogs
                Native.DwmGetWindowAttribute(h, 14, out cloaked, 4);
                if (cloaked != 0) return true;                                                     // suspended or on another desktop
                string title = Native.Title(h);
                if (title.Length == 0 || Native.Class(h) == "Progman") return true;
                uint pid; Native.GetWindowThreadProcessId(h, out pid);
                if (pid == myPid) return true;
                IntPtr p = Native.OpenProcess(0x1000, false, pid);
                if (p == IntPtr.Zero) return true;
                try
                {
                    int n = 1024; var sb = new StringBuilder(n);
                    if (!Native.QueryFullProcessImageName(p, 0, sb, ref n)) return true;
                    string exe = sb.ToString(), aumid = null;
                    int m = 256; var am = new StringBuilder(m);
                    if (Native.GetApplicationUserModelId(p, ref m, am) == 0) aumid = am.ToString();
                    if (aumid == null && (exe.EndsWith("\\ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase))) aumid = Native.WindowAumid(h);
                    // A web page kept as an app runs in the browser, but has its own icon in the taskbar and so it has here: otherwise a click on the browser brings the page.
                    if (aumid == null && IsBrowser(exe)) { string own = Native.WindowAumid(h); if (Util.IsPage(own)) aumid = own; }
                    r.Add(new Win { H = h, Title = title, Exe = exe, Aumid = aumid, Pid = pid, Proc = Path.GetFileNameWithoutExtension(exe).ToLowerInvariant() });
                }
                finally { Native.CloseHandle(p); }
                return true;
            }, IntPtr.Zero);
            for (int n = r.Count - 1; n >= 0; n--) if (!Floats(r[n].H)) Recall.Saw(r[n].Exe, r[n].H);
            return r;
        }

        // Walks only the browser's own frame and never enters the web page.
        static List<Item> ReadTabs(IntPtr h)
        {
            var res = new List<Item>();
            var w = TreeWalker.ControlViewWalker;
            var stack = new Stack<AutomationElement>();
            stack.Push(AutomationElement.FromHandle(h));
            int seen = 0;
            while (stack.Count > 0 && seen++ < 1500)
            {
                var e = stack.Pop();
                var type = e.Current.ControlType;
                if (type == ControlType.Document) continue;
                if (type == ControlType.TabItem)
                {
                    object p; bool sel = e.TryGetCurrentPattern(SelectionItemPattern.Pattern, out p) && ((SelectionItemPattern)p).Current.IsSelected;
                    string name = TabNoise.Replace(e.Current.Name, "");
                    if (name.Length > 0) res.Add(new Item { Title = name, Id = "t" + string.Join(".", e.GetRuntimeId()), Selected = sel, El = e });
                    continue;
                }
                var kids = new List<AutomationElement>();
                for (var k = w.GetFirstChild(e); k != null; k = w.GetNextSibling(k)) kids.Add(k);
                for (int i = kids.Count - 1; i >= 0; i--) stack.Push(kids[i]);
            }
            return res;
        }

        // Conversations are the draggable entries of ChatGPT's own sidebar. If its layout changes,
        // this finds nothing and the app falls back to a normal window row.
        static List<Item> ReadChats(IntPtr h)
        {
            var res = new List<Item>();
            var cond = new PropertyCondition(AutomationElement.ClassNameProperty, "cursor-grab active:cursor-grabbing");
            foreach (AutomationElement g in AutomationElement.FromHandle(h).FindAll(TreeScope.Descendants, cond))
            {
                var b = TreeWalker.ControlViewWalker.GetFirstChild(g);
                if (b == null || b.Current.ControlType != ControlType.Button) continue;
                string n = b.Current.Name;
                if (n.Length > 0 && !res.Any(x => x.Title == n)) res.Add(new Item { Title = n, El = b });
                if (res.Count == 30) break;
            }
            return res;
        }

        static void OpenTab(IntPtr h, AutomationElement el, string title)
        {
            Native.Activate(h);
            Background(el, () => ReadTabs(h), title, e => ((SelectionItemPattern)e.GetCurrentPattern(SelectionItemPattern.Pattern)).Select());
        }
        // Presses the X of the tab itself. The tab is looked up afresh by its identity, never by its title,
        // because a second page with the same title must not be closed instead.
        void CloseTab(IntPtr h, string id)
        {
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    var t = ReadTabs(h).FirstOrDefault(x => x.Id == id);
                    if (t == null) { Wake(); return; }
                    AutomationElement x2 = null;
                    for (var k = TreeWalker.ControlViewWalker.GetFirstChild(t.El); k != null && x2 == null; k = TreeWalker.ControlViewWalker.GetNextSibling(k))
                        if (k.Current.ControlType == ControlType.Button && k.Current.ClassName.IndexOf("close", StringComparison.OrdinalIgnoreCase) >= 0) x2 = k;
                    if (x2 != null) ((InvokePattern)x2.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
                    bool left = true;
                    for (int i = 0; i < 10 && left && x2 != null; i++) { Thread.Sleep(200); left = Native.IsWindow(h) && ReadTabs(h).Any(x => x.Id == id); if (i == 1) Wake(); }
                    // Still there: it is pinned, or the page asks whether to leave. Show it.
                    if (left)
                    {
                        if (x2 == null) ((SelectionItemPattern)t.El.GetCurrentPattern(SelectionItemPattern.Pattern)).Select();
                        Native.Activate(h);
                    }
                }
                catch (ElementNotAvailableException) { } // the window went with its last tab
                catch (Exception e) { Util.Log(e); }
                Wake();
            });
        }
        static void OpenChat(IntPtr h, AutomationElement el, string title)
        {
            Native.Activate(h);
            Background(el, () => ReadChats(h), title, e => ((InvokePattern)e.GetCurrentPattern(InvokePattern.Pattern)).Invoke());
        }
        static void Background(AutomationElement el, Func<List<Item>> reread, string title, Action<AutomationElement> act)
        {
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    try { act(el); }
                    catch (ElementNotAvailableException)
                    {
                        // The app redrew its list since the last scan: look the entry up again.
                        var i = reread().FirstOrDefault(x => x.Title == title);
                        if (i != null) act(i.El);
                    }
                }
                catch (ElementNotAvailableException) { } // really gone; the window is in front anyway
                catch (Exception e) { Util.Log(e); }
            });
        }
        // Notes and files can be shown from their key alone, without the program being open.
        public static Row FileRow(string key)
        {
            bool note = key.StartsWith("note:");
            if (!note && !key.StartsWith("file:")) return null;
            string f = key.Substring(5);
            if (!File.Exists(f) && !(Directory.Exists(f) && !note)) return null;
            if (note)
                return new Row
                {
                    Key = key, Home = "Obsidian", Title = Path.GetFileNameWithoutExtension(f), Glyph = "\uE7C3", Time = Util.Ago(File.GetLastWriteTime(f)),
                    Open = () => Util.Start("obsidian://open?path=" + Uri.EscapeDataString(f))
                };
            return new Row { Key = key, Title = Util.FileTitle(f), Icon = f, Open = () => Util.Start(f) };
        }

        static List<Row> Notes()
        {
            var res = new List<Row>();
            try
            {
                var js = new JavaScriptSerializer { MaxJsonLength = 50000000 };
                string cfg = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"obsidian\obsidian.json");
                if (!File.Exists(cfg)) return res;
                dynamic o = js.DeserializeObject(File.ReadAllText(cfg, Encoding.UTF8));
                foreach (var v in (Dictionary<string, object>)o["vaults"])
                {
                    var d = (Dictionary<string, object>)v.Value;
                    if (!d.ContainsKey("open")) continue;
                    string root = (string)d["path"], ws = Path.Combine(root, @".obsidian\workspace.json");
                    if (!File.Exists(ws)) continue;
                    var k = (Dictionary<string, object>)js.DeserializeObject(File.ReadAllText(ws, Encoding.UTF8));
                    if (!k.ContainsKey("lastOpenFiles")) continue;
                    foreach (string rel in ((object[])k["lastOpenFiles"]).OfType<string>().Where(x => x.EndsWith(".md")))
                    {
                        string f = Path.Combine(root, rel.Replace('/', '\\'));
                        if (!File.Exists(f)) continue;
                        res.Add(FileRow("note:" + f));
                        if (res.Count == 20) return res;
                    }
                }
            }
            catch (Exception e) { Util.Log(e); }
            return res;
        }
    }
}
