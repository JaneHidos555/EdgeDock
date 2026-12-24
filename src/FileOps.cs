using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;

namespace EdgeDock
{
    // Copying, moving, renaming and deleting, done by Windows itself: it asks before replacing anything and shows progress.
    // It also tells what became of every file, which is what undoing needs.
    public static class FileOps
    {
        public enum Kind { Copy, Move, Delete }
        public class Step { public Kind What; public string From, Folder, Name; }          // Name: null keeps the old one
        public class Made { public string From, To; }
        public class Result { public bool Ok; public List<Made> All = new List<Made>(); public bool Mixed; } // Mixed: something went into what was there before

        public static void Run(List<Step> steps, IntPtr owner, bool now, Action<Result> done)
        {
            ThreadStart job = () =>
            {
                var r = new Result();
                try { r = Work(steps, owner); } catch (Exception e) { Util.Log(e); }
                done(r);
            };
            if (now) { job(); return; }
            var t = new Thread(job) { IsBackground = false }; // is finished even if the program is closed meanwhile
            t.SetApartmentState(ApartmentState.STA); t.Start();
        }

        static Result Work(List<Step> steps, IntPtr owner)
        {
            var r = new Result(); var op = (IFileOperation)new FileOperation();
            try
            {
                bool gone = steps.All(s => s.What == Kind.Delete);
                uint flags = 0x40 | 0x200;                   // can be undone, no question before making a folder
                if (gone) flags |= 0x10 | 0x4000;            // into the recycle bin without asking, but a warning where there is none
#if !WIN7
                flags |= gone ? 0x80000u : 0;
#endif
                // Copying into the same folder makes "name - copy" instead of failing.
                if (steps.Any(s => s.What == Kind.Copy && s.Name == null && Same(Path.GetDirectoryName(s.From.TrimEnd('\\')), s.Folder))) flags |= 8;
                op.SetOperationFlags(flags);
                if (owner != IntPtr.Zero) op.SetOwnerWindow(owner);
                var had = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var s in steps.Where(s => s.What != Kind.Delete)) { string to = Path.Combine(s.Folder, s.Name ?? Util.FileTitle(s.From)); if (!(s.What == Kind.Move && Same(to, s.From)) && (File.Exists(to) || Directory.Exists(to))) had.Add(to); }
                var sink = new Sink { Out = r, Wanted = new HashSet<string>(steps.Select(s => s.From.TrimEnd('\\')), StringComparer.OrdinalIgnoreCase), Had = had };
                uint cookie; op.Advise(sink, out cookie);
                int n = 0;
                foreach (var s in steps)
                {
                    var item = Item(s.From); if (item == null) continue;
                    if (s.What == Kind.Delete) op.DeleteItem(item, null);
                    else
                    {
                        var into = Item(s.Folder); if (into == null) continue;
                        if (s.What == Kind.Copy) op.CopyItem(item, into, s.Name, null);
                        else if (s.Name != null && Same(Path.GetDirectoryName(s.From.TrimEnd('\\')), s.Folder)) op.RenameItem(item, s.Name, null);
                        else op.MoveItem(item, into, s.Name, null);
                    }
                    n++;
                }
                if (n == 0) return r;
                int hr = op.PerformOperations(); bool stopped; op.GetAnyOperationsAborted(out stopped);
                r.Ok = hr >= 0 && !stopped && n == steps.Count && !sink.Failed;
                op.Unadvise(cookie);
            }
            finally { Marshal.ReleaseComObject(op); }
            return r;
        }

        static bool Same(string a, string b) { return a != null && b != null && string.Equals(a.TrimEnd('\\'), b.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase); }
        static IShellItem Item(string path) { IShellItem i; var g = typeof(IShellItem).GUID; return SHCreateItemFromParsingName(path, IntPtr.Zero, ref g, out i) == 0 ? i : null; }
        static string PathOf(IShellItem i)
        {
            if (i == null) return null;
            IntPtr p; if (i.GetDisplayName(0x80058000, out p) != 0) return null;
            try { return Marshal.PtrToStringUni(p); } finally { Marshal.FreeCoTaskMem(p); }
        }

