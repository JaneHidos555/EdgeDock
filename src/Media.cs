using System;
using System.IO;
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
        string artKey; ImageSource art;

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

        async Task<GlobalSystemMediaTransportControlsSession> Session()
        {
            if (mgr == null) mgr = await Wait(GlobalSystemMediaTransportControlsSessionManager.RequestAsync());
            return mgr.GetCurrentSession();
        }

        public async Task<NowPlaying> Get()
        {
            try
            {
                var s = await Session();
                if (s == null) return null;
                var p = await Wait(s.TryGetMediaPropertiesAsync());
                if (p == null || string.IsNullOrEmpty(p.Title)) return null;
                string key = p.Title + "|" + p.Artist;
                if (key != artKey || art == null)
                {
                    art = null; artKey = key;
                    if (p.Thumbnail != null)
                        using (var ras = await Wait(p.Thumbnail.OpenReadAsync()))
                        using (var rd = new DataReader(ras.GetInputStreamAt(0)))
                        {
                            await Wait(rd.LoadAsync((uint)ras.Size));
                            var bytes = new byte[rd.UnconsumedBufferLength];
                            rd.ReadBytes(bytes);
                            art = Icons.Decode(bytes);
                        }
                }
                return new NowPlaying
                {
                    Title = p.Title, Artist = p.Artist, Art = art,
                    Playing = s.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing
                };
            }
            catch (Exception e) { Util.Log(e); return null; }
        }

        public async Task Toggle() { try { var s = await Session(); if (s != null) await Wait(s.TryTogglePlayPauseAsync()); } catch (Exception e) { Util.Log(e); } }
        public async Task Next() { try { var s = await Session(); if (s != null) await Wait(s.TrySkipNextAsync()); } catch (Exception e) { Util.Log(e); } }
        public async Task Previous() { try { var s = await Session(); if (s != null) await Wait(s.TrySkipPreviousAsync()); } catch (Exception e) { Util.Log(e); } }
    }
#endif
}
