using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

namespace GHelper.Library;

internal static class TrailerDownload
{
    private const long MaximumBytes = 512L * 1024 * 1024;
    private static readonly HttpClient Http = new(new HttpClientHandler { AllowAutoRedirect = false })
    { Timeout = TimeSpan.FromSeconds(25) };

    internal static string Folder(string game)
    {
        string key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(game.ToUpperInvariant())));
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinXotic", "Trailers", key);
    }

    internal static string? FindTool(string configKey, string executable)
    {
        var configured = AppConfig.GetString(configKey);
        if (!string.IsNullOrWhiteSpace(configured))
            return Path.IsPathFullyQualified(configured) && File.Exists(configured) ? configured : null;
        foreach (var directory in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
        {
            string root = directory.Trim().Trim('"');
            if (!Path.IsPathFullyQualified(root)) continue;
            string path = Path.Combine(root, executable);
            if (File.Exists(path)) return path;
        }
        return null;
    }

    internal static async Task<string> ImportLocalAsync(string game, string path, CancellationToken token)
    {
        string extension = Path.GetExtension(path).ToLowerInvariant();
        if (extension is not (".mp4" or ".m4v" or ".wmv")) throw new IOException("Choose an MP4, M4V or WMV file.");
        string folder = Folder(game);
        Directory.CreateDirectory(folder);
        string target = Path.Combine(folder, "trailer" + extension);
        if (string.Equals(Path.GetFullPath(path), target, StringComparison.OrdinalIgnoreCase)) return target;
        string temporary = target + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await using (var input = File.OpenRead(path))
            await using (var output = File.Create(temporary))
                await input.CopyToAsync(output, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            File.Move(temporary, target, true);
            return target;
        }
        finally { File.Delete(temporary); }
    }

    internal static async Task<string> CacheAsync(string game, Uri uri, CancellationToken token)
    {
        if (uri.Scheme != Uri.UriSchemeHttps) throw new ArgumentException("Use an HTTPS trailer URL.");
        string folder = Folder(game);
        Directory.CreateDirectory(folder);
        string staging = Path.Combine(folder, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);
        string video = Path.Combine(staging, "trailer.mp4");
        string saved = Path.Combine(folder, "trailer.mp4");
        try
        {
            if (uri.Host.EndsWith(".steamstatic.com", StringComparison.OrdinalIgnoreCase) &&
                uri.AbsolutePath.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase))
            {
                using var response = await Http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
                response.EnsureSuccessStatusCode();
                if (response.Content.Headers.ContentLength > MaximumBytes) throw new IOException("Trailer is over 512 MB.");
                await using var source = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
                await using var output = File.Create(video);
                byte[] buffer = new byte[64 * 1024];
                long total = 0;
                int read;
                while ((read = await source.ReadAsync(buffer, token).ConfigureAwait(false)) != 0)
                {
                    if ((total += read) > MaximumBytes) throw new IOException("Trailer is over 512 MB.");
                    await output.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);
                }
            }
            else if (uri.Host is "www.youtube.com" or "youtube.com" or "youtu.be")
            {
                var download = FindTool("cosmic_ytdlp", "yt-dlp.exe") ??
                    throw new IOException("Set the yt-dlp path or install it on PATH.");
                var ffmpeg = FindTool("cosmic_ffmpeg", "ffmpeg.exe") ??
                    throw new IOException("Set the FFmpeg path or install it on PATH.");
                int height = AppConfig.Get("cosmic_trailer_quality", 720);
                if (height is not (480 or 720 or 1080)) height = 720;
                var info = new ProcessStartInfo(download) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = staging };
                foreach (var argument in new[] { "--ignore-config", "--no-cache-dir", "--no-playlist", "--quiet", "--no-warnings",
                    "--max-filesize", "512M", "--ffmpeg-location", ffmpeg,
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
            }
            else
            {
                throw new IOException("Cache a Steam MP4 or a YouTube trailer, or import a local video.");
            }

            token.ThrowIfCancellationRequested();
            if (!File.Exists(video) || new FileInfo(video).Length is <= 0 or > MaximumBytes)
                throw new IOException("The provider did not produce a usable MP4.");
            File.Move(video, saved, overwrite: true);
            return saved;
        }
        finally
        {
            foreach (string item in Directory.EnumerateFiles(staging)) File.Delete(item);
            Directory.Delete(staging);
        }
    }
}
