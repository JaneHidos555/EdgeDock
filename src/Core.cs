using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Media;
using Microsoft.Win32;

namespace EdgeDock
{
    public class SiteItem { public string Name; public string Url; public string Browser; } // Browser: a program, or null for the common one
    public class ZoneItem { public string Id, Name; } // a time zone of Windows and what it is called here

    public class AppItem
    {
        public string Name; public string Path; public string Exe; public string Aumid;
        [ScriptIgnore] public string Key { get { return Util.AppKey(Exe ?? Path, Aumid); } }
    }

    // Items == null: a single file or folder. Items != null: a group of paths.
    public class ShelfItem
    {
        public string Path; public string Name; public List<string> Items; public bool ListView;
        public string Tint, Sign, Picture; // own look: folder colour, glyph or text on it, or a file in data\icons
        [ScriptIgnore] public bool IsGroup { get { return Items != null; } }
        [ScriptIgnore] public string Title { get { return IsGroup || !string.IsNullOrEmpty(Name) ? Name : Util.FileTitle(Path); } }
    }

    // A section made by the user. Items are row keys, see Scanner.
    public class OwnGroup { public string Id, Name; public List<string> Items = new List<string>(); }

    public class Config : Look
    {
        public List<SiteItem> Sites = new List<SiteItem>();
        public List<AppItem> Apps = new List<AppItem>();
        public List<ShelfItem> Shelf = new List<ShelfItem>();
        public List<string> SignOrder = new List<string>(); // signs of the stash as the user put them, the first row first
        public List<string> FolderTabs = new List<string>(); public int FolderTab; // open folders, and the one in front
        public int FolderSort; // 0 time, 1 name, 2 size, 3 kind
        public bool FolderListView, FullEdge, OpenStash, HideTaskbar, NoPeek, NoAppPeek, NoAlerts, NoLog, NoUpdate, NoMotion, ShelfNames, NoEdge; // NoEdge: only the keys bring it out
        public string SiteBrowser;                           // the program web sites open in, null: that of Windows
        public List<ZoneItem> Zones = new List<ZoneItem>();  // other places whose time is shown
        public Dictionary<string, ShelfItem> Faces = new Dictionary<string, ShelfItem>(); // own looks of programs, by their key
        public List<string> Muted = new List<string>();      // programs that do not call for attention
        public List<string> TrayCalls = new List<string>(); // names of those that blink beside the clock: their buttons do not count
        public Dictionary<string, string> Alerted = new Dictionary<string, string>(); // those that have called so far, with their names
        public int Side;                                     // edge of the screen: 0 left, 1 right, 2 top, 3 bottom
        public int SideLook = 2;                             // at the left or right: 0 cards, 1 island, 2 drawer
        public int ShelfGap = 18, TileGap = 14, TrayGap = 11; // how much room is left between them, in pixels
        public int ShelfSize = 42, TileSize = 28, FileSize = 60, TraySize = 17, ToolSize = 100, StripSize = 100; // how large the icons are; the last two in percent
        public int BinAt = -1;                               // where on the shelf the recycle bin is, -1: at its end
        public bool Split, SplitWins;                        // there: programs and windows on two pages, and which one is open
        public bool Boxes;                                   // cards: each part in a frame of its own

