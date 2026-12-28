using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace EdgeDock
{
    // The names of all files on the built-in drives, for the search of the launcher. They lie in one file per drive in the data
    // folder and are read from there for every search, so nothing of it stays in memory. Nothing leaves the computer.
    //
    // A file is a row of lines: 0x01 and the path of a folder, then what is in it. A folder in it begins with 0x02. Behind a tab
    // come the first letters of how a Chinese name is read.
    public static class Disk
    {
        public class Hit { public string Path; public bool Folder; public double Score; }

        static string Dir { get { return System.IO.Path.Combine(Store.Dir, "files"); } }
        static string FileOf(string root) { return System.IO.Path.Combine(Dir, root.Substring(0, 1).ToUpperInvariant() + ".idx"); }
        static string DirtyFile { get { return System.IO.Path.Combine(Dir, "changed.txt"); } }
        public static bool On { get { return !Store.C.NoFiles; } }
        public static bool Ready { get { return Directory.Exists(Dir) && Directory.GetFiles(Dir, "*.idx").Length > 0; } }
        public static bool Busy { get { return working != 0; } }
        static volatile bool firstTime; public static bool Partly { get { return working != 0 && firstTime; } } // not everything is known yet
        public static int Found; // how many names have been read in the present round
        public static event Action Changed;
        static void Tell() { var c = Changed; if (c != null) c(); }

        static List<string> Roots()
        {
            return DriveInfo.GetDrives().Where(d => { try { return d.DriveType == DriveType.Fixed && d.IsReady; } catch (IOException) { return false; } }).Select(d => d.RootDirectory.FullName).ToList();
        }

        // ---------- keeping it up to date ----------

        static int working; static volatile bool stop; static DateTime tried;
        static readonly ConcurrentDictionary<string, long> dirty = new ConcurrentDictionary<string, long>(StringComparer.OrdinalIgnoreCase); // folders that have changed since they were read
        static readonly List<FileSystemWatcher> watchers = new List<FileSystemWatcher>(); static bool loaded;

        // At the start of the program: only for those who use it.
        public static async void Start()
        {
            await Task.Delay(90000);
            if (On && Ready) { Watch(); Renew(TimeSpan.FromHours(1)); }
        }
        // The launcher has been opened.
        public static void Need() { if (!On) return; if (!Ready) Renew(TimeSpan.Zero); else { Watch(); Renew(TimeSpan.FromHours(6)); } }

        public static void Set(bool on)
        {
            Store.C.NoFiles = !on; Store.Save();
            if (on) { stop = false; Need(); return; }
            stop = true; lock (watchers) { foreach (var w in watchers) w.Dispose(); watchers.Clear(); } dirty.Clear(); loaded = false;
            Task.Run(() => { for (int n = 0; n < 100 && working != 0; n++) Thread.Sleep(50); if (!On) try { if (Directory.Exists(Dir)) Directory.Delete(Dir, true); } catch (IOException e) { Util.Log(e); } catch (UnauthorizedAccessException e) { Util.Log(e); } });
        }

        public static void Renew(TimeSpan older)
        {
            var old = Roots().Where(r => { var f = new FileInfo(FileOf(r)); return !f.Exists || older == TimeSpan.Zero || DateTime.UtcNow - f.LastWriteTimeUtc > older; }).ToList();
            if (old.Count == 0 || Interlocked.CompareExchange(ref working, 1, 0) != 0) return;
            tried = DateTime.UtcNow; bool first = !Ready; firstTime = first; Found = 0; stop = false;
            var t = new Thread(() =>
            {
                try
                {
                    // Later rounds stay out of everybody's way: Windows gives this thread the disk only when nobody else wants it.
                    if (!first) SetThreadPriority(GetCurrentThread(), 0x10000);
                    Directory.CreateDirectory(Dir); Load(); Tell();
                    Watch(); // before anything is read, so that nothing is missed meanwhile
                    Action<string> one = r => { if (stop) return; long at = DateTime.UtcNow.Ticks; try { Walk(r); } catch (IOException e) { Util.Log(e); } catch (UnauthorizedAccessException e) { Util.Log(e); } Clean(r, at); Tell(); };
                    if (first) Parallel.ForEach(old, new ParallelOptions { MaxDegreeOfParallelism = 3 }, one); else old.ForEach(one);
                }
                catch (Exception e) { Util.Log(e); }
                finally { working = 0; Tell(); }
            }) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "files" };
            t.Start();
        }

        static void Load()
        {
            lock (dirty) { if (loaded) return; loaded = true; if (File.Exists(DirtyFile)) foreach (string s in File.ReadAllLines(DirtyFile, Encoding.UTF8)) if (s.Length > 0) dirty[s] = 0; }
        }
        static void Clean(string root, long at)
        {
            if (stop) return; long x; foreach (var d in dirty.ToArray()) if (d.Key.StartsWith(root, StringComparison.OrdinalIgnoreCase) && d.Value < at) dirty.TryRemove(d.Key, out x);
            lock (dirty) File.WriteAllLines(DirtyFile, dirty.Keys.ToArray(), new UTF8Encoding(false));
        }
        static void Mark(string dir)
        {
            if (string.IsNullOrEmpty(dir) || dir.StartsWith(Store.Dir, StringComparison.OrdinalIgnoreCase) || dir.IndexOf("\\$RECYCLE.BIN", StringComparison.OrdinalIgnoreCase) >= 0) return;
            bool known = dirty.ContainsKey(dir); dirty[dir] = DateTime.UtcNow.Ticks; if (known) return;
            try { lock (dirty) if (Directory.Exists(Dir)) File.AppendAllText(DirtyFile, dir + "\r\n", new UTF8Encoding(false)); } catch (IOException) { }
            if (dirty.Count > 300 && (DateTime.UtcNow - tried).TotalMinutes > 30) Renew(TimeSpan.FromMinutes(1));
        }

        // Where people keep things: their own folders, and the other drives. The rest of the system drive changes all the time by itself.
        static void Watch()
        {
            lock (watchers)
            {
                if (watchers.Count > 0 || !On) return; Load();
                string sys = System.IO.Path.GetPathRoot(Environment.SystemDirectory); var l = Roots().Where(r => !Same(r, sys)).ToList();
                var own = new[] { Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.MyPictures, Environment.SpecialFolder.MyMusic, Environment.SpecialFolder.MyVideos }.Select(Environment.GetFolderPath).ToList();
                own.Add(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads")); own = own.Select(Real).ToList(); mine = own.Where(d => d.Length > 3).Select(d => d.ToLowerInvariant().TrimEnd('\\') + "\\").ToArray();
                foreach (string d in own.OrderBy(x => x.Length)) if (d.Length > 3 && Directory.Exists(d) && !l.Any(x => (d + "\\").StartsWith(x.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))) l.Add(d);
                foreach (string d in l)
                    try
                    {
                        var w = new FileSystemWatcher(d) { IncludeSubdirectories = true, NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName, InternalBufferSize = 65536 };
                        w.Created += (s, e) => { Mark(Up(e.FullPath)); Inside(e.FullPath); }; w.Deleted += (s, e) => Mark(Up(e.FullPath));
                        w.Renamed += (s, e) => { Mark(Up(e.OldFullPath)); Mark(Up(e.FullPath)); Inside(e.FullPath); };
                        w.EnableRaisingEvents = true; watchers.Add(w);
                    }
                    catch (ArgumentException e) { Util.Log(e); } catch (IOException e) { Util.Log(e); }
            }
        }
        // Where a folder really is, if there is a link on the way: each file is to be found once.
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateFile(string p, int access, int share, IntPtr sec, int how, int flags, IntPtr t);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int GetFinalPathNameByHandle(IntPtr h, StringBuilder s, int n, int flags);
        static string Real(string p)
        {
            IntPtr h = p.Length < 4 ? new IntPtr(-1) : CreateFile(p, 0, 7, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero); if (h == new IntPtr(-1)) return p;
            try { var s = new StringBuilder(1024); int n = GetFinalPathNameByHandle(h, s, s.Capacity, 0); string r = s.ToString(); return n > 0 && n < s.Capacity && r.StartsWith(@"\\?\") && r.Length > 6 && r[5] == ':' ? r.Substring(4) : p; } finally { Native.CloseHandle(h); }
        }
        static bool Same(string a, string b) { return string.Equals(a.TrimEnd('\\'), b.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase); }
        static string Up(string p) { int i = p.LastIndexOf('\\'); return i < 0 ? "" : i == 2 ? p.Substring(0, 3) : p.Substring(0, i); }
        // A folder that came as a whole brings everything below it along without a word.
        static void Inside(string path)
        {
            if (!Directory.Exists(path)) return;
            Task.Run(() =>
            {
                var next = new Queue<string>(); next.Enqueue(path); int n = 0;
                while (next.Count > 0 && n++ < 200) { string d = next.Dequeue(); Mark(d); try { foreach (string x in Directory.EnumerateDirectories(d)) next.Enqueue(x); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
            });
        }

        // ---------- reading the drives ----------

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 4)] // the times are pairs of halves there
        struct DATA { public uint attr; public long made, read, wrote; public uint high, low, a, b; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string name; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)] public string alt; }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr FindFirstFileEx(string path, int level, out DATA d, int op, IntPtr filter, int flags);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool FindNextFile(IntPtr h, out DATA d);
        [DllImport("kernel32.dll")] static extern bool FindClose(IntPtr h);
        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentThread();
        [DllImport("kernel32.dll")] static extern bool SetThreadPriority(IntPtr t, int p);

        static readonly HashSet<string> Never = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "$RECYCLE.BIN", "System Volume Information", "$WinREAgent", "WinSxS", "servicing", "SoftwareDistribution", "$SysReset" };

        static void Walk(string root)
        {
            string file = FileOf(root), fresh = file + ".new"; var letters = Pinyin.Letters();
            var line = new byte[4096]; var next = new Stack<string>(); next.Push(root);
            using (var to = new BufferedStream(new FileStream(fresh, FileMode.Create, FileAccess.Write, FileShare.None), 1 << 18))
                while (next.Count > 0)
                {
                    if (stop) break;
                    string dir = next.Pop(), at = dir.TrimEnd('\\'); bool said = false; DATA d;
                    if (at.StartsWith(Dir, StringComparison.OrdinalIgnoreCase)) continue;
                    // Names only, many at a time.
                    IntPtr h = FindFirstFileEx(@"\\?\" + at + @"\*", 1, out d, 0, IntPtr.Zero, 2); if (h == new IntPtr(-1)) continue;
                    try
                    {
                        do
                        {
                            string n = d.name; if (n == "." || n == "..") continue;
                            bool folder = (d.attr & 0x10) != 0; if (folder && Never.Contains(n)) continue;
                            if (!said) { said = true; line[0] = 1; int k = Encoding.UTF8.GetBytes(dir, 0, Math.Min(dir.Length, 1300), line, 1); line[k + 1] = 10; to.Write(line, 0, k + 2); }
                            int len = Line(n, folder, letters, line); to.Write(line, 0, len); Interlocked.Increment(ref Found);
                            if (folder && ((d.attr & 0x400) == 0 || d.a != 0xA0000003 && d.a != 0xA000000C) && at.Length + n.Length < 1200) next.Push(at + "\\" + n); // not through links, they lead round in circles
                        } while (FindNextFile(h, out d));
                    }
                    finally { FindClose(h); }
                }
            if (stop) { File.Delete(fresh); return; }
            if (File.Exists(file)) File.Replace(fresh, file, null); else File.Move(fresh, file);
        }

        static int Line(string n, bool folder, char[] letters, byte[] line)
        {
            int k = 0; if (folder) line[k++] = 2;
            k += Encoding.UTF8.GetBytes(n, 0, n.Length, line, k); bool han = false;
            foreach (char c in n) if (c >= 0x4E00 && c < 0xA000) { han = true; break; }
            if (han && letters != null)
            {
                line[k++] = 9;
                foreach (char c in n) { char y = c >= 0x4E00 && c < 0xA000 ? letters[c - 0x4E00] : c; if (y >= 'A' && y <= 'Z') y = (char)(y + 32); if (y >= 'a' && y <= 'z' || y >= '0' && y <= '9') line[k++] = (byte)y; }
            }
            line[k++] = 10; return k;
        }

        // ---------- searching ----------

        const int Part = 4 << 20, Most = 60;

        class Best
        {
            public readonly List<Hit> All = new List<Hit>(); public double Worst = double.MaxValue;
            public void Add(string dir, string name, bool folder, double s)
            {
                All.Add(new Hit { Path = dir.TrimEnd('\\') + "\\" + name, Folder = folder, Score = s });
                if (All.Count < Most * 2) return;
                All.Sort((a, b) => a.Score.CompareTo(b.Score)); All.RemoveRange(Most, All.Count - Most); Worst = All[Most - 1].Score;
            }
        }

        // One letter would find everything.
        public static bool Short(string q) { q = q.Trim(); return q.Length == 0 || q.Length == 1 && q[0] < 0x2E80; }

        public static List<Hit> Search(string q, int many, Func<bool> late)
        {
            var words = q.ToLowerInvariant().Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries).OrderByDescending(w => w.Length).Select(w => Encoding.UTF8.GetBytes(w)).ToArray();
            var none = new List<Hit>(); if (words.Length == 0 || Short(q) || !Directory.Exists(Dir)) return none; Load();
            var parts = new List<Tuple<string, long, long>>();
            foreach (string f in Directory.GetFiles(Dir, "*.idx")) { long n = new FileInfo(f).Length; for (long a = 0; a < n; a += Part) parts.Add(Tuple.Create(f, a, Math.Min(n, a + Part))); }
            var changed = dirty.Keys.ToArray(); var gone = new HashSet<string>(changed.Select(d => d.TrimEnd('\\')), StringComparer.OrdinalIgnoreCase); var all = new List<Hit>();
            Parallel.ForEach(parts, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Math.Min(4, Environment.ProcessorCount / 2)) }, () => new Best(), (p, state, best) =>
            {
                if (late()) { state.Stop(); return best; }
                try { Scan(p.Item1, p.Item2, p.Item3, words, gone, best); } catch (IOException) { } // just being replaced
                return best;
            }, best => { lock (all) all.AddRange(best.All); });
            if (late()) return none;
            // What has changed since is looked at itself.
            var own = new Best(); var line = new byte[4096]; var letters = Pinyin.Letters();
            foreach (string d in changed.OrderByDescending(x => { long t; return dirty.TryGetValue(x, out t) ? t : 0; }).Take(300))
            {
                if (late()) return none;
                try { double low = Far(d); foreach (var f in new DirectoryInfo(d).EnumerateFileSystemInfos()) { bool folder = (f.Attributes & FileAttributes.Directory) != 0; if (f.Name.Length > 255) continue; int n = Line(f.Name, folder, letters, line); double s = Rate(line, folder ? 1 : 0, n - 1, words); if (s >= 0) own.Add(d, f.Name, folder, s + low - (folder ? 0.3 : 0)); } }
                catch (IOException) { } catch (UnauthorizedAccessException) { } catch (ArgumentException) { }
            }
            all.AddRange(own.All); var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase); var r = new List<Hit>();
            foreach (var h in all.OrderBy(x => x.Score).ThenBy(x => x.Path.Length))
            {
                if (r.Count >= many || late()) break;
                if (!seen.Add(h.Path)) continue;
                int a = GetFileAttributes(h.Path); if (a == -1 || (a & 6) != 0) continue; // gone, or hidden
                r.Add(h);
            }
            return r;
        }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int GetFileAttributes(string p);

        // Begins with the first folder after the start and goes on past the end until the next one.
        static void Scan(string file, long from, long to, byte[][] words, HashSet<string> gone, Best best)
        {
            var b = new byte[1 << 18]; int have = 0, at = 0; long pos = from; bool on = from == 0, skip = false; string dir = null; double low = 0; var raw = new byte[4096]; int rawN = 0; bool rated = false;
            using (var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1))
            {
                s.Position = from; if (from > 0) { s.Position = from - 1; pos = from - 1; }
                bool lineStart = from == 0;
                while (true)
                {
                    if (at > 0) { Buffer.BlockCopy(b, at, b, 0, have - at); have -= at; at = 0; }
                    int n = s.Read(b, have, b.Length - have); if (n == 0) return; have += n;
                    if (!lineStart) { int k = Array.IndexOf(b, (byte)10, 0, have); if (k < 0) { pos += have; have = 0; continue; } at = k + 1; pos += k + 1; lineStart = true; }
                    while (true)
                    {
                        int end = Array.IndexOf(b, (byte)10, at, have - at); if (end < 0) break;
                        if (b[at] == 1)
                        {
                            if (pos >= to) return; // belongs to the next part
                            on = true; rated = false; rawN = Math.Min(raw.Length, end - at - 1); Buffer.BlockCopy(b, at + 1, raw, 0, rawN);
                        }
                        else if (on)
                        {
                            bool folder = b[at] == 2; double r = Rate(b, folder ? at + 1 : at, end, words);
                            if (r >= 0 && r - 1.3 < best.Worst)
                            {
                                if (!rated) { rated = true; dir = Encoding.UTF8.GetString(raw, 0, rawN); low = Far(dir); skip = gone.Contains(dir.TrimEnd('\\')); }
                                r += low - (folder ? 0.3 : 0);
                                if (!skip && r < best.Worst) { int a = folder ? at + 1 : at, tab = Array.IndexOf(b, (byte)9, a, end - a); best.Add(dir, Encoding.UTF8.GetString(b, a, (tab < 0 ? end : tab) - a), folder, r); }
                            }
                        }
                        pos += end + 1 - at; at = end + 1; if (at >= have) break;
                    }
                }
            }
        }

        static byte Low(byte c) { return c >= 65 && c <= 90 ? (byte)(c + 32) : c; }
        static bool Letter(byte c) { return c >= 97 && c <= 122 || c >= 65 && c <= 90 || c >= 48 && c <= 57 || c >= 128; }
        // Smaller is better, below zero: not all words are in it.
        static double Rate(byte[] b, int from, int end, byte[][] words)
        {
            double sum = 0;
            for (int w = 0; w < words.Length; w++)
            {
                var q = words[w]; byte q0 = q[0]; int last = end - q.Length, hit = -1; bool tab = false; double mine = -1;
                for (int i = from; i <= last; i++)
                {
                    byte c = b[i]; if (c == 9) { tab = true; from = i + 1; if (hit >= 0) break; continue; }
                    if (c != q0 && Low(c) != q0) continue;
                    int k = 1; while (k < q.Length && Low(b[i + k]) == q[k]) k++;
                    if (k < q.Length) continue;
                    double now = tab ? i == from ? (i + k == end ? 0.9 : 2.4) : 3.6 : i == from ? (i + k == end || b[i + k] == 46 || b[i + k] == 9 ? 0 : 1) : !Letter(b[i - 1]) ? 1.8 : 2.8;
                    if (mine < 0 || now < mine) { mine = now; hit = i; }
                    if (mine <= 1) break;
                }
                while (from > 0 && b[from - 1] != 10 && b[from - 1] != 2 && b[from - 1] != 1) from--; // back to the name for the next word
                if (mine < 0) return -1;
                sum += mine;
            }
            return sum / words.Length + Math.Min(1.2, (end - from) * 0.012);
        }

        static string[] mine = new string[0];
        static readonly string Me = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile).ToLowerInvariant() + "\\";
        // Folders nobody means when looking for a file of their own.
        static double Far(string dir)
        {
            string d = dir.ToLowerInvariant().TrimEnd('\\') + "\\"; double r = 0;
            if (d.Contains("\\windows\\")) r += 4; if (d.Contains("\\appdata\\") || d.Contains("\\programdata\\")) r += 2.5; if (d.Contains("\\program files")) r += 2;
            if (d.Contains("\\node_modules\\") || d.Contains("\\site-packages\\") || d.Contains("\\.")) r += 3; if (d.Contains("cache")) r += 1.5; if (d.Contains("\\temp\\")) r += 1.5;
            if (r == 0 && (d.StartsWith(Me) || mine.Any(d.StartsWith))) r -= 0.6;
            return r;
        }
    }

    // What is written inside files is known to the search of Windows itself, for the folders it covers.
    static class Inner
    {
        public static List<string> Find(string q, int many)
        {
            var l = new List<string>(); q = q.Trim().Replace("\"", " ").Replace("'", "''"); if (q.Length < 2) return l;
            try
            {
                using (var c = new System.Data.OleDb.OleDbConnection("Provider=Search.CollatorDSO;Extended Properties='Application=Windows'"))
                {
                    c.Open();
                    using (var a = new System.Data.OleDb.OleDbCommand("SELECT TOP " + many * 2 + " System.ItemUrl FROM SystemIndex WHERE SCOPE='file:' AND CONTAINS(System.Search.Contents,'\"" + q + "*\"')", c) { CommandTimeout = 4 })
                    using (var r = a.ExecuteReader())
                        while (r.Read() && l.Count < many) { string p = r[0] as string; if (p == null || !p.StartsWith("file:")) continue; p = p.Substring(5).Replace('/', '\\'); /* the other name of a path is translated: C:\Users is called differently there */ if ( (File.Exists(p) || Directory.Exists(p))) l.Add(p); }
                }
            }
            catch (System.Data.OleDb.OleDbException) { } catch (InvalidOperationException) { } catch (COMException) { } // switched off on this computer
            return l;
        }
    }
}
