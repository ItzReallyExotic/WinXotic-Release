using System.Diagnostics;

namespace GHelper;

internal static class BackgroundActivity
{
    private sealed record StreamSession(Process Process, bool IsPlayStation, Func<bool>? Reconnect);
    private static StreamSession? activeStream;
    private static StreamSession? Current
    {
        get
        {
            var session = Volatile.Read(ref activeStream);
            try { return session is { Process.HasExited: false } ? session : null; }
            catch (InvalidOperationException) { return null; }
        }
    }

    internal static bool CanReconnectPlayStation => Current is { IsPlayStation: true, Reconnect: not null };
    internal static bool ReconnectPlayStation() =>
        Current is { IsPlayStation: true, Reconnect: { } reconnect } && TrySessionAction(reconnect);
    internal static bool PlayStation => Current is { IsPlayStation: true };
    internal static bool Streaming => Current != null;
    internal static bool Gameplay => Library.MediaDependencies.Gameplay || Streaming;
    internal static bool DownloadsDeferred => AppConfig.Is("exotic_downloads_paused") ||
        (AppConfig.IsNotFalse("exotic_gaming_priority") && Gameplay);

    private static readonly object DownloadLock = new();
    private static int activeDownloads;
    private static TaskCompletionSource<bool>? downloadsFinished;
    private static bool downloadFailed;

    internal static Task<bool>? ActiveDownloadCompletion
    {
        get { lock (DownloadLock) return downloadsFinished?.Task; }
    }

    internal static DownloadScope TrackDownload()
    {
        lock (DownloadLock)
        {
            if (activeDownloads++ == 0)
            {
                downloadFailed = false;
                downloadsFinished = new(TaskCreationOptions.RunContinuationsAsynchronously);
            }
        }
        return new DownloadScope();
    }

    internal sealed class DownloadScope : IDisposable
    {
        private bool released, completed;
        internal void Complete() => completed = true;
        public void Dispose()
        {
            lock (DownloadLock)
            {
                if (released) return;
                released = true;
                downloadFailed |= !completed;
                if (--activeDownloads != 0) return;
                downloadsFinished?.TrySetResult(!downloadFailed);
                downloadsFinished = null;
            }
        }
    }
    internal static void BeginStream(Process process, bool playStation = false, Func<bool>? onReconnect = null) =>
        Volatile.Write(ref activeStream, new StreamSession(process, playStation, onReconnect));

    internal static void EndStream(Process process)
    {
        var session = Volatile.Read(ref activeStream);
        if (session?.Process == process) Interlocked.CompareExchange(ref activeStream, null, session);
    }

    internal static bool DisconnectStream() =>
        Current is { } session && TrySessionAction(session.Process.CloseMainWindow);

    private static bool TrySessionAction(Func<bool> action)
    {
        try { return action(); }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { return false; }
    }
}