        public bool FlatWins, FlatSlim;                      // at the top or bottom: the list of windows beside the programs; FlatSlim: the width has been made to fit without it
        public int IsleWidth, IsleHeight;                    // the island, 0: the usual size
        public int FlatLook, FlatWidth, FlatHeight;          // at the top or bottom: 0 cards, 1 island, 2 drawer; no size: the usual one
        public bool IsleClick;                               // the island opens its parts only with a click, not when the mouse rests on them
        public int IsleBack;                                 // kept on the screen, what was opened goes back when the mouse leaves: 0 after a moment, 1 at once, 2 later, 3 never
        public int IsleWins, ListWins = 2;                   // how open windows are shown in the island and elsewhere: 0 tiles, 1 icons, 2 groups
        public List<string> TileOrder = new List<string>();  // programs keep their places there
        public double SideAt = 0.5;                          // and where along it: 0 one end, 1 the other
        public int StashWidth = 372;
        public bool ClipOn, NoClipPics; public int ClipMax = 100; // what is copied anywhere is kept as small tags in the stash
        public bool QuickClose;                              // goes away with the click, not only when the mouse leaves
        public Dictionary<string, int> AppKinds = new Dictionary<string, int>(); // programs the user has put elsewhere in the launcher
        public string StashDir; public int StashDays;        // where the stash keeps its files (null: in the data folder) and for how long (0: for ever)
        public bool Notes; public int NoteTab, NotePlace = 1, NoteWidth, NoteHeight, NoteHeight2;               // the card with things to do, and which side of it is up
        public List<string> AppOrder = new List<string>();   // programs as the user has put them, those that are closed just now included
        public List<AppGroup> AppGroups = new List<AppGroup>(); // groups of the launcher made by the user
        public List<string> OwnApps = new List<string>();    // shortcuts and programs that were dragged into the launcher
        public bool AlertMid;                                // cards at the top and bottom spread from the middle to both sides
        public bool NoFiles, NoInner;                        // the launcher does not look for files, or not inside them
        public int CleanAt, CleanEvery;                      // memory is given back by itself: at so many percent, or every so many minutes
        public int Letters;                                  // 0 by the screen, 1 soft, 2 sharp
        public int SaverLimit = -1;                          // energy saver limit to return to
        public int AppMods = 1, AppKey = 0x51;               // Alt + Q opens the launcher
        public List<AppUse> Uses = new List<AppUse>();       // what was opened from it
        public int HotMods = 1, HotKey = 0xC0;               // Alt + ~; 1 Alt, 2 Ctrl, 4 Shift, 8 Win
        public List<Team> Teams = new List<Team>();          // programs whose windows are leafed through like tabs
        public int TeamCall, TeamMods, TeamKey;              // what shows them beside the mouse: 0 Alt twice, 1 Ctrl twice, 2 nothing, 3 the key set here
        public bool StripFree, StripRight; public double StripX, StripY, StripMore; // carried away from its usual place: from which side of the window, how far, how far down its height, and beyond that
        public List<DialItem> Dial; public bool NoDialMouse; public int DialShape, DialLook; /* disc or petals; frosted, plain, liquid glass */ public int DialMods, DialKey; // the round menu, null: not used yet; Alt and the left button do not call it up; its own keys
        public bool Light; public Team LightTeam;            // only a strip of icons instead of the panel
        public double LightX = -1, LightY; public string LightScreen; // where it stands: 0 one side of the screen, 1 the other; below 0: the usual place
        public int CapMode, CapSize = 1, CapZoom, CapLook, CapPlain = 97, CapMist = 70, CapMilk; /* per cent, 0: from the older CapSize; plain, frosted, liquid glass; how solid each is */ public bool CapSong = true; public double CapX = -1, CapY = 0.5; public string CapScreen; // the capsule: 0 with the taskbar hidden, 1 on, 2 off; where it was put
        public int TeamLook;                                 // the shapes beside the mouse: 0 frosted, 1 clear liquid glass
        public bool NoStrip;                                 // no icons beside the window of a team
        public int NextMods = 3, NextKey = 0x27, PrevMods = 3, PrevKey = 0x25; // Ctrl + Alt + right and left
        public int TaskbarState = 2;                         // taskbar setting to return to
        public int ShowDelay = 0, HideDelay = 350, Rows = 3, Motion = 0, Pace = 1;
        public Dictionary<string, long> Dismissed = new Dictionary<string, long>(); // notes taken off the list, with the date they had
        public List<Preset> Presets = new List<Preset>();
        public List<Space> Spaces = new List<Space>();       // sets of windows to go back to
        public List<OwnGroup> Groups = new List<OwnGroup>();
        public Dictionary<string, List<string>> Orders = new Dictionary<string, List<string>>(); // hand-arranged rows per section
        public List<string> SectionOrder = new List<string>();
        public bool OneBlock, OneTabs;                       // open windows in one block; with every tab, or a line for each window
        public List<string> Loose = new List<string>(), LooseRows = new List<string>(); // groups that were deleted, and single tabs put to the other windows
        public Dictionary<string, int> CardAt = new Dictionary<string, int>(); public List<string> CardOrder = new List<string>(); // where the cards around the panel are
        public Dictionary<string, Dictionary<string, string>> PluginSet = new Dictionary<string, Dictionary<string, string>>(); // what was chosen for each plugin; @every and @rows are the ones every plugin has
        public Dictionary<string, string> Plugins = new Dictionary<string, string>(); // switched on, with the sum of the files that were agreed to
        public List<string> Hidden = new List<string>();     // parts switched off in the settings
        public List<string> Collapsed = new List<string>();  // folded sections, by title
    }