        // The recycle bin keeps a small note beside each file. When the file has been taken out, the note has to go as well.
        public static void Tidy(string bin)
        {
            string name = Path.GetFileName(bin);
            if (!name.StartsWith("$R") || bin.IndexOf("\\$Recycle.Bin\\", StringComparison.OrdinalIgnoreCase) < 0 || File.Exists(bin) || Directory.Exists(bin)) return;
            try { File.Delete(Path.Combine(Path.GetDirectoryName(bin), "$I" + name.Substring(2))); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
        class Sink : IFileOperationProgressSink
        {
            public Result Out; public HashSet<string> Wanted, Had; public bool Failed;
            void Note(IShellItem item, int hr, IShellItem made)
            {
                try
                {
                    string from = PathOf(item);
                    if (hr < 0) { Failed = true; return; }
                    if (from == null || !Wanted.Contains(from.TrimEnd('\\'))) return; // what lies inside a folder goes with it
                    string to = PathOf(made);
                    if (to == null || Had.Contains(to)) { Out.Mixed = true; return; }
                    Out.All.Add(new Made { From = from, To = to });
                }
                catch (Exception e) { Util.Log(e); }
            }
            public int StartOperations() { return 0; }
            public int FinishOperations(int hr) { return 0; }
            public int PreRenameItem(uint f, IShellItem i, string n) { return 0; }
            public int PostRenameItem(uint f, IShellItem i, string n, int hr, IShellItem made) { Note(i, hr, made); return 0; }
            public int PreMoveItem(uint f, IShellItem i, IShellItem to, string n) { return 0; }
            public int PostMoveItem(uint f, IShellItem i, IShellItem to, string n, int hr, IShellItem made) { Note(i, hr, made); return 0; }
            public int PreCopyItem(uint f, IShellItem i, IShellItem to, string n) { return 0; }
            public int PostCopyItem(uint f, IShellItem i, IShellItem to, string n, int hr, IShellItem made) { Note(i, hr, made); return 0; }
            public int PreDeleteItem(uint f, IShellItem i) { return 0; }
            public int PostDeleteItem(uint f, IShellItem i, int hr, IShellItem made) { Note(i, hr, made); return 0; }
            public int PreNewItem(uint f, IShellItem to, string n) { return 0; }
            public int PostNewItem(uint f, IShellItem to, string n, string t, uint a, int hr, IShellItem made) { return 0; }
            public int UpdateProgress(uint total, uint now) { return 0; }
            public int ResetTimer() { return 0; }
            public int PauseTimer() { return 0; }
            public int ResumeTimer() { return 0; }
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHCreateItemFromParsingName(string p, IntPtr b, ref Guid g, out IShellItem i);

        [ComImport, Guid("3ad05575-8857-4850-9277-11b85bdb8e09")] class FileOperation { }

        [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItem
        {
            [PreserveSig] int BindToHandler(IntPtr b, ref Guid h, ref Guid g, out IntPtr o);
            [PreserveSig] int GetParent(out IShellItem p);
            [PreserveSig] int GetDisplayName(uint kind, out IntPtr name);
            [PreserveSig] int GetAttributes(uint mask, out uint a);
            [PreserveSig] int Compare(IShellItem o, uint hint, out int order);
        }

        [ComImport, Guid("947aab5f-0a5c-4c13-b4d6-4bf7836fc9f8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFileOperation
        {
            void Advise(IFileOperationProgressSink s, out uint cookie);
            void Unadvise(uint cookie);
            void SetOperationFlags(uint f);
            void SetProgressMessage([MarshalAs(UnmanagedType.LPWStr)] string m);
            void SetProgressDialog(IntPtr d);
            void SetProperties(IntPtr p);
            void SetOwnerWindow(IntPtr h);
            void ApplyPropertiesToItem(IShellItem i);
            void ApplyPropertiesToItems(IntPtr l);
            void RenameItem(IShellItem i, [MarshalAs(UnmanagedType.LPWStr)] string name, IFileOperationProgressSink s);
            void RenameItems(IntPtr l, [MarshalAs(UnmanagedType.LPWStr)] string name);
            void MoveItem(IShellItem i, IShellItem to, [MarshalAs(UnmanagedType.LPWStr)] string name, IFileOperationProgressSink s);
            void MoveItems(IntPtr l, IShellItem to);
            void CopyItem(IShellItem i, IShellItem to, [MarshalAs(UnmanagedType.LPWStr)] string name, IFileOperationProgressSink s);
            void CopyItems(IntPtr l, IShellItem to);
            void DeleteItem(IShellItem i, IFileOperationProgressSink s);
            void DeleteItems(IntPtr l);
            void NewItem(IShellItem to, uint attributes, [MarshalAs(UnmanagedType.LPWStr)] string name, [MarshalAs(UnmanagedType.LPWStr)] string template, IFileOperationProgressSink s);
            [PreserveSig] int PerformOperations();
            void GetAnyOperationsAborted([MarshalAs(UnmanagedType.Bool)] out bool stopped);
        }

        [ComImport, Guid("04b0f1a7-9490-44bc-96e1-4296a31252e2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFileOperationProgressSink
        {
            [PreserveSig] int StartOperations();
            [PreserveSig] int FinishOperations(int hr);
            [PreserveSig] int PreRenameItem(uint f, IShellItem i, [MarshalAs(UnmanagedType.LPWStr)] string n);
            [PreserveSig] int PostRenameItem(uint f, IShellItem i, [MarshalAs(UnmanagedType.LPWStr)] string n, int hr, IShellItem made);
            [PreserveSig] int PreMoveItem(uint f, IShellItem i, IShellItem to, [MarshalAs(UnmanagedType.LPWStr)] string n);
            [PreserveSig] int PostMoveItem(uint f, IShellItem i, IShellItem to, [MarshalAs(UnmanagedType.LPWStr)] string n, int hr, IShellItem made);
            [PreserveSig] int PreCopyItem(uint f, IShellItem i, IShellItem to, [MarshalAs(UnmanagedType.LPWStr)] string n);
            [PreserveSig] int PostCopyItem(uint f, IShellItem i, IShellItem to, [MarshalAs(UnmanagedType.LPWStr)] string n, int hr, IShellItem made);
            [PreserveSig] int PreDeleteItem(uint f, IShellItem i);
            [PreserveSig] int PostDeleteItem(uint f, IShellItem i, int hr, IShellItem made);
            [PreserveSig] int PreNewItem(uint f, IShellItem to, [MarshalAs(UnmanagedType.LPWStr)] string n);
            [PreserveSig] int PostNewItem(uint f, IShellItem to, [MarshalAs(UnmanagedType.LPWStr)] string n, [MarshalAs(UnmanagedType.LPWStr)] string t, uint a, int hr, IShellItem made);
            [PreserveSig] int UpdateProgress(uint total, uint now);
            [PreserveSig] int ResetTimer();
            [PreserveSig] int PauseTimer();
            [PreserveSig] int ResumeTimer();
        }
    }

    // What the folder page can do with files, and taking it back.
    public partial class PanelWindow
    {
        enum Did { Copied, Moved, Renamed, Deleted, Created }
        class Undoing { public Did What; public string Label; public List<FileOps.Made> All; }
        readonly List<Undoing> undos = new List<Undoing>(); bool undoing;

        void Remembered(Did what, string label, List<FileOps.Made> all)
        {
            if (all.Count == 0) return;
            undos.Add(new Undoing { What = what, Label = label, All = all });
            if (undos.Count > 30) undos.RemoveAt(0);
        }

        // What was copied or made goes to the recycle bin; what was moved, renamed or deleted goes back to where it was.
        // Nothing is ever replaced by this.
        void Undo()
        {
            if (undoing) return;
            if (undos.Count == 0) { FolderNote("没有可以撤销的操作", 1800); return; }
            var u = undos[undos.Count - 1]; undos.RemoveAt(undos.Count - 1); undoing = true;
            var steps = new List<FileOps.Step>(); bool made = u.What == Did.Copied || u.What == Did.Created;
            foreach (var x in u.All)
            {
                if (!Exists(x.To)) continue;
                string home = Path.GetDirectoryName(x.From.TrimEnd('\\'));
                if (made) steps.Add(new FileOps.Step { What = FileOps.Kind.Delete, From = x.To });
                else if (Directory.Exists(home) && (!Exists(x.From) || Same(x.From, x.To))) steps.Add(new FileOps.Step { What = FileOps.Kind.Move, From = x.To, Folder = home, Name = Path.GetFileName(x.From.TrimEnd('\\')) });
            }
            if (steps.Count == 0) { undoing = false; FolderNote("撤销不了：文件已经不在，或者原来的位置有同名的", 2800); return; }
            bool all = steps.Count == u.All.Count;
            Work(steps, false, r =>
            {
                undoing = false;
                foreach (var s in steps) if (u.What == Did.Deleted) FileOps.Tidy(s.From);
                if (u.What == Did.Renamed) foreach (var x in r.All) Followed(x.From, x.To);
                FolderNote(r.Ok && all ? "已撤销：" + u.Label : "只撤销了一部分：" + u.Label, 2400);
                if (!made) { picked.Clear(); foreach (var x in r.All) picked.Add(x.To); }
                RefreshFolder();
            });
        }

        void Work(List<FileOps.Step> steps, bool now, Action<FileOps.Result> done)
        {
            Held(() => FileOps.Run(steps, IntPtr.Zero, now, r => Dispatcher.BeginInvoke(new Action(() => done(r)))));
        }

        void DeleteFiles(string[] files)
        {
            files = files.Where(Exists).ToArray(); if (files.Length == 0 || Here == null) return;
            string what = files.Length == 1 ? "「" + Short(Util.FileTitle(files[0])) + "」" : " " + files.Length + " 个";
            FolderNote("正在删除" + what + "…", 600000);
            Work(files.Select(f => new FileOps.Step { What = FileOps.Kind.Delete, From = f }).ToList(), false, r =>
            {
                Remembered(Did.Deleted, "删除" + what, r.All); picked.Clear();
                FolderNote(r.Ok ? "已删除" + what + (r.All.Count > 0 ? "，在回收站里" : "") : "没有全部删除，可能有程序正在用它", r.All.Count > 0 ? 6000 : 2800, r.All.Count > 0);
                RefreshFolder(); FocusFolder();
            });
        }
        static string Short(string s) { return s.Length > 18 ? s.Substring(0, 17) + "…" : s; }

        void RenameFile(string p)
        {
            if (!Exists(p)) { FolderNote("它已经不在了", 1800); return; }
            string old = Util.FileTitle(p), folder = Path.GetDirectoryName(p.TrimEnd('\\')), name = null;
            string end = Path.GetExtension(p).ToLowerInvariant(); bool hidden = !Directory.Exists(p) && (end == ".lnk" || end == ".url"); // Explorer does not show these endings either
            string shown = hidden ? Path.GetFileNameWithoutExtension(p) : old;
            Held(() =>
            {
                var r = Ui.Ask("重命名", new[] { "新的名字" }, new[] { shown }, Directory.Exists(p) || hidden ? shown.Length : Path.GetFileNameWithoutExtension(p).Length);
                name = r == null ? null : r[0].TrimEnd('.', ' ');
                if (name == null) return;
                if (hidden && name.Length > 0) name += Path.GetExtension(p);
                if (name != old && !Usable(name, folder, old)) name = null;
            });
            if (name == null || name == old) { FocusFolder(); return; }
            Work(new List<FileOps.Step> { new FileOps.Step { What = FileOps.Kind.Move, From = p, Folder = folder, Name = name } }, false, r =>
            {
                Remembered(Did.Renamed, "重命名「" + Short(old) + "」", r.All);
                if (r.All.Count > 0) { Followed(p, r.All[0].To); picked.Clear(); picked.Add(r.All[0].To); }
                FolderNote(r.All.Count > 0 ? "已重命名" : "没有改成，可能有程序正在用它", r.All.Count > 0 ? 6000 : 2800, r.All.Count > 0);
                RefreshFolder(); FocusFolder();
            });
        }

        static bool Usable(string name, string folder, string old)
        {
            if (name.Length == 0) { Ui.Say("名字不能是空的。"); return false; }
            if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) { Ui.Say("名字里不能有这些符号：\\ / : * ? \" < > |"); return false; }
            if (Exists(Path.Combine(folder, name)) && !string.Equals(name, old, StringComparison.OrdinalIgnoreCase)) { Ui.Say("这里已经有「" + name + "」了，换个名字吧。"); return false; }
            return true;
        }

        // The shelf keeps pointing at a file whose name has been changed here.
        void Followed(string from, string to)
        {
            Func<string, string> now = x => x == null ? null : Same(x, from) ? to : x.StartsWith(from.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase) ? to.TrimEnd('\\') + x.Substring(from.TrimEnd('\\').Length) : x;
            bool any = false;
            foreach (var s in Store.C.Shelf)
            {
                if (s.Path != null && now(s.Path) != s.Path) { s.Path = now(s.Path); any = true; }
                if (s.Items != null) for (int i = 0; i < s.Items.Count; i++) if (now(s.Items[i]) != s.Items[i]) { s.Items[i] = now(s.Items[i]); any = true; }
            }
            if (tabs != null) foreach (var t in tabs) if (t.Dir != null && now(t.Dir) != t.Dir) t.Dir = now(t.Dir);
            if (any) { Store.Save(); RebuildRail(); }
        }

        void NewThing(bool folder)
        {
            string dir = Here; if (dir == null) return;
            string stem = folder ? "新建文件夹" : "新建文本文档", end = folder ? "" : ".txt", name = stem + end;
            for (int n = 2; Exists(Path.Combine(dir, name)); n++) name = stem + " (" + n + ")" + end;
            string to = null;
            Held(() =>
            {
                var r = Ui.Ask(folder ? "新建文件夹" : "新建文本文档", new[] { "名字" }, new[] { name }, name.Length - end.Length);
                string own = r == null ? null : r[0].TrimEnd('.', ' ');
                if (own == null || !Usable(own, dir, null)) return;
                if (!folder && Path.GetExtension(own).Length == 0) own += ".txt";
                to = Path.Combine(dir, own);
                try { if (folder) Directory.CreateDirectory(to); else using (new FileStream(to, FileMode.CreateNew)) { } }
                catch (Exception e) { to = null; Ui.Say("没有建成：" + e.Message); }
            });
            if (to != null)
            {
                Remembered(Did.Created, "新建「" + Short(Util.FileTitle(to)) + "」", new List<FileOps.Made> { new FileOps.Made { From = to, To = to } });
                picked.Clear(); picked.Add(to); FolderNote("已新建", 6000, true); RefreshFolder();
            }
            FocusFolder();
        }

        // ---------- order ----------

        static readonly string[] SortNames = { "修改时间", "名称", "大小", "类型" };
        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] static extern int StrCmpLogicalW(string a, string b); // 2 before 10
        static IEnumerable<FileSystemInfo> Sorted(IEnumerable<FileSystemInfo> all)
        {
            int how = Store.C.FolderSort;
            if (how <= 0 || how >= SortNames.Length) return all.OrderByDescending(f => f.LastWriteTime);
            var byName = Comparer<string>.Create((a, b) => StrCmpLogicalW(a, b)); var first = all.OrderBy(f => f is DirectoryInfo ? 0 : 1);
            if (how == 2) first = first.ThenByDescending(f => f is FileInfo ? ((FileInfo)f).Length : 0);
            if (how == 3) first = first.ThenBy(f => f is FileInfo ? f.Extension : "", StringComparer.OrdinalIgnoreCase);
            return first.ThenBy(f => f.Name, byName);
        }
        MenuItem SortMenu()
        {
            var m = Ui.Item("排序方式", null);
            for (int i = 0; i < SortNames.Length; i++) { int n = i; m.Items.Add(Ui.Item(SortNames[i], () => { Store.C.FolderSort = n; Store.Save(); flyScroll = null; ShowFlyout(flyItem); }, Store.C.FolderSort == n)); }
            return m;
        }

        // ---------- the rest of what Explorer is opened for ----------

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SHELLEX { public int size; public uint mask; public IntPtr h; public string verb, file, args, dir; public int show; public IntPtr app, idl; public string cls; public IntPtr key; public uint hot; public IntPtr icon, process; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool ShellExecuteEx(ref SHELLEX x);
        void Verb(string p, string verb)
        {
            if (!pinned) HidePanel(); // the panel would cover the window that comes
            var x = new SHELLEX { mask = 0xC, verb = verb, file = p, show = 1 }; x.size = Marshal.SizeOf(x);
            if (!ShellExecuteEx(ref x)) Util.Log(new IOException(verb + " " + Marshal.GetLastWin32Error()));
        }
        async void CopyPath(string[] files)
        {
            bool ok = await ClipData.SetText(hwnd, string.Join("\r\n", files));
            FolderNote(ok ? "已复制路径" : "剪贴板被占用，再试一次", 1800);
        }
    }
}
