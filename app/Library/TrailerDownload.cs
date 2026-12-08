using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace GHelper.Library;

internal static class TrailerDownload
{
    private const long MaximumBytes = 512L * 1024 * 1024;
    private static readonly HttpClient Http = new(new HttpClientHandler { AllowAutoRedirect = false })
    { Timeout = TimeSpan.FromSeconds(25) };
    internal static string Root
    {
        get
        {
            string? directory = AppConfig.GetString("cosmic_trailer_storage");
            string location = !string.IsNullOrWhiteSpace(directory) && Path.IsPathFullyQualified(directory)
                ? directory : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinXotic");
            return Path.Combine(location, "Trailers");
        }
    }

    internal static IEnumerable<string> CachedFiles() => Directory.Exists(Root)
        ? Directory.EnumerateDirectories(Root)
            .Where(folder => Path.GetFileName(folder).Length == 64 && Path.GetFileName(folder).All(Uri.IsHexDigit)
                && (File.GetAttributes(folder) & FileAttributes.ReparsePoint) == 0)
            .SelectMany(folder => Directory.EnumerateFiles(folder, "trailer*")
                .Where(path => Path.GetExtension(path) is ".mp4" or ".m4v" or ".wmv")
                .Where(path => !Path.GetFileNameWithoutExtension(path).EndsWith(".partial", StringComparison.OrdinalIgnoreCase)))
        : [];

    private static void CheckQuota(long size)
    {
        long limit = Math.Clamp(AppConfig.Get("cosmic_trailer_storage_mb", 4096), 512, 102400) * 1024L * 1024L;
        if (size + CachedFiles().Sum(path => new FileInfo(path).Length) > limit)
            throw new IOException("Trailer storage limit reached. Clear unused media or raise the limit in Library settings.");
    }

