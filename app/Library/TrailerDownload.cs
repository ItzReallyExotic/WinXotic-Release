using System.Diagnostics;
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
                .Where(path => Path.GetExtension(path) is ".mp4" or ".m4v" or ".wmv"))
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
            return Path.IsPathFullyQualified(configured) && File.Exists(configured) ? configured : null;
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
        if (extension is not (".mp4" or ".m4v" or ".wmv")) throw new IOException("Choose an MP4, M4V or WMV file.");
        string folder = Folder(game);
        Directory.CreateDirectory(folder);
        string target = Path.Combine(folder, "trailer-" + Guid.NewGuid().ToString("N") + extension);
        string temporary = target + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            CheckQuota(new FileInfo(path).Length);
            await using (var input = File.OpenRead(path))
            await using (var output = File.Create(temporary))
                await input.CopyToAsync(output, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            File.Move(temporary, target, true);
            return target;
        }
        finally { File.Delete(temporary); }
    }

    internal static async Task<string> CacheAsync(string game, Uri uri, CancellationToken token, IProgress<int>? progress = null)
    {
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
                await MediaDependencies.RunMediaAsync(() => SaveSteamStreamAsync(uri, video, token), token).ConfigureAwait(false);
            }
            else if (uri.Host is "www.youtube.com" or "youtube.com" or "youtu.be")
            {
                await MediaDependencies.RunMediaAsync(async () =>
                {
                    var download = FindTool("cosmic_ytdlp", "yt-dlp.exe") ??
                        throw new IOException("Install media tools from Library settings.");
                    var ffmpeg = FindTool("cosmic_ffmpeg", "ffmpeg.exe") ??
                        throw new IOException("Install media tools from Library settings.");
                    var deno = FindTool("cosmic_deno", "deno.exe") ??
                        throw new IOException("Install the Deno runtime from Library settings.");
                    int height = AppConfig.Get("cosmic_trailer_quality", 720);
                    if (height is not (480 or 720 or 1080)) height = 720;
                    var info = new ProcessStartInfo(download) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = staging };
                    foreach (var argument in new[] { "--ignore-config", "--no-cache-dir", "--no-playlist", "--quiet",
                        "--no-js-runtimes", "--js-runtimes", "deno:" + deno, "--max-filesize", "512M", "--ffmpeg-location", ffmpeg,
                        "-f", $"bv[height<={height}][ext=mp4]+ba[ext=m4a]/b[height<={height}][ext=mp4]",
                        "--merge-output-format", "mp4", "-o", video, "--", uri.AbsoluteUri })
                        info.ArgumentList.Add(argument);
                    using var process = Process.Start(info) ?? throw new IOException("Could not start yt-dlp.");
                    try { await process.WaitForExitAsync(token).ConfigureAwait(false); }
                    catch (OperationCanceledException)
                    {
                        try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
                        catch (InvalidOperationException) { }
                        await process.WaitForExitAsync().ConfigureAwait(false);
                        throw;
                    }
                    if (process.ExitCode != 0) throw new IOException("yt-dlp could not retrieve this trailer.");
                }, token).ConfigureAwait(false);
            }
            else
            {
                throw new IOException("Use an authorized HTTPS MP4 or YouTube trailer, or import a local video.");
            }

            token.ThrowIfCancellationRequested();
            if (!File.Exists(video) || new FileInfo(video).Length is <= 0 or > MaximumBytes)
                throw new IOException("The provider did not produce a usable MP4.");
            await using (var header = File.OpenRead(video))
            {
                byte[] signature = new byte[8];
                if (await header.ReadAtLeastAsync(signature, signature.Length, false, token).ConfigureAwait(false) != signature.Length ||
                    !signature.AsSpan(4).SequenceEqual("ftyp"u8))
                    throw new IOException("The URL did not return an MP4 video.");
            }
            CheckQuota(new FileInfo(video).Length);
            File.Move(video, saved);
            return saved;
        }
        finally
        {
            foreach (string item in Directory.EnumerateFiles(staging)) File.Delete(item);
            Directory.Delete(staging);
        }
    }

    private static async Task SaveSteamStreamAsync(Uri uri, string path, CancellationToken token)
    {
        var ffmpeg = FindTool("cosmic_ffmpeg", "ffmpeg.exe") ??
            throw new IOException("Install FFmpeg from Media and metadata to download adaptive Steam trailers.");
        string siblingProbe = Path.Combine(Path.GetDirectoryName(ffmpeg)!, "ffprobe.exe");
        var ffprobe = File.Exists(siblingProbe) ? siblingProbe : MediaDependencies.Find("ffprobe.exe") ??
            throw new IOException("Repair the media dependencies to install FFprobe.");
        string[] inputOptions = ["-protocol_whitelist", "https,tls,tcp", "-rw_timeout", "15000000"];
        string json = await RunToolAsync(ffprobe,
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
        arguments.AddRange(["-c", "copy", "-movflags", "+faststart", "-t", "180", "-fs", MaximumBytes.ToString(), path]);
        await RunToolAsync(ffmpeg, arguments, token).ConfigureAwait(false);
    }

    private static async Task<string> RunToolAsync(string executable, IEnumerable<string> arguments, CancellationToken token)
    {
        var info = new ProcessStartInfo(executable)
        {
            CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true
        };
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
        await errors.ConfigureAwait(false);
        if (process.ExitCode != 0)
            throw new IOException($"{Path.GetFileName(executable)} could not process the public Steam stream. Retry or choose a local trailer.");
        return await output.ConfigureAwait(false);
    }
}
