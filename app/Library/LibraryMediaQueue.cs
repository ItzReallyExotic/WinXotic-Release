using GHelper.UI;
using System.Text.Json;

namespace GHelper.Library;

internal sealed class LibraryMediaQueue : IDisposable
{
    private const string QueueKey = "cosmic_media_queue";
    private sealed record Job(string Path, bool Metadata, bool Trailer, bool Replace, string? Url,
        bool Micro = false, bool Verify = false);
    private sealed record Failure(Job Job, int Attempts, DateTimeOffset RetryAt, string Error);
    // These are UI-thread-owned. Home and fullscreen share the same persisted work list.
    private static readonly Lazy<List<Job>> Pending = new(ReadJobs);
    private static List<Job> jobs => Pending.Value;
    private static LibraryMediaQueue? worker;
    private static long lastCheckpoint;
    private static readonly Dictionary<Job, Failure> failed = LoadFailures();

    private static Dictionary<Job, Failure> LoadFailures()
    {
        try
        {
            return (JsonSerializer.Deserialize<List<Failure>>(AppConfig.GetString("cosmic_media_failures", "[]")) ?? [])
                .DistinctBy(item => item.Job).ToDictionary(item => item.Job);
        }
        catch (JsonException ex) { Logger.Capture("Load saved media failures", ex); return []; }
    }

    private bool CanRun(Job job) => !failed.TryGetValue(job, out var previous) || previous.RetryAt <= DateTimeOffset.UtcNow;
    private readonly GameLibrary library;
    private readonly Action<string> status;
    private readonly Action<string> refreshed;
    private readonly System.Windows.Forms.Timer retry = new() { Interval = 30_000 };
    private CancellationTokenSource? active;
    private Job? current;
    private int dependencyGeneration = MediaDependencies.Generation;
    private static bool paused = AppConfig.Is("cosmic_media_queue_paused");
    private bool suspended, disposed;