    internal static string Folder(string game)
    {
        string key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(game.ToUpperInvariant())));
        return Path.Combine(Root, key);
    }

    internal static string? FindTool(string configKey, string executable)
    {
        var configured = AppConfig.GetString(configKey);
        if (!string.IsNullOrWhiteSpace(configured))
            if (Path.IsPathFullyQualified(configured) && File.Exists(configured)) return configured;
        if (MediaDependencies.Find(executable) is { } managed) return managed;
        foreach (var directory in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
        {
            string root = directory.Trim().Trim('"');
            if (!Path.IsPathFullyQualified(root)) continue;
            string path = Path.Combine(root, executable);
            if (File.Exists(path)) return path;
        }
        return null;
    }

    internal static bool IsSteamVideo(Uri uri) => uri.Scheme == Uri.UriSchemeHttps &&
        (uri.Host.EndsWith(".steamstatic.com", StringComparison.OrdinalIgnoreCase) ||
         uri.Host == "steamcdn-a.akamaihd.net") &&
        Path.GetExtension(uri.AbsolutePath).ToLowerInvariant() is ".mp4" or ".m3u8" or ".mpd";

    internal static async Task<string> ImportLocalAsync(string game, string path, CancellationToken token)
    {
        string extension = Path.GetExtension(path).ToLowerInvariant();
        if (extension is not (".mp4" or ".m4v" or ".wmv" or ".mov" or ".mkv" or ".webm"))
            throw new IOException("Choose an MP4, M4V, WMV, MOV, MKV or WebM file.");
        string folder = Folder(game);
        Directory.CreateDirectory(folder);
        string target = Path.Combine(folder, "trailer-" + Guid.NewGuid().ToString("N") + ".mp4");
        string temporary = target + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            long size = new FileInfo(path).Length;
            if (size is <= 0 or > MaximumBytes) throw new IOException("The video must be between 1 byte and 512 MB.");
            CheckQuota(size);
            await using (var input = File.OpenRead(path))
            await using (var output = File.Create(temporary))
                await input.CopyToAsync(output, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            await StoreCompatibleAsync(temporary, target, token).ConfigureAwait(false);
            return target;
        }
        finally { File.Delete(temporary); }
    }

    internal static async Task<string> CreateMicroTrailerAsync(string game, string path, bool generate, CancellationToken token)
    {
        var tools = await MediaDependencies.RequireAsync("FFmpeg", token).ConfigureAwait(false);
        string extension = generate ? ".mp4" : Path.GetExtension(path).ToLowerInvariant();
        if (extension is not (".mp4" or ".m4v" or ".wmv")) throw new IOException("Choose an MP4, M4V or WMV file.");
        string folder = Folder(game);
        Directory.CreateDirectory(folder);
        string target = Path.Combine(folder, $"trailer-micro-{Guid.NewGuid():N}{extension}");
        string stage = target + ".partial" + extension;
        try
        {
            await MediaDependencies.RunMediaAsync(async () =>
            {
                const string localProtocols = "file";
                int seconds = Math.Clamp(AppConfig.Get("cosmic_micro_seconds", 6), 5, 10);
                if (generate)
                {
                    int height = Math.Clamp(AppConfig.Get("cosmic_micro_height", 360), 240, 720);
                    int clips = Math.Clamp(AppConfig.Get("cosmic_micro_clips", 3), 1, 4);
                    double sourceDuration = await ReadDurationAsync(tools[1], path, token).ConfigureAwait(false);
                    if (sourceDuration < seconds * 2) clips = 1;
                    double clipLength = Math.Min(seconds, sourceDuration) / clips;
                    static string Time(double value) => value.ToString("0.######", CultureInfo.InvariantCulture);
                    var arguments = new List<string> { "-nostdin", "-v", "error", "-n", "-filter_complex_threads", "2" };
                    var filters = new List<string>();
                    string scale = $@"scale=-2:trunc(min(ih\,{height})/2)*2,fps=30,format=yuv420p,setsar=1";
                    for (int index = 0; index < clips; index++)
                    {
                        // Sample the body of the trailer and leave the opening and ending cards outside the montage.
                        double start = Math.Max(0, sourceDuration - clipLength) * (clips == 1 ? 0.25 : 0.17 + 0.56 * index / (clips - 1));
                        arguments.AddRange(["-protocol_whitelist", localProtocols, "-threads", "2", "-ss", Time(start),
                            "-t", Time(clipLength), "-i", path]);
                        filters.Add($"[{index}:v:0]{scale},setpts=PTS-STARTPTS[v{index}]");
                    }
                    filters.Add(string.Concat(Enumerable.Range(0, clips).Select(index => $"[v{index}]")) +
                        $"concat=n={clips}:v=1:a=0[out]");
                    arguments.AddRange(["-filter_complex", string.Join(";", filters), "-map", "[out]", "-an", "-sn", "-dn",
                        "-c:v", "libx264", "-threads", "2", "-preset", "veryfast", "-movflags", "+faststart", stage]);
                    await RunToolAsync(tools[0], arguments, token).ConfigureAwait(false);
                }
                else
                {
                    long length = new FileInfo(path).Length;
                    if (length is <= 0 or > MaximumBytes) throw new IOException("Micro trailer has an invalid size.");
                    await using var input = File.OpenRead(path);
                    await using var output = File.Create(stage);
                    await input.CopyToAsync(output, token).ConfigureAwait(false);
                }
                string probe = await RunToolAsync(tools[1], ["-v", "error", "-protocol_whitelist", localProtocols,
                    "-select_streams", "v:0", "-show_entries", "stream=width,height:format=duration", "-of", "json", stage],
                    token).ConfigureAwait(false);
                using var report = JsonDocument.Parse(probe);
                var root = report.RootElement;
                if (!root.TryGetProperty("streams", out var streams) || streams.GetArrayLength() == 0 ||
                    streams[0].GetProperty("width").GetInt32() <= 0 || streams[0].GetProperty("height").GetInt32() <= 0 ||
                    !root.TryGetProperty("format", out var format) || !format.TryGetProperty("duration", out var duration) ||
                    !double.TryParse(duration.GetString(), System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out var lengthSeconds) ||
                    !double.IsFinite(lengthSeconds) || lengthSeconds <= 0 || lengthSeconds > 30)
                    throw new IOException("Choose a readable micro trailer no longer than 30 seconds.");
                await RunToolAsync(tools[0], ["-nostdin", "-v", "error", "-xerror", "-protocol_whitelist", localProtocols,
                    "-i", stage, "-map", "0:v:0", "-frames:v", "1", "-f", "null", "-"], token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                CheckQuota(new FileInfo(stage).Length);
                File.Move(stage, target);
            }, token).ConfigureAwait(false);
            return target;
        }
        finally { File.Delete(stage); }
    }

    internal static async Task<string> CacheAsync(string game, Uri uri, CancellationToken token, IProgress<int>? progress = null)
    {
        using var downloadActivity = BackgroundActivity.TrackDownload();
        if (uri.Scheme != Uri.UriSchemeHttps) throw new ArgumentException("Use an HTTPS trailer URL.");
        string folder = Folder(game);
        Directory.CreateDirectory(folder);
        string staging = Path.Combine(folder, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);
        string video = Path.Combine(staging, "trailer.mp4");
        string saved = Path.Combine(folder, "trailer-" + Guid.NewGuid().ToString("N") + ".mp4");
        try
        {
            if (uri.AbsolutePath.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase))
            {
                using var response = await Http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
                response.EnsureSuccessStatusCode();
                if (response.Content.Headers.ContentLength > MaximumBytes) throw new IOException("Trailer is over 512 MB.");
                await using var source = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
                await using var output = File.Create(video);
                byte[] buffer = new byte[64 * 1024];
                long total = 0;
                int lastReported = -5;
                int read;
                while ((read = await source.ReadAsync(buffer, token).ConfigureAwait(false)) != 0)
                {
                    if ((total += read) > MaximumBytes) throw new IOException("Trailer is over 512 MB.");
                    await output.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);
                    if (response.Content.Headers.ContentLength is > 0 and var length)
                    {
                        int percent = (int)Math.Min(100, total * 100 / length);
                        if (percent >= lastReported + 5)
                        {
                            lastReported = percent;
                            progress?.Report(percent);
                        }
                    }
                }
            }
            else if (IsSteamVideo(uri))
            {
                var ffmpeg = await MediaDependencies.RequireAsync("FFmpeg", token).ConfigureAwait(false);
                await MediaDependencies.RunMediaAsync(() => SaveSteamStreamAsync(ffmpeg, uri, video, token), token).ConfigureAwait(false);
            }
            else if (uri.Host is "www.youtube.com" or "youtube.com" or "youtu.be")
            {
                string download = (await MediaDependencies.RequireAsync("yt-dlp", token).ConfigureAwait(false))[0];
                string ffmpeg = (await MediaDependencies.RequireAsync("FFmpeg", token).ConfigureAwait(false))[0];
                string deno = (await MediaDependencies.RequireAsync("Deno", token).ConfigureAwait(false))[0];
                await MediaDependencies.RunMediaAsync(async () =>
                {
                    int height = AppConfig.Get("cosmic_trailer_quality", 720);
                    if (height is not (480 or 720 or 1080)) height = 720;
                    await RunToolAsync(download, ["--ignore-config", "--no-cache-dir", "--no-playlist", "--quiet",
                        "--no-js-runtimes", "--js-runtimes", "deno:" + deno, "--max-filesize", "512M", "--ffmpeg-location", ffmpeg,
                        "-f", $"bv[height<={height}][vcodec^=avc1]+ba[ext=m4a]/b[height<={height}][ext=mp4]/b[height<={height}]",
                        "--merge-output-format", "mp4", "-o", video, "--", uri.AbsoluteUri], token, staging).ConfigureAwait(false);
                }, token).ConfigureAwait(false);
            }
            else
            {
                throw new IOException("Use an authorized HTTPS MP4 or YouTube trailer, or import a local video.");
            }

            token.ThrowIfCancellationRequested();
            if (!File.Exists(video) || new FileInfo(video).Length is <= 0 or > MaximumBytes)
                throw new IOException("The provider did not produce a usable MP4.");
            await StoreCompatibleAsync(video, saved, token).ConfigureAwait(false);
            downloadActivity.Complete();
            return saved;
        }
        finally
        {
            foreach (string item in Directory.EnumerateFiles(staging)) File.Delete(item);
            Directory.Delete(staging);
        }
    }

    private static async Task StoreCompatibleAsync(string input, string target, CancellationToken token)
    {
        var tools = await MediaDependencies.RequireAsync("FFmpeg", token).ConfigureAwait(false);
        string stage = target + ".partial.mp4";
        try
        {
            string candidate = input;
            await MediaDependencies.RunMediaAsync(async () =>
            {
                string json = await RunToolAsync(tools[1], ["-v", "error", "-protocol_whitelist", "file",
                    "-show_entries", "stream=codec_type,codec_name,pix_fmt:format=format_name", "-of", "json", input], token).ConfigureAwait(false);
                using var document = JsonDocument.Parse(json);
                var streams = document.RootElement.GetProperty("streams").EnumerateArray().ToArray();
                var video = streams.FirstOrDefault(stream => stream.GetProperty("codec_type").GetString() == "video");
                if (video.ValueKind == JsonValueKind.Undefined) throw new InvalidDataException("No video stream found.");
                var audio = streams.FirstOrDefault(stream => stream.GetProperty("codec_type").GetString() == "audio");
                string container = document.RootElement.GetProperty("format").GetProperty("format_name").GetString() ?? "";
                bool supportedVideo = video.GetProperty("codec_name").GetString() == "h264" &&
                    video.TryGetProperty("pix_fmt", out var pixel) && pixel.GetString() == "yuv420p";
                bool supportedAudio = audio.ValueKind == JsonValueKind.Undefined || audio.GetProperty("codec_name").GetString() == "aac";
                if (supportedVideo && supportedAudio && container.Split(',').Contains("mp4")) return;
                var arguments = new List<string> { "-nostdin", "-v", "error", "-n", "-protocol_whitelist", "file",
                    "-threads", "2", "-i", input, "-map", "0:v:0", "-map", "0:a:0?", "-sn", "-dn" };
                if (supportedVideo) arguments.AddRange(["-c:v", "copy"]);
                else arguments.AddRange(["-c:v", "libx264", "-threads", "2", "-preset", "veryfast", "-pix_fmt", "yuv420p",
                    "-vf", "scale=trunc(iw/2)*2:trunc(ih/2)*2"]);
                arguments.AddRange(["-c:a", supportedAudio ? "copy" : "aac", "-movflags", "+faststart", stage]);
                await RunToolAsync(tools[0], arguments, token).ConfigureAwait(false);
                candidate = stage;
            }, token).ConfigureAwait(false);
            await ValidateAsync(candidate, false, token).ConfigureAwait(false);
            long size = new FileInfo(candidate).Length;
            if (size > MaximumBytes) throw new IOException("Compatible trailer exceeds 512 MB.");
            CheckQuota(size);
            token.ThrowIfCancellationRequested();
            File.Move(candidate, target);
        }
        finally { File.Delete(stage); }
    }

    private static async Task SaveSteamStreamAsync(string[] tools, Uri uri, string path, CancellationToken token)
    {
        string[] inputOptions = ["-protocol_whitelist", "https,tls,tcp", "-rw_timeout", "15000000"];
        string json = await RunToolAsync(tools[1],
            ["-v", "error", .. inputOptions, "-show_entries", "stream=index,codec_type,height", "-of", "json", uri.AbsoluteUri], token).ConfigureAwait(false);
        using var document = JsonDocument.Parse(json);
        var streams = document.RootElement.GetProperty("streams").EnumerateArray().ToArray();
        int quality = Math.Clamp(AppConfig.Get("cosmic_trailer_quality", 720), 480, 1080);
        var video = streams.Where(stream => stream.GetProperty("codec_type").GetString() == "video" && stream.TryGetProperty("height", out _))
            .OrderBy(stream =>
            {
                int height = stream.GetProperty("height").GetInt32();
                return height <= quality ? -height : height;
            }).FirstOrDefault();
        if (video.ValueKind == JsonValueKind.Undefined) throw new IOException("Steam did not provide a usable video stream.");
        var audio = streams.FirstOrDefault(stream => stream.GetProperty("codec_type").GetString() == "audio");
        List<string> arguments = ["-nostdin", "-v", "error", "-n", .. inputOptions,
            "-i", uri.AbsoluteUri, "-map", "0:" + video.GetProperty("index").GetInt32()];
        if (audio.ValueKind != JsonValueKind.Undefined) arguments.AddRange(["-map", "0:" + audio.GetProperty("index").GetInt32()]);
        arguments.AddRange(["-c", "copy", "-movflags", "+faststart", "-fs", MaximumBytes.ToString(), path]);
        await RunToolAsync(tools[0], arguments, token).ConfigureAwait(false);
    }

    internal static async Task<bool> IsPlayableAsync(string? path, bool micro, CancellationToken token)
    {
        if (!File.Exists(path)) return false;
        try { await ValidateAsync(path!, micro, token).ConfigureAwait(false); return true; }
        catch (InvalidDataException ex)
        {
            Logger.Capture(micro ? "Validate local micro trailer" : "Validate local full trailer", ex);
            return false;
        }
    }

    private static async Task ValidateAsync(string path, bool micro, CancellationToken token)
    {
        var tools = await MediaDependencies.RequireAsync("FFmpeg", token).ConfigureAwait(false);
        await MediaDependencies.RunMediaAsync(async () =>
        {
            double seconds = await ReadDurationAsync(tools[1], path, token).ConfigureAwait(false);
            if (micro && seconds > 30) throw new InvalidDataException("Micro trailer must be at most 30 seconds.");
            await RunToolAsync(tools[0], ["-nostdin", "-v", "error", "-xerror", "-protocol_whitelist", "file",
                "-i", path, "-map", "0:v:0", "-frames:v", "1", "-f", "null", "-"], token).ConfigureAwait(false);
        }, token).ConfigureAwait(false);
    }

    private static async Task<double> ReadDurationAsync(string probe, string path, CancellationToken token)
    {
        string duration = await RunToolAsync(probe, ["-v", "error", "-protocol_whitelist", "file",
            "-show_entries", "format=duration", "-of", "default=nw=1:nk=1", path], token).ConfigureAwait(false);
        if (!double.TryParse(duration.Trim(), CultureInfo.InvariantCulture, out double seconds) ||
            !double.IsFinite(seconds) || seconds <= 0)
            throw new InvalidDataException("Trailer has no valid duration.");
        return seconds;
    }

    internal static async Task<string> RunToolAsync(string executable, IEnumerable<string> arguments, CancellationToken token,
        string? workingDirectory = null)
    {
        var info = new ProcessStartInfo(executable)
        {
            CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true
        };
        if (workingDirectory != null) info.WorkingDirectory = workingDirectory;
        foreach (string argument in arguments) info.ArgumentList.Add(argument);
        using var process = Process.Start(info) ?? throw new IOException($"Could not start {Path.GetFileName(executable)}.");
        var output = process.StandardOutput.ReadToEndAsync();
        var errors = process.StandardError.ReadToEndAsync();
        try { await process.WaitForExitAsync(token).ConfigureAwait(false); }
        catch (OperationCanceledException)
        {
            if (!process.HasExited) process.Kill(true);
            await process.WaitForExitAsync().ConfigureAwait(false);
            throw;
        }
        string error = (await errors.ConfigureAwait(false)).Trim();
        if (process.ExitCode != 0)
            throw new InvalidDataException($"{Path.GetFileName(executable)} exited with code {process.ExitCode}. {error.Split('\n').LastOrDefault()?.Trim()}");
        return await output.ConfigureAwait(false);
    }
}
