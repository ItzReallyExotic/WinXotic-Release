using System.Text.Json;

namespace GHelper.Library;

internal sealed record LibraryGame(string Path, int? Profile, string? Title, LibraryAction[]? Actions = null, int? SteamAppId = null, string? RecompVersion = null, string? StoreIdentity = null)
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
            if (!string.IsNullOrWhiteSpace(StoreIdentity)) return StoreIdentity;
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
    public DateTimeOffset? LastEnrichmentCheck { get; init; }
    public string? EnrichmentResult { get; init; }
}

internal sealed class GameLibrary
{
    private const string LegacyKey = "cosmic_games";
    private const string StateKey = "phase4_library_state";
    private const string CatalogKey = "phase4_library_catalog";
    internal static readonly object CatalogGate = new();
    private static readonly object CacheGate = new();
    private static readonly object StateGate = new();
    private static Dictionary<string, LibraryGameState> state = new(StringComparer.OrdinalIgnoreCase);
    private static string? cachedState;
    private static string? cachedCatalog;
    private static string? cachedLegacy;
    private static LibraryGame[] games = [];
    private static LibraryGame[] catalogGames = [];

    private static void RefreshState()
    {
        string current = AppConfig.GetString(StateKey, "{}");
        if (current == cachedState) return;
        var loaded = JsonSerializer.Deserialize<Dictionary<string, LibraryGameState>>(current);
        state.Clear();
        foreach (var (path, item) in loaded ?? []) state[path] = item;
        cachedState = current;
    }
    private static List<LibraryGame> Deserialize(string value) =>
        JsonSerializer.Deserialize<List<LibraryGame>>(value) ?? [];

    private static List<LibraryGame> Read(string key) => Deserialize(AppConfig.GetString(key, "[]"));

    internal IReadOnlyList<LibraryGame> Games()
    {
        lock (CacheGate)
        {
            string catalog = AppConfig.GetString(CatalogKey, "[]");
            string legacy = AppConfig.GetString(LegacyKey, "[]");
            if (catalog == cachedCatalog && legacy == cachedLegacy) return games;
            if (catalog != cachedCatalog) catalogGames = Deserialize(catalog).ToArray();
            games = catalogGames.Concat(Deserialize(legacy)).Where(game => !string.IsNullOrWhiteSpace(game.Path))
                .DistinctBy(game => game.ImportIdentity, StringComparer.OrdinalIgnoreCase).ToArray();
            cachedCatalog = catalog;
            cachedLegacy = legacy;
            return games;
        }
    }

    internal LibraryGameState Get(string path)
    {
        lock (StateGate)
        {
            RefreshState();
            return state.GetValueOrDefault(path) ?? new();
        }
    }

    internal void Save(string path, LibraryGameState item)
    {
        lock (CatalogGate)
        {
            lock (StateGate)
            {
                RefreshState();
                state[path] = item;
                cachedState = JsonSerializer.Serialize(state);
                AppConfig.Set(StateKey, cachedState);
            }
        }
    }

    internal void MarkPlayed(string path, TimeSpan elapsed)
    {
        lock (CatalogGate)
        {
            var previous = Get(path);
            Save(path, previous with { LastPlayed = DateTimeOffset.Now,
                PlayedSeconds = previous.PlayedSeconds + Math.Max(0, (long)elapsed.TotalSeconds) });
        }
    }
    internal void Add(string path)
    {
        Import([new LibraryGame(path, null, null)]);
    }

    internal IReadOnlyList<LibraryGame> Import(IEnumerable<LibraryGame> incoming)
    {
        lock (CatalogGate)
        {
            var existing = Games();
            var known = existing.Select(game => game.ImportIdentity).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var paths = existing.Select(game => game.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var imported = incoming.Where(game => !string.IsNullOrWhiteSpace(game.Path) && !known.Contains(game.ImportIdentity) && paths.Add(game.Path) && known.Add(game.ImportIdentity)).ToArray();
            if (imported.Length > 0)
                AppConfig.Set(CatalogKey, JsonSerializer.Serialize(Read(CatalogKey).Concat(imported)));
            return imported;
        }
    }

    internal IReadOnlyList<LibraryGame> CommitRomBatch(IReadOnlyList<ImportedGame> incoming, EmulatorScan? scan)
    {
        lock (CatalogGate)
        {
            string legacyAtStart = AppConfig.GetString(LegacyKey, "[]");
            var existing = Games();
            var known = existing.Select(game => game.ImportIdentity).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var paths = existing.Select(game => game.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var added = incoming.Where(item => paths.Add(item.Game.Path) && known.Add(item.Game.ImportIdentity)).ToArray();
            if (added.Length == 0 && scan == null) return [];

            Dictionary<string, LibraryGameState> nextState;
            lock (StateGate)
            {
                RefreshState();
                nextState = new(state, StringComparer.OrdinalIgnoreCase);
            }
            foreach (var item in added)
            {
                var previous = nextState.GetValueOrDefault(item.Game.Path) ?? new();
                nextState[item.Game.Path] = previous with { Platform = item.Platform, Metadata = item.Metadata ?? previous.Metadata };
            }
            var changes = new Dictionary<string, string>();
            var nextCatalog = catalogGames;
            if (added.Length > 0)
            {
                nextCatalog = [.. catalogGames, .. added.Select(item => item.Game)];
                changes[CatalogKey] = JsonSerializer.Serialize(nextCatalog);
                changes[StateKey] = JsonSerializer.Serialize(nextState);
            }
            if (scan != null) changes[LibraryImport.ScanKey] = LibraryImport.MergeScan(scan);
            AppConfig.CommitStrings(changes);
            if (added.Length > 0)
            {
                lock (StateGate)
                {
                    state = nextState;
                    cachedState = changes[StateKey];
                }
                lock (CacheGate)
                {
                    catalogGames = nextCatalog;
                    games = [.. existing, .. added.Select(item => item.Game)];
                    cachedCatalog = changes[CatalogKey];
                    cachedLegacy = legacyAtStart;
                }
            }
            return added.Select(item => item.Game).ToArray();
        }
    }

    internal void UpdateTitle(string path, string title)
    {
        lock (CatalogGate)
        {
            if (Games().FirstOrDefault(game => game.Path.Equals(path, StringComparison.OrdinalIgnoreCase)) is { } game)
                Update(game with { Title = title });
        }
    }

    internal void RemoveFromCatalog(string path)
    {
        lock (CatalogGate)
        {
            AppConfig.CommitStrings(new Dictionary<string, string>
            {
                [CatalogKey] = JsonSerializer.Serialize(Read(CatalogKey).Where(Keep)),
                [LegacyKey] = JsonSerializer.Serialize(Read(LegacyKey).Where(Keep))
            });
        }
        bool Keep(LibraryGame game) => !string.Equals(game.Path, path, StringComparison.OrdinalIgnoreCase);
    }

    internal void Update(LibraryGame game)
    {
        lock (CatalogGate)
        {
            var list = Read(CatalogKey).Where(item => !item.Path.Equals(game.Path, StringComparison.OrdinalIgnoreCase)).Append(game);
            AppConfig.Set(CatalogKey, JsonSerializer.Serialize(list));
        }
    }
}
