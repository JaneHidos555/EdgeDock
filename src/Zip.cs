using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Threading;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace EdgeDock
{
    // Packing into ZIP and unpacking. ZIP and GZ are read here; for the others the tar of Windows, 7-Zip or WinRAR does the work.
    // Everything is made under a passing name first, so nothing half done is left and nothing that was there is ever replaced.
    public static class Zip
    {
        public class Job { public volatile bool Stop; public volatile int Percent = -1; public void Check() { if (Stop) throw new OperationCanceledException(); } }
        public class Locked : Exception { }
        public class NoTool : Exception { }

        static readonly string[] Ends = { ".tar.gz", ".tar.bz2", ".tar.xz", ".tar.zst", ".zip", ".rar", ".7z", ".tar", ".tgz", ".tbz2", ".txz", ".gz" };
        static string End(string p) { return Ends.FirstOrDefault(e => p.EndsWith(e, StringComparison.OrdinalIgnoreCase) && Path.GetFileName(p).Length > e.Length); }
        public static bool Is(string p) { return End(p) != null && File.Exists(p); }

        static string Free(string dir, string stem, string end)
        {
            string to = Path.Combine(dir, stem + end);
            for (int n = 2; File.Exists(to) || Directory.Exists(to); n++) to = Path.Combine(dir, stem + " (" + n + ")" + end);
            return to;
        }
        static string Passing(string dir) { return Path.Combine(dir, ".ps-" + Guid.NewGuid().ToString("N").Substring(0, 8)); }

        static void Pour(Stream from, Stream to, Job job, Action<byte[], int> each)
        {
            var b = new byte[1 << 17]; int n;
            while ((n = from.Read(b, 0, b.Length)) > 0) { job.Check(); each(b, n); to.Write(b, 0, n); }
        }

        // ---------- packing ----------

        static readonly HashSet<string> Dense = new HashSet<string>(".zip .rar .7z .gz .jpg .jpeg .png .gif .webp .heic .mp4 .mkv .mov .avi .webm .mp3 .m4a .aac .flac .ogg .docx .xlsx .pptx".Split(' '), StringComparer.OrdinalIgnoreCase);
        class Part { public string From, Name; public long Size; public bool Folder; }

        static void Gather(string p, string name, List<Part> all, Job job)
        {
            job.Check();
            if (File.Exists(p)) { all.Add(new Part { From = p, Name = name, Size = new FileInfo(p).Length }); return; }
            var d = new DirectoryInfo(p); if (!d.Exists) throw new FileNotFoundException(null, p);
            all.Add(new Part { From = p, Name = name + "/", Folder = true });
            if ((d.Attributes & FileAttributes.ReparsePoint) != 0) return; // leads somewhere else, perhaps in a circle
            foreach (var f in d.GetFileSystemInfos()) Gather(f.FullName, name + "/" + f.Name, all, job);
        }

        public static string Pack(string[] files, string dir, Job job)
        {
            var all = new List<Part>(); foreach (string f in files) Gather(f, Util.FileTitle(f), all, job);
            long total = Math.Max(1, all.Sum(x => x.Size)), done = 0;
            string stem = files.Length > 1 ? new DirectoryInfo(dir).Name : Directory.Exists(files[0]) ? Util.FileTitle(files[0]) : Path.GetFileNameWithoutExtension(files[0]);
            if (stem.Length == 0 || stem.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) stem = "压缩文件";
            string temp = Passing(dir);
            try
            {
                using (var to = new FileStream(temp, FileMode.CreateNew, FileAccess.ReadWrite))
                {
                    File.SetAttributes(temp, FileAttributes.Hidden);
                    using (var z = new ZipArchive(to, ZipArchiveMode.Create))
                        foreach (var x in all)
                        {
                            job.Check();
                            var e = z.CreateEntry(x.Name, Dense.Contains(Path.GetExtension(x.From)) ? CompressionLevel.Fastest : CompressionLevel.Optimal);
                            var at = x.Folder ? Directory.GetLastWriteTime(x.From) : File.GetLastWriteTime(x.From);
                            if (at.Year >= 1980 && at.Year <= 2107) e.LastWriteTime = at;
                            if (x.Folder) continue;
                            using (var from = new FileStream(x.From, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                            using (var into = e.Open()) Pour(from, into, job, (b, n) => { done += n; job.Percent = (int)Math.Min(99, done * 100 / total); });
                        }
                }
                string end = Free(dir, stem, ".zip"); File.Move(temp, end); File.SetAttributes(end, FileAttributes.Normal); return end;
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        // ---------- unpacking ----------

        // One thing inside: it is put beside the archive. Several: they get a folder with the name of the archive.
        public static string Unpack(string archive, Job job)
        {
            string dir = Path.GetDirectoryName(archive), end = End(archive), file = Path.GetFileName(archive), stem = file.Substring(0, file.Length - end.Length).TrimEnd(' ', '.');
            if (stem.Length == 0) stem = "解压";
            string temp = Passing(dir);
            try
            {
                Clean(temp);
                if (end == ".gz") Gz(archive, Path.Combine(temp, stem), job);
                else if (end == ".zip")
                {
                    try { Read(archive, temp, job); }
                    catch (InvalidDataException) { Clean(temp); job.Percent = -1; Tools(archive, end, temp, job); } // a way of packing not known here
                }
                else Tools(archive, end, temp, job);
                var top = Directory.GetFileSystemEntries(temp); if (top.Length == 0) throw new InvalidDataException();
                Mark(archive, temp, job); job.Check();
                string to;
                if (top.Length > 1) { to = Free(dir, stem, ""); Directory.Move(temp, to); File.SetAttributes(to, FileAttributes.Directory); }
                else if (Directory.Exists(top[0])) { to = Free(dir, Path.GetFileName(top[0]), ""); Directory.Move(top[0], to); }
                else { to = Free(dir, Path.GetFileNameWithoutExtension(top[0]), Path.GetExtension(top[0])); File.Move(top[0], to); }
                return to;
            }
            finally { Drop(temp); }
        }

        static void Clean(string temp) { Drop(temp); Directory.CreateDirectory(temp); File.SetAttributes(temp, FileAttributes.Directory | FileAttributes.Hidden); }
        static void Drop(string temp)
        {
            if (!Directory.Exists(temp)) return;
            try { Directory.Delete(temp, true); }
            catch (Exception)
            {
                try { foreach (var f in new DirectoryInfo(temp).GetFiles("*", SearchOption.AllDirectories)) f.Attributes = FileAttributes.Normal; Directory.Delete(temp, true); } // read-only ones
                catch (Exception e) { Util.Log(e); }
            }
        }

        static void Gz(string archive, string to, Job job)
        {
            using (var f = File.OpenRead(archive)) using (var g = new GZipStream(f, CompressionMode.Decompress)) using (var o = new FileStream(to, FileMode.CreateNew))
                Pour(g, o, job, (b, n) => job.Percent = (int)(f.Position * 99 / Math.Max(1, f.Length)));
        }

        // Names written by older programs do not say in which code page they are. Real UTF-8 is hardly ever anything else by chance.
        static Encoding Names(string archive)
        {
            using (var f = File.OpenRead(archive)) using (var z = new ZipArchive(f, ZipArchiveMode.Read, false, Encoding.GetEncoding(28591)))
            {
                var strict = new UTF8Encoding(false, true);
                foreach (var e in z.Entries.Where(e => e.FullName.Any(c => c > 127) && e.FullName.All(c => c < 256) && (Flags(e) & 0x800) == 0))
                    try { strict.GetString(Encoding.GetEncoding(28591).GetBytes(e.FullName)); }
                    catch (DecoderFallbackException) { return Encoding.Default.CodePage == 65001 ? Encoding.GetEncoding(936) : Encoding.Default; }
                return Encoding.UTF8;
            }
        }
        static readonly FieldInfo flagField = typeof(ZipArchiveEntry).GetField("_generalPurposeBitFlag", BindingFlags.Instance | BindingFlags.NonPublic), crcField = typeof(ZipArchiveEntry).GetField("_crc32", BindingFlags.Instance | BindingFlags.NonPublic);
        static int Flags(ZipArchiveEntry e) { return flagField == null ? 0 : Convert.ToInt32(flagField.GetValue(e)); }

        static readonly string[] Devices = { "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9" };
        // The place inside the new folder; an archive must not be able to write anywhere else.
        static string Place(string name)
        {
            var parts = new List<string>();
            foreach (string x in name.Split('/', '\\'))
            {
                if (x.Length == 0 || x == ".") continue;
                if (x == "..") throw new UnauthorizedAccessException("unsafe name in archive");
                string p = new string(x.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c).ToArray()).TrimEnd(' ', '.');
                if (p.Length == 0) p = "_";
                if (Devices.Contains(p.Split('.')[0].TrimEnd(), StringComparer.OrdinalIgnoreCase)) p = "_" + p;
                parts.Add(p);
            }
            return parts.Count == 0 ? null : string.Join("\\", parts);
        }

        static void Read(string archive, string temp, Job job)
        {
            using (var f = File.OpenRead(archive)) using (var z = new ZipArchive(f, ZipArchiveMode.Read, false, Names(archive)))
            {
                var all = z.Entries.Where(e => !e.FullName.StartsWith("__MACOSX/")).ToList(); // what a Mac adds for itself
                if (all.Any(e => (Flags(e) & 1) != 0)) throw new Locked();
                long total = Math.Max(1, all.Sum(e => e.Length)), done = 0; Room(temp, total);
                foreach (var e in all)
                {
                    job.Check();
                    string place = Place(e.FullName); if (place == null) continue;
                    string to = Path.Combine(temp, place);
                    if (e.FullName.EndsWith("/") || e.FullName.EndsWith("\\")) { Directory.CreateDirectory(to); continue; }
                    string home = Path.GetDirectoryName(to); Directory.CreateDirectory(home);
                    if (File.Exists(to) || Directory.Exists(to)) to = Free(home, Path.GetFileNameWithoutExtension(to), Path.GetExtension(to)); // names that differ only in case
                    long size = 0; uint crc = 0xFFFFFFFF;
                    using (var from = e.Open()) using (var into = new FileStream(to, FileMode.CreateNew))
                        Pour(from, into, job, (b, n) =>
                        {
                            size += n; done += n; if (size > e.Length) throw new InvalidDataException();
                            for (int i = 0; i < n; i++) crc = table[(crc ^ b[i]) & 255] ^ (crc >> 8);
                            job.Percent = (int)Math.Min(99, done * 100 / total);
                        });
                    if (size != e.Length || crcField != null && Convert.ToUInt32(crcField.GetValue(e)) != ~crc) throw new InvalidDataException(); // damaged, or packed in another way
                    try { File.SetLastWriteTime(to, e.LastWriteTime.DateTime); } catch (ArgumentException) { }
                }
            }
        }
        static readonly uint[] table = Enumerable.Range(0, 256).Select(i => { uint c = (uint)i; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1; return c; }).ToArray();

        static void Room(string dir, long need)
        {
            long free; try { free = new DriveInfo(Path.GetPathRoot(dir)).AvailableFreeSpace; } catch (ArgumentException) { return; } // a network folder
            if (need > free) throw new IOException("no room", unchecked((int)0x80070070));
        }

        static string FromKey(string key, string value)
        {
            foreach (var root in new[] { Registry.LocalMachine, Registry.CurrentUser })
                using (var k = root.OpenSubKey(key)) { string s = k == null ? null : k.GetValue(value) as string; if (!string.IsNullOrEmpty(s)) return s; }
            return null;
        }

        static void Tools(string archive, string end, string temp, Job job)
        {
            var all = new List<string[]>();
            all.Add(new[] { Path.Combine(Environment.SystemDirectory, "tar.exe"), "-xf \"" + archive + "\" -C \"" + temp + "\"" });
            string seven = FromKey(@"SOFTWARE\7-Zip", "Path64") ?? FromKey(@"SOFTWARE\7-Zip", "Path"), rar = FromKey(@"SOFTWARE\WinRAR", "exe64") ?? FromKey(@"SOFTWARE\WinRAR", "exe32");
            if (seven != null && (end == ".zip" || end == ".rar" || end == ".7z" || end == ".tar")) all.Add(new[] { Path.Combine(seven, "7z.exe"), "x -y -p -o\"" + temp + "\" -- \"" + archive + "\"" });
            if (rar != null && end == ".rar") all.Add(new[] { Path.Combine(Path.GetDirectoryName(rar), "UnRAR.exe"), "x -y -p- -idq -- \"" + archive + "\" \"" + temp + "\\\\\"" });
            // The tar of Windows gives up on names that the language of the system cannot write, such as emoji.
            if (rar != null && end != ".rar") all.Add(new[] { rar, "x -ibck -inul -y -p- -- \"" + archive + "\" \"" + temp + "\\\\\"" });
            bool any = false, locked = false;
            foreach (var t in all.Where(t => File.Exists(t[0])))
            {
                any = true; var said = new StringBuilder();
                using (var p = new Process { StartInfo = new ProcessStartInfo(t[0], t[1]) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = temp } })
                {
                    DataReceivedEventHandler hear = (s, e) => { if (e.Data != null) lock (said) if (said.Length < 4000) said.AppendLine(e.Data); };
                    p.OutputDataReceived += hear; p.ErrorDataReceived += hear;
                    p.Start(); p.StandardInput.Close(); p.BeginOutputReadLine(); p.BeginErrorReadLine();
                    while (!p.WaitForExit(150)) if (job.Stop) { try { p.Kill(); } catch (InvalidOperationException) { } catch (Win32Exception) { } p.WaitForExit(); }
                    p.WaitForExit(); job.Check();
                    if (p.ExitCode == 0) return;
                }
                string words = said.ToString().ToLowerInvariant();
                if (words.Contains("encrypt") || words.Contains("passphrase") || words.Contains("password")) locked = true;
                else Util.Log(new IOException(Path.GetFileName(t[0]) + ": " + said.ToString().Trim()));
                Clean(temp);
            }
            if (locked) throw new Locked();
            if (!any) throw new NoTool();
            throw new InvalidDataException();
        }

        // Files from the internet carry a mark that makes Windows ask before running them. What was inside gets the same one.
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFile(string p, uint access, int share, IntPtr sec, int how, int flags, IntPtr t);
        static void Mark(string archive, string temp, Job job)
        {
            byte[] mark;
            using (var h = CreateFile(archive + ":Zone.Identifier", 0x80000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
            {
                if (h.IsInvalid) return;
                using (var f = new FileStream(h, FileAccess.Read)) { mark = new byte[Math.Min(f.Length, 4096)]; f.Read(mark, 0, mark.Length); }
            }
            foreach (string p in Directory.GetFiles(temp, "*", SearchOption.AllDirectories))
            {
                job.Check(); var at = File.GetLastWriteTime(p);
                using (var h = CreateFile(p + ":Zone.Identifier", 0x40000000, 0, IntPtr.Zero, 2, 0, IntPtr.Zero))
                    if (!h.IsInvalid) using (var f = new FileStream(h, FileAccess.Write)) f.Write(mark, 0, mark.Length);
                try { File.SetLastWriteTime(p, at); } catch (UnauthorizedAccessException) { }
            }
        }

        public static string Why(Exception e)
        {
            int n = e is IOException ? Marshal.GetHRForException(e) & 0xFFFF : 0;
            if (e is Locked) return "这个压缩包有密码，双击用解压软件打开吧";
            if (e is NoTool) return "这种格式要先装 7-Zip 或 WinRAR 才能解压";
            if (n == 112 || n == 39) return "磁盘空间不够";
            if (n == 32 || n == 33) return "有文件正被别的程序使用";
            if (e is InvalidDataException) return "压缩包坏了，或者格式不支持";
            if (e is PathTooLongException || e is DirectoryNotFoundException) return "里面的文件夹层数太多，路径太长了";
            if (e is UnauthorizedAccessException) return e.Message.StartsWith("unsafe") ? "压缩包里有不安全的路径，没有解压" : "没有权限读取文件，或者不能写到这个文件夹";
            return e.Message;
        }
    }

    public partial class PanelWindow
    {
        Zip.Job packing;

        void PackFiles(string[] files)
        {
            files = files.Where(Exists).ToArray(); string dir = Here; if (files.Length == 0 || dir == null) return;
            Packing("压缩", dir, j => new List<string> { Zip.Pack(files, dir, j) });
        }
        void UnpackFiles(string[] files)
        {
            files = files.Where(Zip.Is).ToArray(); string dir = Here; if (files.Length == 0 || dir == null) return;
            var made = new List<string>();
            Packing("解压", dir, j => { foreach (string f in files) { j.Percent = -1; made.Add(Zip.Unpack(f, j)); } return made; }, made);
        }

        // Runs beside the panel and is finished even if the program is closed meanwhile.
        void Packing(string what, string dir, Func<Zip.Job, List<string>> work, List<string> sofar = null)
        {
            if (packing != null) { FolderNote("上一个还没做完，等一下", 1800); return; }
            var job = packing = new Zip.Job();
            Action say = () => FolderNote(job.Stop ? "正在取消…" : "正在" + what + "…" + (job.Percent < 0 ? "" : " " + job.Percent + "%"), 600000, !job.Stop, () => job.Stop = true);
            var tick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) }; tick.Tick += (s, e) => say(); say(); tick.Start();
            var t = new Thread(() =>
            {
                List<string> made = sofar ?? new List<string>(); Exception bad = null;
                try { made = work(job); } catch (Exception e) { bad = e; if (!(e is OperationCanceledException || e is Zip.Locked || e is Zip.NoTool)) Util.Log(e); }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    tick.Stop(); packing = null;
                    string name = made.Count == 1 ? "「" + Short(Util.FileTitle(made[0])) + "」" : " " + made.Count + " 个";
                    Remembered(Did.Created, what + name, made.Select(p => new FileOps.Made { From = p, To = p }).ToList());
                    if (made.Count > 0 && Here != null && Same(Here, dir)) { picked.Clear(); foreach (string p in made) picked.Add(p); }
                    if (bad == null) FolderNote("已" + what + (what == "压缩" ? "成" : "到") + name, 6000, true);
                    else FolderNote((bad is OperationCanceledException ? "已取消" : "没有" + what + "成：" + Zip.Why(bad)) + (made.Count > 0 ? "（前面 " + made.Count + " 个已完成）" : ""), 6000, made.Count > 0);
                    RefreshFolder(); if (shown) FocusFolder();
                }));
            }) { IsBackground = false, Name = "zip" };
            t.Start();
        }
    }
}
