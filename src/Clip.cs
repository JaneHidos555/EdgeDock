using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace EdgeDock
{
    // The clipboard belongs to one program at a time, and clipboard tools open it the moment it changes. WPF's own
    // Clipboard class then waits on the calling thread for seconds and reports failure although the content is in.
    // So: write everything in one go, with all waiting done off the window's thread.
    public static class ClipData
    {
        const uint Text = 13, Dib = 8, Files = 15;
        [DllImport("user32.dll", SetLastError = true)] static extern bool OpenClipboard(IntPtr h);
        [DllImport("user32.dll")] static extern bool CloseClipboard();
        [DllImport("user32.dll")] static extern bool EmptyClipboard();
        [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetClipboardData(uint f, IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetClipboardData(uint f);
        [DllImport("user32.dll")] static extern bool IsClipboardFormatAvailable(uint f);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint RegisterClipboardFormat(string s);
        [DllImport("kernel32.dll")] static extern IntPtr GlobalAlloc(uint f, UIntPtr n);
        [DllImport("kernel32.dll")] static extern IntPtr GlobalLock(IntPtr h);
        [DllImport("kernel32.dll")] static extern bool GlobalUnlock(IntPtr h);
        [DllImport("kernel32.dll")] static extern IntPtr GlobalFree(IntPtr h);

        public static bool HasText { get { return IsClipboardFormatAvailable(Text); } }
        public static bool HasFiles { get { return IsClipboardFormatAvailable(Files); } }
        // Which file a copied picture came from: programs get the picture, a folder of ours gets the file under its own name.
        static uint Origin { get { return RegisterClipboardFormat("Portside.File"); } }
        public static bool HasPicture { get { return !HasText && (IsClipboardFormatAvailable(Dib) || IsClipboardFormatAvailable(RegisterClipboardFormat("PNG"))); } }
        public static bool HasOrigin { get { return IsClipboardFormatAvailable(Origin); } }

        static bool Open(IntPtr owner)
        {
            for (int n = 0; n < 60; n++) { if (OpenClipboard(owner)) return true; Thread.Sleep(25); }
            return false;
        }

        public static Task<bool> SetText(IntPtr owner, string s) { return Task.Run(() => Guard(() => Put(owner, TextData(s)))); }
        // Explorer reads from "Preferred DropEffect" whether the files were copied or cut.
        static uint Wish { get { return RegisterClipboardFormat("Preferred DropEffect"); } }
        public static Task<bool> SetFiles(IntPtr owner, string[] files, bool cut = false) { return Task.Run(() => Guard(() => Put(owner, new Dictionary<uint, byte[]> { { Files, FileData(files) }, { Wish, BitConverter.GetBytes(cut ? 2 : 5) } }))); }

        public class Taken { public string[] Files = new string[0]; public bool Cut; public uint Number; public string Origin; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern uint DragQueryFile(IntPtr drop, uint i, StringBuilder s, uint n);
        [DllImport("user32.dll")] static extern uint GetClipboardSequenceNumber();

        // Null when the clipboard could not be read.
        public static Task<Taken> GetFiles(IntPtr owner)
        {
            return Task.Run(() =>
            {
                if (!Open(owner)) return null;
                try
                {
                    var t = new Taken { Number = GetClipboardSequenceNumber() }; IntPtr h = GetClipboardData(Files), k = GetClipboardData(Origin), kp = k == IntPtr.Zero ? k : GlobalLock(k);
                    if (kp != IntPtr.Zero) { t.Origin = Marshal.PtrToStringUni(kp); GlobalUnlock(k); }
                    if (h == IntPtr.Zero) return t;
                    t.Files = new string[DragQueryFile(h, 0xFFFFFFFF, null, 0)];
                    for (uint i = 0; i < t.Files.Length; i++) { uint n = DragQueryFile(h, i, null, 0) + 1; var s = new StringBuilder((int)n); DragQueryFile(h, i, s, n); t.Files[i] = s.ToString(); }
                    IntPtr w = GetClipboardData(Wish), p = w == IntPtr.Zero ? w : GlobalLock(w);
                    if (p != IntPtr.Zero) { t.Cut = (Marshal.ReadInt32(p) & 3) == 2; GlobalUnlock(w); }
                    return t;
                }
                finally { CloseClipboard(); }
            });
        }
        // Only if nothing else was put in since.
        public static Task Clear(IntPtr owner, uint number)
        {
            return Task.Run(() => { if (!Open(owner)) return; try { if (GetClipboardSequenceNumber() == number) EmptyClipboard(); } finally { CloseClipboard(); } });
        }

        // A picture goes in as a picture, so it can be pasted into chats and documents; anything else as a file.
        public static Task<bool> SetFile(IntPtr owner, string file, bool picture)
        {
            return Task.Run(() => Guard(() =>
            {
                var d = new Dictionary<uint, byte[]>();
                if (picture)
                {
                    byte[] raw = File.ReadAllBytes(file);
                    var s = Icons.Decode(raw) as BitmapSource;
                    if (s != null)
                    {
                        if (Path.GetExtension(file).ToLowerInvariant() == ".png") d[RegisterClipboardFormat("PNG")] = raw;
                        d[Dib] = DibData(s); d[Origin] = Encoding.Unicode.GetBytes(file + "\0");
                    }
                }
                if (d.Count == 0) d[Files] = FileData(file);
                return Put(owner, d);
            }));
        }

        // Null when the clipboard could not be read, empty when there is no text in it.
        public static Task<string> GetText(IntPtr owner)
        {
            return Task.Run(() =>
            {
                if (!Open(owner)) return null;
                try
                {
                    IntPtr h = GetClipboardData(Text), p = h == IntPtr.Zero ? h : GlobalLock(h);
                    if (p == IntPtr.Zero) return ""; // there is something else in it
                    try { return Marshal.PtrToStringUni(p); } finally { GlobalUnlock(h); }
                }
                finally { CloseClipboard(); }
            });
        }

        // Password managers mark what must not be written down.
        public static Task<bool> Secret(IntPtr owner)
        {
            return Task.Run(() =>
            {
                if (IsClipboardFormatAvailable(RegisterClipboardFormat("ExcludeClipboardContentFromMonitorProcessing")) || IsClipboardFormatAvailable(RegisterClipboardFormat("Clipboard Viewer Ignore"))) return true;
                uint may = RegisterClipboardFormat("CanIncludeInClipboardHistory"); if (!IsClipboardFormatAvailable(may)) return false;
                if (!Open(owner)) return true;
                try { IntPtr h = GetClipboardData(may), p = h == IntPtr.Zero ? h : GlobalLock(h); if (p == IntPtr.Zero) return true; try { return Marshal.ReadInt32(p) == 0; } finally { GlobalUnlock(h); } }
                finally { CloseClipboard(); }
            });
        }

        // Waits until nobody holds the clipboard, so that reading it does not have to wait.
        public static Task<bool> Free(IntPtr owner)
        {
            return Task.Run(() => { if (!Open(owner)) return false; CloseClipboard(); return true; });
        }

        static bool Guard(Func<bool> f) { try { return f(); } catch (Exception e) { Util.Log(e); return false; } }

        static bool Put(IntPtr owner, Dictionary<uint, byte[]> data)
        {
            if (!Open(owner)) return false;
            try
            {
                if (!EmptyClipboard()) return false;
                bool ok = true;
                foreach (var d in data)
                {
                    IntPtr h = GlobalAlloc(2, (UIntPtr)(uint)d.Value.Length), p = h == IntPtr.Zero ? h : GlobalLock(h);
                    if (p == IntPtr.Zero) { if (h != IntPtr.Zero) GlobalFree(h); return false; }
                    Marshal.Copy(d.Value, 0, p, d.Value.Length); GlobalUnlock(h);
                    if (SetClipboardData(d.Key, h) == IntPtr.Zero) { GlobalFree(h); ok = false; } // otherwise Windows owns the memory now
                }
                return ok;
            }
            finally { CloseClipboard(); }
        }

        static Dictionary<uint, byte[]> TextData(string s)
        {
            s = s.Replace("\r\n", "\n").Replace("\r", "\n").Replace("\n", "\r\n");
            return new Dictionary<uint, byte[]> { { Text, Encoding.Unicode.GetBytes(s + "\0") } };
        }

        static byte[] FileData(params string[] files)
        {
            var m = new MemoryStream(); var w = new BinaryWriter(m);
            w.Write(20); w.Write(0); w.Write(0); w.Write(0); w.Write(1); // DROPFILES, wide characters
            w.Write(Encoding.Unicode.GetBytes(string.Join("\0", files) + "\0\0"));
            return m.ToArray();
        }

        static byte[] DibData(BitmapSource s)
        {
            var c = new FormatConvertedBitmap(s, PixelFormats.Pbgra32, null, 0);
            int w = c.PixelWidth, h = c.PixelHeight, row = (w * 3 + 3) / 4 * 4;
            var px = new byte[w * 4 * h]; c.CopyPixels(px, w * 4, 0);
            var o = new byte[40 + row * h];
            var head = new BinaryWriter(new MemoryStream(o));
            head.Write(40); head.Write(w); head.Write(h); head.Write((short)1); head.Write((short)24); head.Write(0); head.Write(row * h);
            for (int y = 0; y < h; y++)
            {
                int a = y * w * 4, b = 40 + (h - 1 - y) * row;
                for (int x = 0; x < w; x++, a += 4, b += 3)
                {
                    int rest = 255 - px[a + 3]; // see-through parts become white
                    o[b] = (byte)Math.Min(255, px[a] + rest); o[b + 1] = (byte)Math.Min(255, px[a + 1] + rest); o[b + 2] = (byte)Math.Min(255, px[a + 2] + rest);
                }
            }
            return o;
        }
    }
}
