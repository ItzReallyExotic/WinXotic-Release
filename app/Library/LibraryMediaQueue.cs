using System.Net.NetworkInformation;
using System.Text.Json;

namespace GHelper.Library;

internal sealed class LibraryMediaQueue : IDisposable
{
    private const string QueueKey = "cosmic_media_queue";
    private sealed record Job(string Path, bool Metadata, bool Trailer, bool Replace, string? Url);
    private readonly List<Job> jobs;
    private readonly HashSet<Job> failed = [];
    private readonly GameLibrary library;
    private readonly Action<string> status;
    private readonly Action<string> refreshed;
    private readonly System.Windows.Forms.Timer retry = new() { Interval = 30_000 };
    private CancellationTokenSource? active;
    private Job? current;
    private int dependencyGeneration = MediaDependencies.Generation;
    private bool paused, suspended, disposed;

    internal LibraryMediaQueue(GameLibrary library, Action<string> status, Action<string> refreshed)
    {
        this.library = library;
        this.status = status;
        this.refreshed = refreshed;
        jobs = ReadJobs();
        retry.Tick += (_, _) =>
        {
            int updated = MediaDependencies.Generation;
            if (dependencyGeneration != updated)
            {
                dependencyGeneration = updated;
                failed.Clear();
            }
            ResumeWork();
        };
        retry.Start();
    }

    internal bool Busy => active != null;

    private static List<Job> ReadJobs()
    {
        try { return JsonSerializer.Deserialize<List<Job>>(AppConfig.GetString(QueueKey, "[]")) ?? []; }
        catch (JsonException) { return []; }
    }

    internal static void EnqueueHudGame(string path)
    {
        bool metadata = AppConfig.IsNotFalse("cosmic_metadata_auto");
        bool trailer = AppConfig.IsNotFalse("cosmic_trailer_auto_download");
        if (!metadata && !trailer) return;
        var jobs = ReadJobs();
        var job = new Job(path, metadata, trailer, false, null);
        if (jobs.Contains(job)) return;
        jobs.Add(job);
        AppConfig.Set(QueueKey, JsonSerializer.Serialize(jobs));
    }

    internal void Enqueue(IEnumerable<LibraryGame> games, bool metadata, bool trailer, bool replace = false,
        string? url = null, bool start = true)
    {
        if (!metadata && !trailer) return;
        foreach (var game in games)
        {
            var job = new Job(game.Path, metadata, trailer, replace, url);
            if (!jobs.Contains(job)) jobs.Add(job);
            failed.Remove(job);
        }
        Save();
        if (start) ResumeWork();
    }

    internal void Suspend(bool value)
    {
        suspended = value;
        if (value) active?.Cancel();
        else ResumeWork();
    }

    internal void TogglePause()
    {
        paused = !paused;
        if (paused)
        {
            active?.Cancel();
            status($"Media queue paused · {jobs.Count} pending");
        }
        else ResumeWork();
    }

    internal void Retry()
    {
        failed.Clear();
        paused = false;
        ResumeWork();
    }

    internal void Cancel(string path)
    {
        jobs.RemoveAll(job => job.Path.Equals(path, StringComparison.OrdinalIgnoreCase));
        failed.RemoveWhere(job => job.Path.Equals(path, StringComparison.OrdinalIgnoreCase));
        if (current?.Path.Equals(path, StringComparison.OrdinalIgnoreCase) == true) active?.Cancel();
        Save();
        status($"Media canceled for this game · {jobs.Count} pending");
    }

    private void Save() => AppConfig.Set(QueueKey, JsonSerializer.Serialize(jobs));

    internal void ResumeWork() => _ = RunAsync();

