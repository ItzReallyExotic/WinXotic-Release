using GHelper.UI;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GHelper.Library;

internal sealed record LibraryMetadata(string Description = "", string Genres = "", string Platforms = "",
    string Developers = "", string Publishers = "", string Released = "", string Source = "",
    string Trailer = "", string LocalVideo = "", bool AuthorizedTrailer = false)
{
    internal LibraryMetadata FillFrom(LibraryMetadata other)
    {
        static string Prefer(string original, string fallback) => string.IsNullOrWhiteSpace(original) ? fallback : original;
        return new(Prefer(Description, other.Description), Prefer(Genres, other.Genres), Prefer(Platforms, other.Platforms),
            Prefer(Developers, other.Developers), Prefer(Publishers, other.Publishers), Prefer(Released, other.Released),
            Prefer(Source, other.Source), Prefer(Trailer, other.Trailer), Prefer(LocalVideo, other.LocalVideo),
            string.IsNullOrWhiteSpace(Trailer) ? other.AuthorizedTrailer : AuthorizedTrailer);
    }
}

internal static class LibraryMetadataProviders
{
    internal sealed record SteamTrailer(string Name, Uri Source, int AppId)
    {
        public override string ToString() => Name;
    }
    private static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(14) };
    internal static bool IgdbAvailable => !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("IGDB_CLIENT_ID"))
        && !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("IGDB_ACCESS_TOKEN"));

    internal static Task<LibraryMetadata?> FindAsync(LibraryGame game, string title, bool igdbFirst, CancellationToken token) =>
        FindAsync(game, title, igdbFirst, token, false);

    internal static async Task<LibraryMetadata?> FindAsync(LibraryGame game, string title, bool igdbFirst, CancellationToken token,
        bool reportNetworkFailure)
    {
        Func<Task<LibraryMetadata?>> steam = () => ReadSteamAsync(game, title, token);
        Func<Task<LibraryMetadata?>> igdb = () => ReadIgdbAsync(title, token);
        var providers = igdbFirst ? new[] { igdb, steam } : new[] { steam, igdb };
        LibraryMetadata? result = null;
        Exception? failure = null;
        foreach (var provider in providers)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                if (await provider().ConfigureAwait(false) is { } match) result = result == null ? match : result.FillFrom(match);
            }
            catch (Exception ex) when (!token.IsCancellationRequested && ex is HttpRequestException or IOException or JsonException)
            {
                Logger.WriteLine("Library metadata provider: " + ex.GetType().Name);
                failure = ex;
            }
        }
        if (result == null && failure != null && reportNetworkFailure)
            throw new IOException("Metadata provider unavailable.", failure);
        return result;
    }

    internal static async Task<LibraryMetadata?> ReadSteamAsync(LibraryGame game, string title, CancellationToken token)
    {
        var (appId, data) = await SteamDetailsAsync(game, title, token).ConfigureAwait(false);
        if (data.ValueKind != JsonValueKind.Object) return null;

        string release = data.TryGetProperty("release_date", out var releaseDate) ? Text(releaseDate, "date") : "";
        var platformNames = new List<string>();
        if (data.TryGetProperty("platforms", out var platforms))
        {
            if (IsTrue(platforms, "windows")) platformNames.Add("Windows");
            if (IsTrue(platforms, "mac")) platformNames.Add("macOS");
            if (IsTrue(platforms, "linux")) platformNames.Add("Linux");
        }
        string trailer = SteamTrailers(data, appId).FirstOrDefault()?.Source.AbsoluteUri ?? "";
        return new(WebUtility.HtmlDecode(Regex.Replace(Text(data, "short_description"), "<[^>]*>", "")),
            Names(data, "genres", "description"), string.Join(", ", platformNames),
            Names(data, "developers"), Names(data, "publishers"), release, "Steam", trailer);
    }

    private static async Task<(int AppId, JsonElement Data)> SteamDetailsAsync(LibraryGame game, string title, CancellationToken token)
    {
        int? id = await CosmicArtwork.IdentifySteamAppAsync(game.MetadataIdentity, title, token).ConfigureAwait(false);
        if (id == null) return (0, default);
        using var response = await Client.GetAsync($"https://store.steampowered.com/api/appdetails?appids={id}&l=english", token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        using var body = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false));
        if (!body.RootElement.TryGetProperty(id.Value.ToString(CultureInfo.InvariantCulture), out var app) ||
            !app.TryGetProperty("data", out var data)) return (0, default);
        return (id.Value, data.Clone());
    }

    internal static async Task<SteamTrailer[]> FindSteamTrailersAsync(LibraryGame game, CancellationToken token)
    {
        var (id, data) = await SteamDetailsAsync(game, game.Name, token).ConfigureAwait(false);
        return SteamTrailers(data, id).ToArray();
    }

    private static IEnumerable<SteamTrailer> SteamTrailers(JsonElement data, int appId)
    {
        if (data.ValueKind != JsonValueKind.Object || !data.TryGetProperty("movies", out var movies) ||
            movies.ValueKind != JsonValueKind.Array) yield break;
        int number = 0;
        foreach (var movie in movies.EnumerateArray())
        {
            number++;
            string direct = "";
            if (movie.TryGetProperty("mp4", out var mp4))
            {
                direct = Text(mp4, AppConfig.Get("cosmic_trailer_quality", 720) == 1080 ? "max" : "480");
                if (string.IsNullOrWhiteSpace(direct)) direct = Text(mp4, "max");
            }
            foreach (string candidate in new[] { direct, Text(movie, "hls_h264"), Text(movie, "dash_h264"), Text(movie, "hls") })
            {
                if (!Uri.TryCreate(candidate, UriKind.Absolute, out var source) || !TrailerDownload.IsSteamVideo(source)) continue;
                string name = Text(movie, "name");
                yield return new SteamTrailer(string.IsNullOrWhiteSpace(name) ? $"Steam trailer {number}" : name, source, appId);
                break;
            }
        }
    }

    private static async Task<LibraryMetadata?> ReadIgdbAsync(string title, CancellationToken token)
    {
        if (!IgdbAvailable || string.IsNullOrWhiteSpace(title)) return null;
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.igdb.com/v4/games");
        request.Headers.Add("Client-ID", Environment.GetEnvironmentVariable("IGDB_CLIENT_ID"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Environment.GetEnvironmentVariable("IGDB_ACCESS_TOKEN"));
        string safeTitle = new(title.Where(character => !char.IsControl(character)).Take(120).ToArray());
        safeTitle = safeTitle.Replace("\\", "\\\\").Replace("\"", "\\\"");
        request.Content = new StringContent($"search \"{safeTitle}\"; fields name,summary,first_release_date,genres.name,platforms.name,involved_companies.company.name,involved_companies.developer,involved_companies.publisher,videos.video_id; limit 20;");
        using var response = await Client.SendAsync(request, token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false));
        var exact = json.RootElement.EnumerateArray().Where(item =>
            CosmicArtwork.Normalize(Text(item, "name")) == CosmicArtwork.Normalize(title)).Take(2).ToArray();
        if (exact.Length != 1) return null;
        var game = exact[0];
        string released = game.TryGetProperty("first_release_date", out var date) && date.TryGetInt64(out long epoch)
            && epoch is >= -62135596800 and <= 253402300799
            ? DateTimeOffset.FromUnixTimeSeconds(epoch).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "";
        var developers = new List<string>();
        var publishers = new List<string>();
        if (game.TryGetProperty("involved_companies", out var companies))
        foreach (var item in companies.EnumerateArray())
        {
            if (!item.TryGetProperty("company", out var company)) continue;
            if (IsTrue(item, "developer")) developers.Add(Text(company, "name"));
            if (IsTrue(item, "publisher")) publishers.Add(Text(company, "name"));
        }
        string trailer = "";
        if (game.TryGetProperty("videos", out var videos) && videos.GetArrayLength() > 0)
        {
            string video = Text(videos[0], "video_id");
            if (video.Length > 0) trailer = "https://www.youtube.com/watch?v=" + Uri.EscapeDataString(video);
        }
        return new(Text(game, "summary"), Names(game, "genres", "name"), Names(game, "platforms", "name"),
            string.Join(", ", developers.Distinct()), string.Join(", ", publishers.Distinct()), released, "IGDB", trailer);
    }

    private static string Text(JsonElement element, string key) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? "" : "";

    private static bool IsTrue(JsonElement element, string key) =>
        element.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.True;

    private static string Names(JsonElement element, string key, string? property = null)
    {
        if (!element.TryGetProperty(key, out var names) || names.ValueKind != JsonValueKind.Array) return "";
        return string.Join(", ", names.EnumerateArray().Select(item => property == null && item.ValueKind == JsonValueKind.String
            ? item.GetString() ?? "" : property != null ? Text(item, property) : "").Where(name => name.Length > 0));
    }
}
