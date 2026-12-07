using Microsoft.Win32;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GHelper.UI;

internal static class CosmicArtwork
{
    internal enum Kind { Cover, Banner, Logo }
    internal sealed record Choice(string Title, string Source, string? Preview = null)
    {
        public override string ToString() => Title;
    }

    private sealed record Game(int Id, string Title);
    private const int MaxImageBytes = 15 * 1024 * 1024;
    private static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false })
    {
        Timeout = TimeSpan.FromSeconds(10)
    };
    private static string Cache => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "WinXotic", "Artwork");

    internal static bool HasProviderKey => !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("STEAMGRIDDB_API_KEY"));

    internal static Task<int?> IdentifySteamAppAsync(string executable, string title, CancellationToken ct) => Task.Run(() =>
    {
        if (SteamId(executable) is int id) return id;
        var root = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;
        return string.IsNullOrWhiteSpace(root)
            ? (int?)null
            : FindSteamGames(root, executable, title, true, ct).FirstOrDefault()?.Id;
    }, ct);

    private static int? SteamId(string game) =>
        Uri.TryCreate(game, UriKind.Absolute, out var uri) && uri.Scheme == "steam" &&
        uri.Host is "rungameid" or "run" && int.TryParse(uri.AbsolutePath.TrimStart('/'), out int id) && id > 0
            ? id : null;

    internal static string Slots(string executable, Kind kind)
    {
        string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(executable.ToUpperInvariant())));
        return Path.Combine(Cache, hash, kind + ".png");
    }

    internal static Task<Image?> ReadCachedAsync(string executable, Kind kind, CancellationToken ct) => Task.Run(() =>
    {
        string path = Slots(executable, kind);
        if (!File.Exists(path)) return null;
        try { return Decode(File.ReadAllBytes(path)); }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
        { return null; }
    }, ct);

    internal static async Task<Image?> ReadThumbnailAsync(string executable, Kind kind, int maxSize, CancellationToken ct)
    {
        using var image = await ReadCachedAsync(executable, kind, ct).ConfigureAwait(false);
        if (image == null) return null;
        ct.ThrowIfCancellationRequested();
        double scale = Math.Min(1, maxSize / (double)Math.Max(image.Width, image.Height));
        return new Bitmap(image, Math.Max(1, (int)Math.Round(image.Width * scale)),
            Math.Max(1, (int)Math.Round(image.Height * scale)));
    }

    internal static async Task<IReadOnlyList<Choice>> SearchAsync(string executable, string query, Kind kind,
        bool exact, CancellationToken ct)
    {
        query = query.Trim();
        if (query.Length == 0) return [];
        var choices = await Task.Run(() =>
        {
            var root = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;
            if (SteamId(executable) is int id) return new List<Choice> { SteamChoice(root, new Game(id, query), kind) };
            if (string.IsNullOrWhiteSpace(root)) return new List<Choice>();
            return FindSteamGames(root, executable, query, exact, ct).Select(game => SteamChoice(root, game, kind)).ToList();
        }, ct).ConfigureAwait(false);
        if (SteamId(executable) is int steamId && choices.All(choice => !Path.IsPathFullyQualified(choice.Source)))
        {
            try
            {
                if (await ReadSteamArtworkAsync(steamId, query, kind, ct).ConfigureAwait(false) is { } current)
                    choices.Insert(0, current);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested && ex is HttpRequestException or IOException or JsonException or TaskCanceledException)
            {
                Logger.WriteLine("Steam artwork lookup: " + ex.GetType().Name);
            }
        }
        if (!HasProviderKey) return choices;

        string key = Environment.GetEnvironmentVariable("STEAMGRIDDB_API_KEY")!.Trim();
        JsonDocument gamesJson;
        try { gamesJson = await RequestJson($"search/autocomplete/{Uri.EscapeDataString(query)}", key, ct); }
        catch (Exception ex) when (choices.Count > 0 && !ct.IsCancellationRequested && ex is HttpRequestException or IOException)
        { return choices; }
        using var search = gamesJson;
        var games = gamesJson.RootElement.GetProperty("data").EnumerateArray()
            .Select(item => new Game(item.GetProperty("id").GetInt32(), item.GetProperty("name").GetString() ?? "Unknown game"))
            .Where(game => !exact || Normalize(game.Title) == Normalize(query)).Take(5).ToArray();
        if (exact && games.Length != 1) return choices;
        string endpoint = kind switch { Kind.Cover => "grids", Kind.Banner => "heroes", _ => "logos" };
        string filters = kind == Kind.Cover ? "&dimensions=600x900,660x930,342x482" : "";
        foreach (var game in games)
        {
            using var artJson = await RequestJson($"{endpoint}/game/{game.Id}?types=static&mimes=image/jpeg,image/png&nsfw=false&humor=false{filters}",
                key, ct);
            int number = 0;
            foreach (var item in artJson.RootElement.GetProperty("data").EnumerateArray().Take(exact ? 1 : 5))
            {
                string? url = item.GetProperty("url").GetString();
                if (url == null) continue;
                string? thumb = item.TryGetProperty("thumb", out var preview) ? preview.GetString() : null;
                choices.Add(new Choice($"{game.Title} · SteamGridDB {++number}", url, thumb));
            }
        }
        return choices;
    }

    private static async Task<Choice?> ReadSteamArtworkAsync(int id, string title, Kind kind, CancellationToken token)
    {
        string request = JsonSerializer.Serialize(new
        {
            ids = new[] { new { appid = id } },
            data_request = new { include_assets = true },
            context = new { language = "english", country_code = "US" }
        });
        string endpoint = "https://api.steampowered.com/IStoreBrowseService/GetItems/v1/?input_json=" + Uri.EscapeDataString(request);
        using var response = await Client.GetAsync(endpoint, token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        using var body = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false));
        if (!body.RootElement.TryGetProperty("response", out var result) ||
            !result.TryGetProperty("store_items", out var games) ||
            games.GetArrayLength() == 0 || !games[0].TryGetProperty("assets", out var assets)) return null;
        string field = kind switch { Kind.Cover => "library_capsule", Kind.Banner => "library_hero", _ => "library_logo" };
        if (!assets.TryGetProperty(field, out var image) || !assets.TryGetProperty("asset_url_format", out var format)) return null;
        string? filename = image.GetString();
        string? template = format.GetString();
        if (string.IsNullOrWhiteSpace(filename) || template?.StartsWith($"steam/apps/{id}/", StringComparison.Ordinal) != true) return null;
        string url = "https://shared.akamai.steamstatic.com/store_item_assets/" + template.Replace("${FILENAME}", filename);
        return new Choice($"{title} · Steam", url);
    }

    internal static async Task<Image> PreviewAsync(Choice choice, CancellationToken ct)
    {
        byte[] bytes = await ReadSourceAsync(choice.Preview ?? choice.Source, ct).ConfigureAwait(false);
        return await Task.Run(() => Decode(bytes), ct);
    }

    internal static async Task SaveAsync(string executable, Kind kind, string source, CancellationToken ct, bool replace = true)
    {
        byte[] bytes = await ReadSourceAsync(source, ct).ConfigureAwait(false);
        await Task.Run(() =>
        {
            using var image = Decode(bytes);
            string path = Slots(executable, kind);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                image.Save(temporary, System.Drawing.Imaging.ImageFormat.Png);
                ct.ThrowIfCancellationRequested();
                try { File.Move(temporary, path, replace); }
                catch (IOException) when (!replace && File.Exists(path)) { }
            }
            finally { File.Delete(temporary); }
        }, ct);
    }

    private static async Task<byte[]> ReadSourceAsync(string source, CancellationToken ct)
    {
        if (Path.IsPathFullyQualified(source))
        {
            return await Task.Run(() =>
            {
                ct.ThrowIfCancellationRequested();
                if (new FileInfo(source).Length > MaxImageBytes) throw new IOException("Choose an image under 15 MB.");
                return File.ReadAllBytes(source);
            }, ct).ConfigureAwait(false);
        }
        if (!Uri.TryCreate(source, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps ||
            !(uri.Host.EndsWith(".steamgriddb.com", StringComparison.OrdinalIgnoreCase) ||
              uri.Host.EndsWith(".steamstatic.com", StringComparison.OrdinalIgnoreCase)))
            throw new IOException("The artwork provider returned an unsupported image URL.");

        using var response = await Client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var bytes = new MemoryStream();
        byte[] buffer = new byte[32 * 1024];
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(12));
        int read;
        while ((read = await stream.ReadAsync(buffer.AsMemory(), timeout.Token)) > 0)
        {
            if (bytes.Length + read > MaxImageBytes) throw new IOException("Choose an image under 15 MB.");
            bytes.Write(buffer, 0, read);
        }
        return bytes.ToArray();
    }

    private static Image Decode(byte[] bytes)
    {
        if (bytes.Length > MaxImageBytes) throw new ArgumentException("Choose an image under 15 MB.");
        using var stream = new MemoryStream(bytes);
        using var original = Image.FromStream(stream, useEmbeddedColorManagement: false, validateImageData: true);
        if (original.Width > 4096 || original.Height > 4096) throw new ArgumentException("Choose an image up to 4096 pixels per side.");
        return new Bitmap(original);
    }

    private static async Task<JsonDocument> RequestJson(string route, string key, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://www.steamgriddb.com/api/v2/" + route);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        using var response = await Client.SendAsync(request, ct);
        if (response.StatusCode is System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden)
            throw new IOException("SteamGridDB did not accept the configured API key.");
        response.EnsureSuccessStatusCode();
        await using var content = await response.Content.ReadAsStreamAsync(ct);
        return await JsonDocument.ParseAsync(content, cancellationToken: ct);
    }

    private static Choice SteamChoice(string? root, Game game, Kind kind)
    {
        string name = kind switch { Kind.Cover => "library_600x900.jpg", Kind.Banner => "library_hero.jpg", _ => "logo.png" };
        if (!string.IsNullOrWhiteSpace(root))
        {
            string cache = Path.Combine(root, "appcache", "librarycache");
            string legacy = Path.Combine(cache, $"{game.Id}_{name}");
            if (File.Exists(legacy)) return new Choice($"{game.Title} · Steam cache", legacy);
            string modern = Path.Combine(cache, game.Id.ToString());
            if (Directory.Exists(modern) && Directory.EnumerateFiles(modern, name, SearchOption.AllDirectories).FirstOrDefault() is { } local)
                return new Choice($"{game.Title} · Steam cache", local);
        }
        return new Choice($"{game.Title} · Steam", $"https://cdn.cloudflare.steamstatic.com/steam/apps/{game.Id}/{name}");
    }

    private static List<Game> FindSteamGames(string root, string executable, string query, bool exact, CancellationToken ct)
    {
        string path = Path.GetFullPath(root);
        var libraries = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { path };
        string libraryFile = Path.Combine(path, "steamapps", "libraryfolders.vdf");
        if (File.Exists(libraryFile))
        {
            foreach (Match match in Regex.Matches(File.ReadAllText(libraryFile), """" "path"\s*"([^"]+)" """".Trim()))
                libraries.Add(match.Groups[1].Value.Replace(@"\\", @"\"));
        }

        string term = Normalize(query);
        List<Game> matches = [];
        foreach (string directory in libraries.Select(library => Path.Combine(library, "steamapps")).Where(Directory.Exists))
        foreach (string file in Directory.EnumerateFiles(directory, "appmanifest_*.acf"))
        {
            ct.ThrowIfCancellationRequested();
            string manifest = File.ReadAllText(file);
            string Field(string key) => Regex.Match(manifest, $"\"{key}\"\\s*\"([^\"]+)\"").Groups[1].Value;
            string title = Field("name");
            string install = Field("installdir");
            if (title.Length == 0 || !int.TryParse(Field("appid"), out int id)) continue;
            var game = new Game(id, title);
            if (exact && install.Length > 0 && executable.StartsWith(Path.Combine(directory, "common", install) + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase))
                return [game];
            string normalized = Normalize(title);
            if (exact ? normalized == term : normalized.Contains(term, StringComparison.Ordinal)) matches.Add(game);
        }
        var distinct = matches.DistinctBy(game => game.Id).Take(8).ToList();
        return exact && distinct.Count != 1 ? [] : distinct;
    }

    internal static string Normalize(string name) => new(name.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
}
