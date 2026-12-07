using System.Text.Json;

namespace GHelper.Library;

internal sealed record LibraryGame(string Path, int? Profile, string? Title, LibraryAction[]? Actions = null, int? SteamAppId = null)
{
    public string Name => string.IsNullOrWhiteSpace(Title) ? System.IO.Path.GetFileNameWithoutExtension(Path) : Title;
    internal string MetadataIdentity => SteamIdentity is int id ? $"steam://rungameid/{id}" : Path;
    internal int? SteamIdentity
    {
        get
        {
            if (SteamAppId is > 0) return SteamAppId;
            if (!Uri.TryCreate(Path, UriKind.Absolute, out var uri) || uri.Scheme != "steam" ||
                uri.Host is not ("run" or "rungameid")) return null;
            return int.TryParse(uri.AbsolutePath.Trim('/'), out int id) && id > 0 ? id : null;
        }
    }

    internal string ImportIdentity
    {
        get
        {
            if (SteamIdentity is int id) return $"steam://rungameid/{id}";
            if (System.IO.Path.IsPathFullyQualified(Path))
            {
                try { return System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(Path)); }
                catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException) { }
            }
            return Path;
        }
    }
}

internal sealed record LibraryGameState(bool Favorite = false, string Platform = "Windows",
    DateTimeOffset? LastPlayed = null, long PlayedSeconds = 0, LibraryMetadata? Metadata = null)
{
    public string[] Collections { get; init; } = [];
}

internal sealed class GameLibrary
{
    private const string LegacyKey = "cosmic_games";
    private const string StateKey = "phase4_library_state";
    private const string CatalogKey = "phase4_library_catalog";
    private readonly Dictionary<string, LibraryGameState> state = new(StringComparer.OrdinalIgnoreCase);
    private string? cachedCatalog;
    private string? cachedLegacy;
    private LibraryGame[] games = [];

    internal GameLibrary()
    {
        foreach (var (path, item) in JsonSerializer.Deserialize<Dictionary<string, LibraryGameState>>(
            AppConfig.GetString(StateKey, "{}")) ?? [])
            state[path] = item;
    }

    private static List<LibraryGame> Deserialize(string value) =>
        JsonSerializer.Deserialize<List<LibraryGame>>(value) ?? [];

    private static List<LibraryGame> Read(string key) => Deserialize(AppConfig.GetString(key, "[]"));

    internal IReadOnlyList<LibraryGame> Games()
    {
        string catalog = AppConfig.GetString(CatalogKey, "[]");
        string legacy = AppConfig.GetString(LegacyKey, "[]");
        if (catalog == cachedCatalog && legacy == cachedLegacy) return games;
        games = Deserialize(catalog).Concat(Deserialize(legacy)).Where(game => !string.IsNullOrWhiteSpace(game.Path))
            .DistinctBy(game => game.ImportIdentity, StringComparer.OrdinalIgnoreCase).ToArray();
        cachedCatalog = catalog;
        cachedLegacy = legacy;
        return games;
    }

    internal LibraryGameState Get(string path) => state.GetValueOrDefault(path) ?? new();

    internal void Save(string path, LibraryGameState item)
    {
        state[path] = item;
        AppConfig.Set(StateKey, JsonSerializer.Serialize(state));
    }

    internal void MarkPlayed(string path, TimeSpan elapsed)
    {
        var previous = Get(path);
        Save(path, previous with { LastPlayed = DateTimeOffset.Now,
            PlayedSeconds = previous.PlayedSeconds + Math.Max(0, (long)elapsed.TotalSeconds) });
    }

    internal void Add(string path)
    {
        Import([new LibraryGame(path, null, null)]);
    }

    internal IReadOnlyList<LibraryGame> Import(IEnumerable<LibraryGame> incoming)
    {
        var known = Games().Select(game => game.ImportIdentity).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var imported = incoming.Where(game => !string.IsNullOrWhiteSpace(game.Path) && known.Add(game.ImportIdentity)).ToArray();
        if (imported.Length > 0)
            AppConfig.Set(CatalogKey, JsonSerializer.Serialize(Read(CatalogKey).Concat(imported)));
        return imported;
    }

    internal void UpdateTitle(string path, string title)
    {
        if (Games().FirstOrDefault(game => game.Path.Equals(path, StringComparison.OrdinalIgnoreCase)) is { } game)
            Update(game with { Title = title });
    }

    internal void Update(LibraryGame game)
    {
        var list = Read(CatalogKey).Where(item => !item.Path.Equals(game.Path, StringComparison.OrdinalIgnoreCase)).Append(game);
        AppConfig.Set(CatalogKey, JsonSerializer.Serialize(list));
    }
}
