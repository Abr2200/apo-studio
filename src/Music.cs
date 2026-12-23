using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using Windows.Foundation;
using Windows.Media.Control;

namespace ApoStudio
{
    /// What a music app is playing, and its buttons, through Windows' own media controls. No Spotify login is needed.
    public class Song
    {
        public string App = "", Title = "", Artist = ""; public bool Playing; public bool None { get { return App == ""; } }
        /// Matches the names used by the app mixer. Firefox and Media Player report something other than their program name.
        public string Key { get { string a = App.ToLowerInvariant(); if (a.Contains("spotify")) return "spotify"; if (a.Contains("zunemusic")) return "microsoft.media.player"; if (a == "308046b0af4a39cb") return "firefox"; int i = a.LastIndexOf('\\'); if (i >= 0) a = a.Substring(i + 1); return a.EndsWith(".exe") ? a.Substring(0, a.Length - 4) : a; } }
    }
    public static class Music
    {
        public static bool Fake { get { return Env.TestConfig; } } public static Song Pretend = new Song { App = "Spotify.exe", Title = "Test song", Artist = "Test artist" }; public static string Last = "";
        /// Runs off the window's thread; Windows can take a moment to answer.
        public static Song Now() { if (Fake) return Pretend; try { return Read(); } catch (Exception) { return new Song(); } } // Windows older than 1809 has no such controls
        public static bool Press(string b) { if (Fake) { Last = b; if (b == "play") Pretend.Playing = !Pretend.Playing; return !Pretend.None; } try { return Act(b); } catch (Exception) { return false; } }
        static T Wait<T>(IAsyncOperation<T> o) { for (int i = 0; o.Status == AsyncStatus.Started; i++) { if (i > 600) throw new TimeoutException(); Thread.Sleep(5); } return o.GetResults(); }
        /// Spotify first, then whatever Windows sees as the current player.
        [MethodImpl(MethodImplOptions.NoInlining)] static GlobalSystemMediaTransportControlsSession Pick() { GlobalSystemMediaTransportControlsSessionManager m = Wait(GlobalSystemMediaTransportControlsSessionManager.RequestAsync()); return m.GetSessions().FirstOrDefault(s => s.SourceAppUserModelId.IndexOf("spotify", StringComparison.OrdinalIgnoreCase) >= 0) ?? m.GetCurrentSession(); }
        [MethodImpl(MethodImplOptions.NoInlining)] static Song Read() { GlobalSystemMediaTransportControlsSession s = Pick(); if (s == null) return new Song(); GlobalSystemMediaTransportControlsSessionMediaProperties p = Wait(s.TryGetMediaPropertiesAsync()); return new Song { App = s.SourceAppUserModelId, Title = p.Title ?? "", Artist = p.Artist ?? "", Playing = s.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing }; }
        [MethodImpl(MethodImplOptions.NoInlining)] static bool Act(string b) { GlobalSystemMediaTransportControlsSession s = Pick(); return s != null && Wait(b == "next" ? s.TrySkipNextAsync() : b == "prev" ? s.TrySkipPreviousAsync() : s.TryTogglePlayPauseAsync()); }
    }
}