    public static class Store
    {
        public static readonly string Dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data");
        public static readonly string FilePath = Path.Combine(Dir, "config.json");
        public static Config C;

        public static void Load()
        {
            C = Read<Config>(FilePath);
#if WIN7
            if (C == null) { C = Defaults(); C.Hidden.Add("tray"); Save(); } // taking over the tray is not proven there: off until wanted
#else
            if (C == null) { C = Defaults(); Save(); }
#endif
            if (C.NoPeek && !File.ReadAllText(FilePath).Contains("\"NoAppPeek\"")) C.NoAppPeek = true; // one switch for both until 1.7.6
            try { Pages(); } catch (Exception e) { Util.Log(e); }
            C.ShowDelay = C.ShowDelay == 90 ? 0 : C.ShowDelay == 250 ? 150 : C.ShowDelay == 500 ? 400 : C.ShowDelay; // the three speeds of earlier versions
        }
        public static void Save() { Write(FilePath, C); }
        // Pages pinned by earlier versions, which took them all for one program.
        static void Pages()
        {
            foreach (var a in C.Apps.Where(x => string.IsNullOrEmpty(x.Aumid) && x.Exe != null && x.Exe.EndsWith("_proxy.exe", StringComparison.OrdinalIgnoreCase) && File.Exists(x.Path)).ToList())
            { var n = Util.AppFromFile(a.Path); if (n != null && n.Aumid != null) { a.Exe = n.Exe; a.Aumid = n.Aumid; } }
        }

        public static T Read<T>(string file) where T : class
        {
            Directory.CreateDirectory(Dir);
            if (!File.Exists(file)) return null;
            try { return new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<T>(File.ReadAllText(file, Encoding.UTF8)); }
            catch (Exception e)
            {
                Util.Log(e);
                File.Copy(file, file + ".bad", true); // keep the unreadable file, never lose it
                return null;
            }
        }

