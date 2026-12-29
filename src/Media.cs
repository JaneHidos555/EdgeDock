using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Media;
#if !WIN7
using Windows.Foundation;
using Windows.Media.Control;
using Windows.Storage.Streams;
#endif

namespace EdgeDock
{
    public class NowPlaying { public string Title, Artist; public bool Playing; public ImageSource Art; }

#if WIN7
    // Windows 7 does not tell what is playing.
    public class Media
    {
        public Action Changed;
        public Task<NowPlaying> Get() { return Task.FromResult<NowPlaying>(null); }
        public Task Toggle() { return Task.FromResult(0); }
        public Task Next() { return Task.FromResult(0); }
        public Task Previous() { return Task.FromResult(0); }
    }
#else
    // The same source as the Windows volume flyout, so any player that shows up there works here.
    public class Media
    {
        GlobalSystemMediaTransportControlsSessionManager mgr;
        string artKey; ImageSource art; volatile bool fresh;
        public Action Changed; // another song, played or paused, or its cover has come; from any thread
        void Raise() { var c = Changed; if (c != null) c(); }

        // Plain adapter, so the build needs no Windows SDK.
        public static Task<T> Wait<T>(IAsyncOperation<T> op)
        {
            var t = new TaskCompletionSource<T>();
            op.Completed = (o, st) =>
            {
                if (st == AsyncStatus.Completed) t.TrySetResult(o.GetResults());
                else if (st == AsyncStatus.Error) t.TrySetException(o.ErrorCode);
                else t.TrySetCanceled();
            };
            return t.Task;
        }

        // Windows tells when something changes, so that nobody has to wait for the next look.
        readonly object gate = new object(); System.Collections.Generic.List<GlobalSystemMediaTransportControlsSession> heard = new System.Collections.Generic.List<GlobalSystemMediaTransportControlsSession>(); string last;
        void OnSong(GlobalSystemMediaTransportControlsSession s, MediaPropertiesChangedEventArgs e) { fresh = true; Raise(); }
        void OnPlay(GlobalSystemMediaTransportControlsSession s, PlaybackInfoChangedEventArgs e) { Raise(); }
        void Listen()
        {
            try
            {
                lock (gate)
                {
                    foreach (var s in heard) try { s.MediaPropertiesChanged -= OnSong; s.PlaybackInfoChanged -= OnPlay; } catch (Exception) { } // its player has ended
                    heard = mgr.GetSessions().ToList(); foreach (var s in heard) { s.MediaPropertiesChanged += OnSong; s.PlaybackInfoChanged += OnPlay; }
                }
            }
            catch (Exception e) { Util.Log(e); }
        }
        static bool Plays(GlobalSystemMediaTransportControlsSession s)
        {
            try { var i = s.GetPlaybackInfo(); return i != null && i.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing; } catch (Exception) { return false; }
        }

        // With several players open the one that plays counts, not the one Windows heard of last. If none does, the one shown so far stays.
        async Task<GlobalSystemMediaTransportControlsSession> Session()
        {
            if (mgr == null)
            {
                var m = await Wait(GlobalSystemMediaTransportControlsSessionManager.RequestAsync());
                if (mgr == null) { mgr = m; mgr.SessionsChanged += (s, e) => { Listen(); Raise(); }; mgr.CurrentSessionChanged += (s, e) => Raise(); Listen(); }
            }
            var now = mgr.GetCurrentSession(); System.Collections.Generic.List<GlobalSystemMediaTransportControlsSession> all; lock (gate) all = heard;
            if (now == null || !Plays(now))
            {
                var on = all.Where(Plays).ToList();
                now = on.FirstOrDefault(s => s.SourceAppUserModelId == last) ?? on.FirstOrDefault() ?? all.FirstOrDefault(s => s.SourceAppUserModelId == last) ?? now;
            }
            if (now != null) last = now.SourceAppUserModelId; return now;
        }

        public async Task<NowPlaying> Get()
        {
            try
            {
                var s = await Session();
                if (s == null) return null;
                bool again = fresh; fresh = false; var p = await Wait(s.TryGetMediaPropertiesAsync());
                if (p == null || string.IsNullOrEmpty(p.Title)) return null;
                string key = s.SourceAppUserModelId + "|" + p.Title + "|" + p.Artist; bool other = key != artKey;
                if (other) { art = null; artKey = key; }
                if ((other || again) && p.Thumbnail != null) Cover(p.Thumbnail, key); // often fetched from the net: the name does not wait for it
                return new NowPlaying { Title = p.Title, Artist = p.Artist, Art = art, Playing = Plays(s) };
            }
            catch (Exception e) { Util.Log(e); return null; }
        }
        async void Cover(IRandomAccessStreamReference from, string key)
        {
            try
            {
                using (var ras = await Wait(from.OpenReadAsync()))
                using (var rd = new DataReader(ras.GetInputStreamAt(0)))
                {
                    await Wait(rd.LoadAsync((uint)ras.Size));
                    var bytes = new byte[rd.UnconsumedBufferLength]; rd.ReadBytes(bytes);
                    var pic = Icons.Decode(bytes); if (pic == null || key != artKey) return; // it is another song by now
                    art = pic; Raise();
                }
            }
            catch (Exception) { } // a song without its cover is still a song
        }

        public async Task Toggle() { try { var s = await Session(); if (s != null) await Wait(s.TryTogglePlayPauseAsync()); } catch (Exception e) { Util.Log(e); } }
        public async Task Next() { try { var s = await Session(); if (s != null) await Wait(s.TrySkipNextAsync()); } catch (Exception e) { Util.Log(e); } }
        public async Task Previous() { try { var s = await Session(); if (s != null) await Wait(s.TrySkipPreviousAsync()); } catch (Exception e) { Util.Log(e); } }
    }
#endif
}