    internal LibraryMediaQueue(GameLibrary library, Action<string> status, Action<string> refreshed)
    {
        this.library = library;
        this.status = status;
        this.refreshed = refreshed;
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

    internal bool Busy => worker?.active != null;

    private static List<Job> ReadJobs()
    {
        try { return JsonSerializer.Deserialize<List<Job>>(AppConfig.GetString(QueueKey, "[]")) ?? []; }
        catch (JsonException ex)
        {
            WinXoticHealth.Report("Media queue", "Action required", "Saved enrichment queue is unreadable");
            Logger.Capture("Load saved media queue", ex);
            return [];
        }
    }

    internal static void EnqueueHudGame(string path) => EnqueueHudGames([path]);

    internal static void EnqueueHudGames(IEnumerable<string> paths)
    {
        bool metadata = AppConfig.IsNotFalse("cosmic_metadata_auto");
        bool trailer = AppConfig.IsNotFalse("cosmic_trailer_auto_download");
        if (!metadata && !trailer) return;
        var known = jobs.ToHashSet();
        int before = jobs.Count;
        foreach (var path in paths)
        {
            var job = new Job(path, metadata, trailer, false, null, Micro: trailer);
            if (known.Add(job)) jobs.Add(job);
        }
        if (jobs.Count != before) AppConfig.Set(QueueKey, JsonSerializer.Serialize(jobs));
    }

    internal void Enqueue(IEnumerable<LibraryGame> games, bool metadata, bool trailer, bool replace = false,
        string? url = null, bool start = true, bool? micro = null, bool verify = false)
    {
        bool generate = micro ?? (trailer && !replace && url == null);
        if (!metadata && !trailer && !generate && !verify) return;
        var known = jobs.ToHashSet();
        foreach (var game in games)
        {
            var job = new Job(game.Path, metadata, trailer, replace, url, generate, verify);
            if (known.Add(job)) jobs.Add(job);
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
        AppConfig.Set("cosmic_media_queue_paused", paused ? 1 : 0);
        if (paused)
        {
            worker?.active?.Cancel();
            status($"Media queue paused · {jobs.Count} pending");
        }
        else ResumeWork();
    }

    internal void Retry() => Retry(null);

    internal void Retry(string? path)
    {
        foreach (var job in failed.Keys.Where(job => path == null ||
            job.Path.Equals(path, StringComparison.OrdinalIgnoreCase)).ToArray()) failed.Remove(job);
        paused = false;
        AppConfig.Set("cosmic_media_queue_paused", 0);
        Save();
        ResumeWork();
    }

    internal void CancelAll()
    {
        jobs.Clear();
        failed.Clear();
        worker?.active?.Cancel();
        Save();
        status("Media imports canceled");
    }

    internal string[] QueueDetails()
    {
        var names = library.Games().DistinctBy(game => game.Path, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(game => game.Path, game => game.Name, StringComparer.OrdinalIgnoreCase);
        return jobs.Select(job =>
        {
            string kind = job.Verify ? "Verification" : string.Join(", ", new[]
                { job.Trailer ? "Full trailer" : "", job.Micro ? "Micro trailer" : "", job.Metadata ? "Metadata" : "" }
                .Where(item => item.Length > 0));
            string state = worker?.current == job ? "Working" : failed.GetValueOrDefault(job)?.Error ?? "Waiting";
            return $"{names.GetValueOrDefault(job.Path, job.Path)} [{kind}] · {state}";
        }).ToArray();
    }

    internal void ShowQueue(Form owner)
    {
        using var dialog = new LibraryDialog { Text = "WinXotic Media Import Queue", ClientSize = new Size(720, 420) };
        var list = new ListBox { Dock = DockStyle.Fill, HorizontalScrollbar = true, AccessibleName = "Media import queue" };
        var actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true };
        void Refresh()
        {
            var details = QueueDetails();
            if (details.Length == list.Items.Count && details.Where((item, index) => !Equals(item, list.Items[index])).Any() == false) return;
            int selected = list.SelectedIndex;
            list.Items.Clear();
            list.Items.AddRange(details);
            if (selected >= 0 && selected < list.Items.Count) list.SelectedIndex = selected;
        }
        void Add(string text, Action action)
        {
            var button = new RButton { Text = text, AutoSize = true };
            button.Click += (_, _) => action();
            actions.Controls.Add(button);
        }
        Add("Pause / Resume", TogglePause);
        Add("Retry Failed Imports", Retry);
        Add("Cancel All Imports", CancelAll);
        Add("Close", dialog.Close);
        using var timer = new System.Windows.Forms.Timer { Interval = 1000 };
        timer.Tick += (_, _) => Refresh();
        dialog.Controls.Add(list);
        dialog.Controls.Add(actions);
        Refresh();
        timer.Start();
        ScreenNavigation.Show(owner, dialog);
    }

    internal void Export(Form owner)
    {
        using var picker = new SaveFileDialog { Filter = "Text files (*.txt)|*.txt", FileName = "WinXotic-media-diagnostics.txt" };
        if (LibraryDialog.ShowPicker(owner, picker) != DialogResult.OK) return;
        try
        {
            File.WriteAllLines(picker.FileName, new[] { "WinXotic media diagnostics", DateTimeOffset.Now.ToString("O"),
                MediaDependencies.Status(), $"Catalog entries: {library.Games().Count}", "YouTube search: public yt-dlp discovery" }
                .Concat(QueueDetails()));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ScreenNavigation.Message(owner, ex.Message, "Export media diagnostics");
        }
    }

    internal void Cancel(string path)
    {
        jobs.RemoveAll(job => job.Path.Equals(path, StringComparison.OrdinalIgnoreCase));
        foreach (var job in failed.Keys.Where(job => job.Path.Equals(path, StringComparison.OrdinalIgnoreCase)).ToArray()) failed.Remove(job);
        if (worker?.current?.Path.Equals(path, StringComparison.OrdinalIgnoreCase) == true) worker.active?.Cancel();
        Save();
        status($"Media canceled for this game · {jobs.Count} pending");
    }

    private static void Save()
    {
        AppConfig.Set(QueueKey, JsonSerializer.Serialize(jobs));
        AppConfig.Set("cosmic_media_failures", JsonSerializer.Serialize(failed.Values));
        long now = Environment.TickCount64;
        if (now - lastCheckpoint < 5000) return;
        lastCheckpoint = now;
        _ = Task.Run(AppConfig.Flush);
    }

    internal void ResumeWork() => _ = RunAsync();

    private async Task RunAsync()
    {
        if (paused || suspended || disposed || worker != null || jobs.Count == 0 || BackgroundActivity.DownloadsDeferred) return;
        if (AppConfig.Is("cosmic_media_save_battery") && SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Offline)
        {
            status($"Media waiting for AC power · {jobs.Count} pending");
            return;
        }
        using var operation = new CancellationTokenSource();
        active = operation;
        worker = this;
        try
        {
            while (!operation.IsCancellationRequested && !BackgroundActivity.DownloadsDeferred)
            {
                current = null;
                await Task.Delay(15);
                if (operation.IsCancellationRequested || BackgroundActivity.DownloadsDeferred ||
                    jobs.FirstOrDefault(CanRun) is not { } job) break;
                current = job;
                var game = library.Games().FirstOrDefault(game => game.Path.Equals(job.Path, StringComparison.OrdinalIgnoreCase));
                if (game == null)
                {
                    jobs.Remove(job);
                    failed.Remove(job);
                    Save();
                    continue;
                }
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(operation.Token);
                timeout.CancelAfter(TimeSpan.FromMinutes(5));
                var token = timeout.Token;
                try
                {
                    status($"Checking {game.Name} · {jobs.Count} pending");
                    bool recovering = failed.ContainsKey(job);
                    if (recovering) WinXoticHealth.Report("Media queue", "Recovering", "Retrying a temporary failure");
                    Exception? metadataFailure = null;
                    if (job.Metadata)
                    {
                        LibraryMetadata? match = null;
                        try
                        {
                            match = await LibraryMetadataProviders.FindAsync(game, game.Name, AppConfig.Is("cosmic_igdb_first"), token,
                                reportNetworkFailure: true);
                        }
                        catch (IOException ex) when (!token.IsCancellationRequested)
                        {
                            metadataFailure = ex;
                        }
                        token.ThrowIfCancellationRequested();
                        if (match != null)
                        {
                            var state = library.Get(game.Path);
                            library.Save(game.Path, state with { Metadata = (state.Metadata ?? new()).FillFrom(match) });
                        }
                        await CosmicLibraryForm.FillArtworkAsync(game, token);
                    }
                    string issue = await ProcessTrailersAsync(game, job, token);
                    token.ThrowIfCancellationRequested();
                    if (issue.Length > 0) throw new InvalidOperationException(issue);
                    if (metadataFailure != null) throw metadataFailure;
                    var stateAfterMedia = library.Get(game.Path);
                    var metadata = stateAfterMedia.Metadata;
                    bool cover = File.Exists(CosmicArtwork.Slots(game.Path, CosmicArtwork.Kind.Cover));
                    bool video = File.Exists(metadata?.LocalVideo);
                    bool hasResults = !job.Metadata || cover && !string.IsNullOrWhiteSpace(metadata?.Source);
                    jobs.Remove(job);
                    failed.Remove(job);
                    library.Save(game.Path, stateAfterMedia with
                    {
                        LastEnrichmentCheck = DateTimeOffset.UtcNow,
                        EnrichmentResult = hasResults ? "Requested associations found" : "Some requested associations unavailable"
                    });
                    Save();
                    refreshed(game.Path);
                    WinXoticHealth.Report("Media queue", hasResults ? (recovering ? "Recovered" : "Healthy") : "Unavailable",
                        hasResults ? "Requested associations confirmed" : "Provider check completed with missing media or metadata");
                    status($"{game.Name}: {(cover ? "cover cached" : "no cover")}, {(video ? "trailer cached" : string.IsNullOrWhiteSpace(metadata?.Trailer) ? "no trailer" : "online trailer link")} · {jobs.Count} pending");
                }
                catch (OperationCanceledException) when (operation.IsCancellationRequested) { break; }
                catch (Exception ex)
                {
                    if (!jobs.Contains(job)) continue;
                    var deferred = ex as YouTubeTrailerSearch.SearchDeferredException;
                    int attempts = (failed.GetValueOrDefault(job)?.Attempts ?? 0) + (deferred?.Attempted == false ? 0 : 1);
                    bool retryScheduled = attempts < 3 && (deferred != null || WinXoticHealth.IsTransient(ex));
                    string detail = ex is HttpRequestException ? WinXoticHealth.Cause(ex) : ex.Message;
                    var retryAt = retryScheduled
                        ? deferred?.RetryAt ?? DateTimeOffset.UtcNow.AddSeconds(30 * attempts)
                        : DateTimeOffset.MaxValue;
                    failed[job] = new(job, attempts, retryAt, detail);
                    Save();
                    refreshed(game.Path);
                    WinXoticHealth.Report("Media queue", retryScheduled ? "Degraded" : "Action required",
                        WinXoticHealth.Cause(ex) + (retryScheduled ? " · retry scheduled" : " · manual retry available"));
                    if (attempts == 1 && (failed.Count == 1 || AppConfig.Is("cosmic_diagnostics_verbose")))
                        Logger.Capture("Library enrichment", ex);
                    status($"{game.Name}: {detail}" + (retryScheduled ? " · retry scheduled" : ""));
                }
            }
        }
        catch (Exception ex)
        {
            paused = true;
            WinXoticHealth.Report("Media queue", "Action required", WinXoticHealth.Cause(ex));
            Logger.Capture("Media worker stopped", ex);
            if (!disposed) status("Media worker paused after an error. Use Retry media downloads.");
        }
        finally
        {
            current = null;
            active = null;
            worker = null;
            if (operation.IsCancellationRequested && !disposed && !paused && !suspended) ResumeWork();
        }
    }

    private async Task<string> ProcessTrailersAsync(LibraryGame game, Job job, CancellationToken token)
    {
        if (!job.Trailer && !job.Micro && !job.Verify) return "";
        var metadata = library.Get(game.Path).Metadata ?? new();
        bool local = await TrailerDownload.IsPlayableAsync(metadata.LocalVideo, false, token);
        bool micro = (job.Micro || job.Verify) && await TrailerDownload.IsPlayableAsync(metadata.LocalMicroVideo, true, token);
        bool online = false;
        Exception? providerFailure = null;
        if ((!local || job.Replace) && !job.Verify)
        {
            try { local = await DownloadAsync(game, job, token, local); }
            catch (Exception ex) when (!token.IsCancellationRequested && !job.Replace && job.Url == null &&
                ex is IOException or InvalidDataException or HttpRequestException or InvalidOperationException)
            {
                providerFailure = ex;
                Logger.Capture("Steam or authorized trailer retrieval", ex);
            }
        }
        if (!local && YouTubeTrailerSearch.WatchUri(metadata.Trailer) is { } saved && !metadata.AuthorizedTrailer)
            online = await YouTubeTrailerSearch.IsPublicVideoAsync(saved, token);
        if (!local && !online && !job.Verify && job.Url == null)
        {
            if (LibraryMetadataProviders.IgdbAvailable)
            {
                var state = library.Get(game.Path);
                var match = await LibraryMetadataProviders.ReadIgdbAsync(YouTubeTrailerSearch.GameTitle(game), state.Platform, token);
                if (YouTubeTrailerSearch.WatchUri(match?.Trailer) is { } igdb && string.IsNullOrWhiteSpace(state.Metadata?.Trailer) &&
                    await YouTubeTrailerSearch.IsPublicVideoAsync(igdb, token))
                {
                    var latest = library.Get(game.Path);
                    if (string.IsNullOrWhiteSpace(latest.Metadata?.Trailer))
                    {
                        library.Save(game.Path, latest with { Metadata = (latest.Metadata ?? new()).FillFrom(match!) });
                        online = true;
                    }
                }
            }
            if (!online && AppConfig.IsNotFalse("cosmic_youtube_auto_discover"))
                online = await AssociateOfficialYouTubeAsync(game, token);
        }
        if (!local && !online && providerFailure != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(providerFailure);
        if (!micro && local && job.Micro && !job.Verify)
        {
            string input = library.Get(game.Path).Metadata!.LocalVideo;
            string result = await TrailerDownload.CreateMicroTrailerAsync(game.Path, input, true, token);
            token.ThrowIfCancellationRequested();
            var latest = library.Get(game.Path);
            if (latest.Metadata?.LocalVideo == input && (latest.Metadata.LocalMicroVideo ?? "") == metadata.LocalMicroVideo)
                library.Save(game.Path, latest with { Metadata = latest.Metadata with { LocalMicroVideo = result } });
            micro = true;
        }
        var problems = new List<string>();
        if ((job.Trailer || job.Verify) && !local && !online)
            problems.Add(job.Verify ? "No playable full trailer or verified online source." :
                "No confident trailer match. Search manually or import a permitted video.");
        if ((job.Micro || job.Verify) && !micro)
            problems.Add(local ? "No playable micro trailer." : "Micro trailer requires a playable local full trailer or a permitted local clip.");
        return string.Join(" ", problems);
    }

    private async Task<bool> AssociateOfficialYouTubeAsync(LibraryGame game, CancellationToken token)
    {
        var state = library.Get(game.Path);
        var metadata = state.Metadata ?? new();
        if (!string.IsNullOrWhiteSpace(metadata.Trailer)) return false;
        var candidates = await YouTubeTrailerSearch.FindAsync(YouTubeTrailerSearch.Query(game, state), token);
        var match = YouTubeTrailerSearch.Choose(game, state, candidates, preview: false);
        bool fallback = false;
        if (match == null && LibraryLauncher.Actions(game).Any(action => action.Kind == LibraryActionKind.Emulator))
        {
            candidates = await YouTubeTrailerSearch.FindAsync(YouTubeTrailerSearch.Query(game, state, "gameplay preview"), token);
            match = YouTubeTrailerSearch.Choose(game, state, candidates, preview: true);
            fallback = match != null;
        }
        if (match == null || !await YouTubeTrailerSearch.IsPublicVideoAsync(match.WatchUri, token)) return false;
        token.ThrowIfCancellationRequested();
        var latest = library.Get(game.Path);
        if (!string.IsNullOrWhiteSpace(latest.Metadata?.Trailer) || File.Exists(latest.Metadata?.LocalVideo)) return false;
        library.Save(game.Path, latest with { Metadata = (latest.Metadata ?? new()) with
        {
            Trailer = match.WatchUri.AbsoluteUri,
            TrailerKind = fallback ? "YouTube gameplay or promotion (online)" : "YouTube trailer (online)"
        } });
        return true;
    }

    private async Task<bool> DownloadAsync(LibraryGame game, Job job, CancellationToken token, bool validExisting)
    {
        var metadata = library.Get(game.Path).Metadata ?? new();
        if (!job.Replace && validExisting) return true;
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
        string? shared = await Task.Run(() =>
        {
            foreach (var item in library.Games())
            {
                token.ThrowIfCancellationRequested();
                if (item.Path.Equals(game.Path, StringComparison.OrdinalIgnoreCase)) continue;
                var saved = library.Get(item.Path).Metadata;
                if (saved?.Trailer == uri.AbsoluteUri && File.Exists(saved.LocalVideo)) return saved.LocalVideo;
            }
            return null;
        }, token);
        if (shared != null && !await TrailerDownload.IsPlayableAsync(shared, false, token)) shared = null;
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
            Metadata = (latest.Metadata ?? new()).WithTrailer(uri.AbsoluteUri,
                !TrailerDownload.IsSteamVideo(uri) && (job.Url != null || source == authorized)) with { LocalVideo = shared }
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
