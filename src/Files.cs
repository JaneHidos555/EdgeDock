using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace EdgeDock
{
    // Dragging things onto a window's row: resting there brings the window to the front,
    // letting go on a folder puts the files into it.
    public partial class PanelWindow
    {
        class Target { public Row Row; public Border View; public string Folder; }

        DispatcherTimer springTimer; string springKey; Action springOpen; DateTime springSince, springLeft = DateTime.MaxValue;
        Border targetView; Brush targetWas;

        void Spring(string key, Action open)
        {
            var now = DateTime.UtcNow;
            // The icons may be drawn anew underneath, which looks like leaving: only who stays away for a moment has left.
            if (key == null) { if (springKey != null && springLeft == DateTime.MaxValue) springLeft = now; if (springTimer != null) springTimer.Stop(); return; }
            bool back = springLeft != DateTime.MaxValue, gone = back && (now - springLeft).TotalMilliseconds > 300; springLeft = DateTime.MaxValue;
            // Whoever drags over it asks again and again: the time is also looked at here, since a timer has to wait while there is much to draw.
            if (key == springKey && !gone)
            {
                if (springOpen == null) return; springOpen = open;
                if ((now - springSince).TotalMilliseconds >= 600) { springTimer.Stop(); springOpen = null; Dispatcher.BeginInvoke(open, DispatcherPriority.Send); }
                else if (back) springTimer.Start();
                return;
            }
            springKey = key; springOpen = open; springSince = now;
            if (springTimer == null)
            {
                springTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(650) };
                springTimer.Tick += (s, e) => { springTimer.Stop(); var o = springOpen; springOpen = null; if (o != null) o(); };
            }
            springTimer.Stop();
            if (open != null) springTimer.Start();
        }

        void Mark(Border b)
        {
            if (b == targetView) return;
            if (targetView != null) { targetView.Background = targetWas; }
            targetView = b;
            if (b == null) return;
            targetWas = b.Background; b.Background = Theme.Active;
        }
        void EndDragOver() { Spring(null, null); Mark(null); dropLine.Visibility = Visibility.Collapsed; }

        bool Foreign { get { return !(dragItem is RowDrag) && !(dragItem is SecDrag); } }

        Target FindTarget(DragEventArgs e)
        {
            double y = e.GetPosition(sections).Y;
            foreach (var b in Column(e.GetPosition(sections).X).OfType<Border>())
            {
                var p = b.Tag as Place;
                if (p == null || p.Index < 0 || p.Index >= p.Sec.Rows.Count) continue;
                double at = y - b.TranslatePoint(new Point(), sections).Y;
                if (at < 0 || at >= b.ActualHeight) continue;
                var t = new Target { Row = p.Sec.Rows[p.Index], View = (Border)b.Child };
                // In a group of one's own the edges of a row still mean "place it here".
                bool middle = p.Sec.Own == null || (at > b.ActualHeight * 0.25 && at < b.ActualHeight * 0.75);
                if (middle && e.Data.GetDataPresent(DataFormats.FileDrop)) t.Folder = FolderOf(t.Row);
                return t;
            }
            return null;
        }

        // True when the drag is dealt with here.
        bool DragOverRow(DragEventArgs e)
        {
            var t = Foreign ? FindTarget(e) : null;
            if (t == null) { Spring(null, null); Mark(null); return false; }
            var r = t.Row;
            bool opens = r.Window != IntPtr.Zero || r.Close != null || r.Key.StartsWith("chat:");
            Spring(r.Key, opens ? r.Open : null);
            if (t.Folder == null) { Mark(null); return false; }
            Mark(t.View); dropLine.Visibility = Visibility.Collapsed;
            e.Effects = FolderEffect(e, t.Folder);
            return true;
        }

        bool DropOnRow(DragEventArgs e)
        {
            var t = Foreign ? FindTarget(e) : null;
            EndDragOver();
            if (t == null || t.Folder == null) return false;
            var what = FolderEffect(e, t.Folder);
            var files = e.Data.GetData(DataFormats.FileDrop) as string[];
            // Reporting "moved" would let the source delete its files, even those the user chose to skip.
            e.Effects = what == DragDropEffects.Copy ? DragDropEffects.Copy : DragDropEffects.None;
            if (files != null && what != DragDropEffects.None) FileJob(files, t.Folder, what == DragDropEffects.Move);
            return true;
        }

        // As in Explorer: move within a drive, copy to another one; Ctrl copies, Shift moves.
        static DragDropEffects FolderEffect(DragEventArgs e, string folder)
        {
            var files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files == null || files.Length == 0) return DragDropEffects.None;
            return Decide(files, folder, e.AllowedEffects, (e.KeyStates & DragDropKeyStates.ControlKey) != 0, (e.KeyStates & DragDropKeyStates.ShiftKey) != 0);
        }
        static DragDropEffects Decide(string[] files, string folder, DragDropEffects allowed, bool ctrl, bool shift)
        {
            bool copy = (allowed & DragDropEffects.Copy) != 0, move = (allowed & DragDropEffects.Move) != 0;
            // Files kept by a chat program must stay where they are, or its history loses them. The same goes for temporary ones.
            string temp = Path.GetTempPath();
            bool kept = files.Any(f => f.IndexOf("\\xwechat_files\\", StringComparison.OrdinalIgnoreCase) >= 0 || f.IndexOf("\\WeChat Files\\", StringComparison.OrdinalIgnoreCase) >= 0
                || f.IndexOf("\\Tencent Files\\", StringComparison.OrdinalIgnoreCase) >= 0 || f.StartsWith(temp, StringComparison.OrdinalIgnoreCase));
            bool same = files.All(f => string.Equals(Path.GetPathRoot(f), Path.GetPathRoot(folder), StringComparison.OrdinalIgnoreCase));
            bool wantMove = !ctrl && (shift || (same && !kept));
            if (wantMove && move)
                return files.All(f => string.Equals(Path.GetDirectoryName(f), folder.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) ? DragDropEffects.None : DragDropEffects.Move; // it is there already
            return copy ? DragDropEffects.Copy : DragDropEffects.None;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct FILEOP { public IntPtr h; public int what; public string from, to; public ushort flags; public bool aborted; public IntPtr map; public string title; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHFileOperation(ref FILEOP o);

        // Into the recycle bin, without asking again.
        static void Recycle(string path) { var o = new FILEOP { what = 3, from = path + "\0\0", flags = 0x54 }; int r = SHFileOperation(ref o); if (r != 0) Util.Log(new IOException("SHFileOperation " + r)); }

        // Done by Windows itself: it asks before replacing anything, shows progress and can undo with Ctrl+Z.
        // now: not before it is done, for files that will not be there much longer.
        static void FileJob(string[] files, string folder, bool move, Action<bool> done = null, bool now = false)
        {
            ThreadStart job = () =>
            {
                var o = new FILEOP { what = move ? 1 : 2, from = string.Join("\0", files) + "\0\0", to = folder + "\0\0", flags = 0x40 };
                // Copying into the same folder makes "name - copy" instead of failing.
                if (!move && files.Any(f => string.Equals(Path.GetDirectoryName(f), folder.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))) o.flags |= 8;
                int r = SHFileOperation(ref o);
                if (r != 0 && !o.aborted) Util.Log(new IOException("SHFileOperation " + r));
                if (done != null) done(r == 0 && !o.aborted);
            };
            if (now) { job(); return; }
            var t = new Thread(job) { IsBackground = false };
            t.SetApartmentState(ApartmentState.STA); t.Start();
        }

        // ---------- which folder does an Explorer window show? ----------

        class Shown { public string Path; public DateTime At; public string Title; }
        readonly Dictionary<IntPtr, Shown> folders = new Dictionary<IntPtr, Shown>();

        string FolderOf(Row r)
        {
            if (r.Key.StartsWith("file:")) { string f = r.Key.Substring(5); return Directory.Exists(f) ? f : null; }
            if (r.Window == IntPtr.Zero || !r.Key.StartsWith("win:explorer|")) return null;
            Shown s; IntPtr h = r.Window; string title = Native.Title(h);
            if (folders.TryGetValue(h, out s) && s.Title == title && (DateTime.Now - s.At).TotalSeconds < 4) return s.Path;
            if (s == null || s.Title != title) folders[h] = s = new Shown { Title = title };
            s.At = DateTime.Now;
            // Asked on another thread, because Explorer itself may be busy with this very drag.
            var ask = s;
            var t = new Thread(() => { try { ask.Path = Ask(h, title); } catch (Exception e) { Util.Log(e); } }) { IsBackground = true };
            t.SetApartmentState(ApartmentState.STA); t.Start();
            return s.Path;
        }

        static string Ask(IntPtr h, string title)
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
            var found = new List<KeyValuePair<string, string>>();
            foreach (dynamic w in shell.Windows())
                try { if (w != null && (long)w.HWND == h.ToInt64()) found.Add(new KeyValuePair<string, string>((string)w.LocationName, (string)w.Document.Folder.Self.Path)); }
                catch (Exception) { } // a window that is just closing, or not a folder
            // Several tabs share one window; its title names the one in front. When in doubt, no folder.
            if (found.Count > 1) found = found.Where(f => title.StartsWith(f.Key, StringComparison.CurrentCultureIgnoreCase)).ToList();
            var paths = found.Select(f => f.Value).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            return paths.Count == 1 && Directory.Exists(paths[0]) ? paths[0] : null;
        }
    }
}