        public static void Write(string file, object value)
        {
            try
            {
                string tmp = file + ".tmp";
                File.WriteAllText(tmp, new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(value), new UTF8Encoding(false));
                if (File.Exists(file)) File.Replace(tmp, file, null); else File.Move(tmp, file);
            }
            catch (Exception e) { Util.Log(e); }
        }
        static Config Defaults()
        {
            var c = new Config();
            c.Sites.Add(new SiteItem { Name = "GitHub", Url = "https://github.com" });
            c.Sites.Add(new SiteItem { Name = "哔哩哔哩", Url = "https://www.bilibili.com" });
            c.Sites.Add(new SiteItem { Name = "YouTube", Url = "https://www.youtube.com" });
            c.Sites.Add(new SiteItem { Name = "知乎", Url = "https://www.zhihu.com" });
            c.Sites.Add(new SiteItem { Name = "小红书", Url = "https://www.xiaohongshu.com" });

            // Start from what the user already pinned to the taskbar.
            string pins = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar");
            if (Directory.Exists(pins))
                foreach (string lnk in Directory.GetFiles(pins, "*.lnk"))
                {
                    var a = Util.AppFromFile(lnk);
                    if (a != null && !c.Apps.Any(x => x.Key == a.Key)) c.Apps.Add(a);
                }
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            foreach (string d in new[] { Path.Combine(home, "Downloads"), Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) })
                if (Directory.Exists(d)) c.Shelf.Add(new ShelfItem { Path = d });
            return c;
        }
    }

    public static class Util
    {
        static readonly object logLock = new object();
        public static string LogFile { get { return Path.Combine(Store.Dir, "error.log"); } }
        public static void Log(Exception e)
        {
            if (Store.C != null && Store.C.NoLog) return;
            try
            {
                lock (logLock)
                {
                    string f = LogFile;
                    if (File.Exists(f) && new FileInfo(f).Length > 200000) File.Delete(f);
                    File.AppendAllText(f, DateTime.Now.ToString("s") + " " + e + "\r\n");
                }
            }
            catch { }
        }

        public static string FileTitle(string p)
        {
            string n = Path.GetFileName(p.TrimEnd('\\'));
            return n.Length == 0 ? p : n;
        }

        // Store apps live in versioned folders, so identify them without the version.
        public static string AppKey(string exe, string aumid)
        {
            if (!string.IsNullOrEmpty(aumid)) return "aumid:" + aumid.ToLowerInvariant();
            return (exe ?? "").ToLowerInvariant();
        }

        [System.Runtime.InteropServices.DllImport("shell32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern uint ExtractIconEx(string file, int index, IntPtr big, IntPtr small, uint n);
        static readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> hasIcon = new System.Collections.Concurrent.ConcurrentDictionary<string, bool>();
        // Some programs from the Store (Muse) carry no icon in the exe, only in their package.
        public static bool HasIcon(string exe) { return hasIcon.GetOrAdd(exe, x => ExtractIconEx(x, -1, IntPtr.Zero, IntPtr.Zero, 0) > 0); }

        // The names browsers give their windows: "MSEdge", "Chrome.UserData.Profile2"; with "_crx_" or the address of a page in it, it is a page that was made an app.
        static readonly System.Text.RegularExpressions.Regex OwnWindow = new System.Text.RegularExpressions.Regex(@"^[^.!]+(\.(UserData|Default|Profile)[^!]*)?$|^(Mozilla|Microsoft\.MicrosoftEdge)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        public static bool IsPage(string aumid) { return !string.IsNullOrEmpty(aumid) && (aumid.IndexOf("_crx_", StringComparison.OrdinalIgnoreCase) >= 0 || !OwnWindow.IsMatch(aumid)); }
        static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> pages = new System.Collections.Concurrent.ConcurrentDictionary<string, string>();
        public static string PageName(string aumid) { string n = pages.GetOrAdd(aumid, a => Native.AppTitle(a) ?? ""); return n.Length == 0 ? null : n; }

        // Prefer the exe's own icon: the Store variant can be plain white, made for a dark taskbar.
        public static string IconOf(string exe, string aumid)
        {
            if (!string.IsNullOrEmpty(aumid) && Scanner.IsBrowser(exe) && IsPage(aumid)) return PageName(aumid) != null ? "shell:AppsFolder\\" + aumid : exe;
            bool host = exe != null && exe.EndsWith("\\ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(aumid) || (!host && File.Exists(exe) && HasIcon(exe))) return exe;
            return "shell:AppsFolder\\" + aumid;
        }

        public static AppItem AppFromFile(string file)
        {
            string exe = file, page = null;
            if (file.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                    exe = (string)sh.CreateShortcut(file).TargetPath;
                    // The shortcut of such a page leads to a helper all of them share; what it stands for is written beside it.
                    if (exe != null && exe.EndsWith("_proxy.exe", StringComparison.OrdinalIgnoreCase))
                    {
                        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")); string id = shell.NameSpace(Path.GetDirectoryName(file)).ParseName(Path.GetFileName(file)).ExtendedProperty("System.AppUserModel.ID") as string;
                        string main = exe.Substring(0, exe.Length - 10) + ".exe"; if (IsPage(id) && File.Exists(main)) { exe = main; page = id; }
                    }
                }
                catch (Exception e) { Log(e); return null; }
                if (string.IsNullOrEmpty(exe) && Path.GetFileName(file).IndexOf("Explorer", StringComparison.OrdinalIgnoreCase) >= 0)
                    exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
            }
            if (string.IsNullOrEmpty(exe) || !File.Exists(exe)) return null;
            return new AppItem { Name = Path.GetFileNameWithoutExtension(file), Path = file, Exe = exe, Aumid = page };
        }

        public static string Ago(DateTime t)
        {
            var d = DateTime.Now - t;
            if (d.TotalMinutes < 5) return "刚刚";
            if (d.TotalHours < 1) return (int)d.TotalMinutes + "分";
            if (d.TotalDays < 1) return (int)d.TotalHours + "时";
            if (d.TotalDays < 60) return (int)d.TotalDays + "天";
            return t.ToString("yyyy/M");
        }

        public static void Start(string file, string args = null)
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(file, args ?? "") { UseShellExecute = true });
            }
            catch (System.ComponentModel.Win32Exception e)
            {
                if (e.NativeErrorCode != 1223) // the user cancelled
                    Ui.Say("打不开：" + file + "\n" + e.Message);
            }
        }
    }
}
