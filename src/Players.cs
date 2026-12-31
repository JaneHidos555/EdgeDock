using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace EdgeDock
{
    // Many players, above all older and portable ones, do not tell Windows what they play. But they write the song into the title of their
    // window, also while that is hidden beside the clock, and whether it plays can be heard.
    public static class Players
    {
        enum Way { Song, Artist, File } // which comes first; File: a film or a file, the whole title is its name
        static readonly Dictionary<string, Way> Known = new Dictionary<string, Way>(StringComparer.OrdinalIgnoreCase)
        {
            { "cloudmusic", Way.Song }, { "qqmusic", Way.Song }, { "kwmusic", Way.Song }, { "lx-music-desktop", Way.Song }, { "sodamusic", Way.Song }, { "migumusic", Way.Song }, { "musicbee", Way.Song }, { "yesplaymusic", Way.Song }, { "listen1", Way.Song }, { "musicplayer2", Way.Song }, { "dopamine", Way.Song }, { "applemusic", Way.Song }, { "itunes", Way.Song },
            { "kugou", Way.Artist }, { "spotify", Way.Artist }, { "foobar2000", Way.Artist }, { "aimp", Way.Artist }, { "winamp", Way.Artist }, { "ttplayer", Way.Artist }, { "tidal", Way.Artist }, { "deezer", Way.Artist },
            { "vlc", Way.File }, { "potplayer", Way.File }, { "potplayer64", Way.File }, { "potplayermini", Way.File }, { "potplayermini64", Way.File }, { "mpc-hc", Way.File }, { "mpc-hc64", Way.File }, { "mpc-be", Way.File }, { "mpc-be64", Way.File }, { "mpv", Way.File }, { "qqplayer", Way.File }, { "kmplayer", Way.File }, { "kmplayer64", Way.File }, { "splayer", Way.File }
        };
        static readonly Regex Own = new Regex(@"(\s*-\s*(酷狗音乐|酷我音乐|QQ音乐|网易云音乐|咪咕音乐|汽水音乐|千千静听|千千音乐|洛雪音乐.*|LX Music.*|AIMP|MusicBee|Winamp|VLC media player|VLC 媒体播放器|PotPlayer.*|mpv|MPC-HC.*|MPC-BE.*|KMPlayer.*|QQ影音|影音先锋|Spotify.*|iTunes|Apple Music|TIDAL|Deezer|MusicPlayer2)|\s*\[foobar2000.*\])\s*$", RegexOptions.IgnoreCase);
        // What stands there while nothing is open.
        static readonly Regex Idle = new Regex(@"^(酷狗音乐|酷我音乐|QQ音乐|网易云音乐|咪咕音乐|汽水音乐|千千静听|桌面歌词|VLC.*|PotPlayer.*|MPC-HC.*|MPC-BE.*|Media Player Classic.*|KMPlayer.*|QQ影音|mpv|No file.*|Default IME|MSCTFIME UI|GDI\+ Window.*|.*播放列表|Playlist|Equalizer|主窗口|MainWindow|CiceroUIWndFrame|Hidden Window|DDE Server Window|.*\.exe|Spotify.*|foobar2000.*|AIMP.*|Winamp.*)$", RegexOptions.IgnoreCase);

        delegate bool Each(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] static extern bool EnumWindows(Each f, IntPtr l);
        [DllImport("user32.dll")] static extern int GetWindowTextLength(IntPtr h);
        [DllImport("user32.dll")] static extern bool SendNotifyMessage(IntPtr h, int m, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern void keybd_event(byte k, byte s, int f, IntPtr e);
        static Dictionary<uint, string> paths = new Dictionary<uint, string>(); static readonly Dictionary<string, DateTime> heard = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

        static bool WayOf(string stem, out Way way) { if (Known.TryGetValue(stem, out way)) return true; way = Way.Song; return stem.IndexOf("music", StringComparison.OrdinalIgnoreCase) >= 0; }

        internal static bool Parse(string stem, string title, out string song, out string by)
        {
            song = by = null; Way way; if (!WayOf(stem, out way) || string.IsNullOrWhiteSpace(title) || Idle.IsMatch(title.Trim())) return false;
            string t = Own.Replace(title.Trim(), "").Trim(); if (t.Length == 0 || Idle.IsMatch(t)) return false;
            if (way == Way.File) { song = t; return Visible(t); }
            int at = t.IndexOf(" - ", StringComparison.Ordinal), wide = 3; if (at <= 0 && stem.Equals("kwmusic", StringComparison.OrdinalIgnoreCase)) { at = t.LastIndexOf('-'); wide = 1; }
            if (at <= 0 || at + wide >= t.Length) return false; // the name of the program, or some window of its own
            string a = t.Substring(0, at).Trim(), b = t.Substring(at + wide).Trim(); if (a.Length == 0 || b.Length == 0) return false;
            song = way == Way.Song ? a : b; by = way == Way.Song ? b : a; return true;
        }
        static bool Visible(string t) { return t.Length > 1; }

        public class Found { public NowPlaying Song; public IntPtr Window; public string Stem; }

        // The one that can be heard, or the one shown so far, or any.
        public static Found Look(string before)
        {
            var all = new List<Found>(); var now = new Dictionary<uint, string>();
            EnumWindows((h, l) =>
            {
                if (GetWindowTextLength(h) == 0) return true;
                uint pid; Native.GetWindowThreadProcessId(h, out pid); string exe;
                if (!now.TryGetValue(pid, out exe)) { if (!paths.TryGetValue(pid, out exe)) exe = Named.PathOf(pid) ?? ""; now[pid] = exe; }
                if (exe.Length == 0) return true; string stem = Path.GetFileNameWithoutExtension(exe); Way way; if (!WayOf(stem, out way)) return true;
                if (way == Way.File && !Native.IsWindowVisible(h)) return true; // those have many small windows that are never seen
                string song, by; if (!Parse(stem, Native.Title(h), out song, out by)) return true;
                if (!all.Any(x => x.Stem == stem)) all.Add(new Found { Window = h, Stem = stem, Song = new NowPlaying { Title = song, Artist = by, Exe = exe } });
                return true;
            }, IntPtr.Zero);
            paths = now; if (all.Count == 0) return null;
            var at = DateTime.UtcNow; HashSet<string> loud; try { loud = Sound.Heard(); } catch (Exception e) { Util.Log(e); loud = new HashSet<string>(); }
            lock (heard) foreach (var x in all) { if (loud.Contains(x.Stem)) heard[x.Stem] = at; DateTime q; x.Song.Playing = heard.TryGetValue(x.Stem, out q) && (at - q).TotalSeconds < 2.2; } // quiet passages are part of it
            return all.OrderByDescending(x => x.Song.Playing).ThenByDescending(x => x.Stem == before).First();
        }
        internal static void Hush(string stem) { lock (heard) heard.Remove(stem); }

        // 0 play or pause, 1 next, 2 the one before. The keys of the keyboard are what all of them listen to, whatever window is in front.
        internal static Action<int> Key = n => { byte k = (byte)(n == 0 ? 0xB3 : n == 1 ? 0xB0 : 0xB1); keybd_event(k, 0, 1, IntPtr.Zero); keybd_event(k, 0, 3, IntPtr.Zero); };
        internal static Action<IntPtr, int> Ask = (h, n) => SendNotifyMessage(h, 0x319, h, new IntPtr((n == 0 ? 14 : n == 1 ? 11 : 12) << 16));
    }

    public partial class Media
    {
        Players.Found byTitle; bool viaTitle; DateTime saidAt; bool said;
        public async Task<NowPlaying> Get()
        {
            var s = await Told(); if (s != null && s.Playing) { viaTitle = false; return s; }
            string before = viaTitle && byTitle != null ? byTitle.Stem : null; var t = await Task.Run(() => { try { return Players.Look(before); } catch (Exception e) { Util.Log(e); return null; } });
            // One that tells Windows itself knows better. Others count when they can be heard, or when nothing else is there.
            if (t == null || s != null && (last != null && last.IndexOf(t.Stem, StringComparison.OrdinalIgnoreCase) >= 0 || !t.Song.Playing && before != t.Stem)) { viaTitle = false; return s; }
            byTitle = t; viaTitle = true; if ((DateTime.UtcNow - saidAt).TotalSeconds < 2.4) t.Song.Playing = said; return t.Song;
        }
        public Task Toggle() { return Do(0); }
        public Task Next() { return Do(1); }
        public Task Previous() { return Do(2); }
        async Task Do(int what)
        {
            var t = byTitle; if (!viaTitle || t == null) { await Tell(what); return; }
            bool was = t.Song.Playing; string song = t.Song.Title; if (what == 0) { said = !was; saidAt = DateTime.UtcNow; if (was) Players.Hush(t.Stem); }
            Players.Key(what); Again(t, what, was, song);
        }
        // Not every one takes the keys: then its window is asked directly.
        async void Again(Players.Found t, int what, bool was, string song)
        {
            await Task.Delay(2600); var now = await Task.Run(() => { try { return Players.Look(t.Stem); } catch (Exception) { return null; } });
            if (now == null || now.Stem != t.Stem || now.Song.Title != song || now.Song.Playing != was) return;
            Players.Ask(t.Window, what); if (what == 0) { said = !was; saidAt = DateTime.UtcNow; }
        }
    }
}