    private async Task RunAsync()
    {
        if (paused || suspended || disposed || active != null || jobs.Count == 0) return;
        if (!NetworkInterface.GetIsNetworkAvailable()) { status($"Offline · {jobs.Count} media jobs waiting"); return; }
        if (AppConfig.Is("cosmic_media_save_battery") && SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Offline)
        {
            status($"Media waiting for AC power · {jobs.Count} pending");
            return;
        }
        using var operation = new CancellationTokenSource();
        active = operation;
        try
        {
            while (!operation.IsCancellationRequested && jobs.FirstOrDefault(job => !failed.Contains(job)) is { } job)
            {
                current = job;
                var game = library.Games().FirstOrDefault(game => game.Path.Equals(job.Path, StringComparison.OrdinalIgnoreCase));
                if (game == null)
                {
                    jobs.Remove(job);
                    Save();
                    continue;
                }
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(operation.Token);
                timeout.CancelAfter(TimeSpan.FromMinutes(5));
                var token = timeout.Token;
                try
                {
                    status($"Checking {game.Name} · {jobs.Count} pending");
                    if (job.Metadata)
                    {
                        var match = await LibraryMetadataProviders.FindAsync(game, game.Name, AppConfig.Is("cosmic_igdb_first"), token,
                            reportNetworkFailure: true);
                        token.ThrowIfCancellationRequested();
                        if (match != null)
                        {
                            var state = library.Get(game.Path);
                            library.Save(game.Path, state with { Metadata = (state.Metadata ?? new()).FillFrom(match) });
                        }
                        await CosmicLibraryForm.FillArtworkAsync(game, token);
                    }
                    bool found = !job.Trailer || await DownloadAsync(game, job, token);
                    token.ThrowIfCancellationRequested();
                    jobs.Remove(job);
                    Save();
                    refreshed(game.Path);
                    status(found ? $"Media checked for {game.Name} · {jobs.Count} pending"
                        : $"No matching Steam trailer for {game.Name}. Search or import a video from its game menu.");
                }
                catch (OperationCanceledException) when (operation.IsCancellationRequested) { break; }
                catch (Exception ex)
                {
                    failed.Add(job);
                    status($"{game.Name}: {(timeout.IsCancellationRequested ? "Media request timed out." : ex.Message)} Use Retry media downloads.");
                }
            }
        }
        finally
        {
            current = null;
            active = null;
            if (operation.IsCancellationRequested && !disposed && !paused && !suspended) ResumeWork();
        }
    }

    private async Task<bool> DownloadAsync(LibraryGame game, Job job, CancellationToken token)
    {
        var metadata = library.Get(game.Path).Metadata ?? new();
        if (!job.Replace && File.Exists(metadata.LocalVideo)) return true;
        string? source = job.Url;
        string? authorized = metadata.AuthorizedTrailer ? metadata.Trailer : null;
        if (AppConfig.Is("cosmic_trailer_authorized_first") && !string.IsNullOrWhiteSpace(authorized))
            source ??= authorized;
        if (source == null && Uri.TryCreate(metadata.Trailer, UriKind.Absolute, out var saved) && TrailerDownload.IsSteamVideo(saved))
            source = saved.AbsoluteUri;
        source ??= (await LibraryMetadataProviders.ReadSteamAsync(game, game.Name, token))?.Trailer;
        if (string.IsNullOrWhiteSpace(source)) source = authorized;
        if (!Uri.TryCreate(source, UriKind.Absolute, out var uri) ||
            (job.Url == null && source != authorized && !TrailerDownload.IsSteamVideo(uri))) return false;
        string? shared = library.Games().Where(item => !item.Path.Equals(game.Path, StringComparison.OrdinalIgnoreCase))
            .Select(item => library.Get(item.Path).Metadata)
            .FirstOrDefault(item => item?.Trailer == uri.AbsoluteUri && File.Exists(item.LocalVideo))?.LocalVideo;
        if (shared == null)
        {
            status($"Downloading trailer for {game.Name} · {jobs.Count} pending");
            var progress = new Progress<int>(percent =>
            {
                if (!disposed && !token.IsCancellationRequested && current == job)
                    status($"Downloading {game.Name} · {percent}% · {jobs.Count} pending");
            });
            shared = await Task.Run(() => TrailerDownload.CacheAsync(game.Path, uri, token, progress), token);
        }
        token.ThrowIfCancellationRequested();
        var latest = library.Get(game.Path);
        library.Save(game.Path, latest with
        {
            Metadata = (latest.Metadata ?? new()) with
            {
                LocalVideo = shared, Trailer = uri.AbsoluteUri,
                AuthorizedTrailer = !TrailerDownload.IsSteamVideo(uri) && (job.Url != null || source == authorized)
            }
        });
        return true;
    }

    public void Dispose()
    {
        disposed = true;
        retry.Dispose();
        active?.Cancel();
    }
}
