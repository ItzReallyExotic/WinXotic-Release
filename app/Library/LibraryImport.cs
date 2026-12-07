using Microsoft.Win32;
using System.Text.Json;
using System.Text.RegularExpressions;
using GHelper.UI;

namespace GHelper.Library;

internal sealed record ImportedGame(LibraryGame Game, string Platform = "Windows", LibraryMetadata? Metadata = null,
    IReadOnlyDictionary<CosmicArtwork.Kind, string>? Artwork = null, string? TrailerFile = null)
{
    public override string ToString() => $"{Game.Name} · {Platform}";
}

internal sealed record EmulatorScan(string Name, string Emulator, string WorkingDirectory, string Arguments,
    string Extensions, string Platform, string RomDirectory)
{
    public override string ToString() => Name;
}

internal static class LibraryImport
{
    private const string ScanKey = "phase4_emulator_scans";

    internal static EmulatorScan[] SavedScans() =>
        JsonSerializer.Deserialize<EmulatorScan[]>(AppConfig.GetString(ScanKey, "[]")) ?? [];

    internal static void SaveScan(EmulatorScan scan) => AppConfig.Set(ScanKey, JsonSerializer.Serialize(
        SavedScans().Where(item => !item.Name.Equals(scan.Name, StringComparison.OrdinalIgnoreCase)).Append(scan)));

    private static readonly EnumerationOptions Options = new()
    { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };

    internal static IEnumerable<ImportedGame> ScanExecutables(string root, CancellationToken ct)
    {
        foreach (var path in Directory.EnumerateFiles(root, "*", Options))
        {
            ct.ThrowIfCancellationRequested();
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext is ".exe" or ".lnk")
                yield return new(new LibraryGame(path, null, Path.GetFileNameWithoutExtension(path),
                    [new("Play", ext == ".lnk" ? LibraryActionKind.Shortcut : LibraryActionKind.Executable, path)]));
        }
    }

    internal static IEnumerable<ImportedGame> ScanRoms(EmulatorScan scan, CancellationToken ct)
    {
        var extensions = scan.Extensions.Split([';', ',', ' '], StringSplitOptions.RemoveEmptyEntries)
            .Select(ext => "." + ext.TrimStart('.')).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var files = Directory.EnumerateFiles(scan.RomDirectory, "*", Options).Where(path =>
        {
            ct.ThrowIfCancellationRequested();
            return extensions.Contains(Path.GetExtension(path));
        }).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var discs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var playlist in files.Where(path => Path.GetExtension(path).Equals(".m3u", StringComparison.OrdinalIgnoreCase)))
        {
            ct.ThrowIfCancellationRequested();
            foreach (var line in File.ReadLines(playlist).Select(line => line.Trim()).Where(line => line.Length > 0 && !line.StartsWith('#')))
            {
                if (Path.IsPathRooted(line)) continue;
                var disc = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(playlist)!, line));
                if (files.Contains(disc) && !Path.GetExtension(disc).Equals(".m3u", StringComparison.OrdinalIgnoreCase)) discs.Add(disc);
            }
        }
        foreach (var path in files.Except(discs, StringComparer.OrdinalIgnoreCase))
        {
            ct.ThrowIfCancellationRequested();
            yield return new(new LibraryGame(path, null, Path.GetFileNameWithoutExtension(path),
                [new(scan.Name, LibraryActionKind.Emulator, scan.Emulator, scan.Arguments, scan.WorkingDirectory, path)]), scan.Platform);
        }
    }

    internal static IEnumerable<ImportedGame> ScanSteam(CancellationToken ct)
    {
        if (Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) is not string root) yield break;
        var libraries = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { root };
        string list = Path.Combine(root, "steamapps", "libraryfolders.vdf");
        if (File.Exists(list))
            foreach (Match match in Regex.Matches(File.ReadAllText(list), """" "path"\s*"([^"]+)" """".Trim()))
                libraries.Add(match.Groups[1].Value.Replace(@"\\", @"\"));
        foreach (var directory in libraries.Select(path => Path.Combine(path, "steamapps")).Where(Directory.Exists))
        foreach (var entry in Directory.EnumerateFiles(directory, "appmanifest_*.acf"))
        {
            ct.ThrowIfCancellationRequested();
            string manifest = File.ReadAllText(entry);
            string Field(string key) => Regex.Match(manifest, $"\"{key}\"\\s*\"([^\"]+)\"").Groups[1].Value;
            string name = Field("name");
            if (!uint.TryParse(Field("appid"), out uint id) || name.Length == 0) continue;
            string uri = "steam://rungameid/" + id;
            yield return new(new LibraryGame(uri, null, name, [new("Steam", LibraryActionKind.Storefront, uri)]));
        }
    }

    internal static IEnumerable<ImportedGame> ReadPlayniteExport(string path, CancellationToken ct)
    {
        using var stream = File.OpenRead(path);
        using var json = JsonDocument.Parse(stream);
        var root = json.RootElement;
        var games = root.ValueKind == JsonValueKind.Array ? root : root.GetProperty("Games");
        foreach (var game in games.EnumerateArray())
        {
            ct.ThrowIfCancellationRequested();
            string name = Value(game, "Name");
            var actions = new List<LibraryAction>();
            if (game.TryGetProperty("GameActions", out var list) && list.ValueKind == JsonValueKind.Array)
            foreach (var item in list.EnumerateArray())
            {
                if (item.TryGetProperty("IsPlayAction", out var play) && play.ValueKind == JsonValueKind.False) continue;
                string target = Value(item, "Path");
                string install = Value(game, "InstallDirectory");
                if (install.Length > 0)
                    target = target.Replace("{InstallDir}", install, StringComparison.OrdinalIgnoreCase);
                string rom = Value(item, "Rom");
                var kind = Path.IsPathFullyQualified(rom) && !string.IsNullOrWhiteSpace(rom) ? LibraryActionKind.Emulator :
                    Uri.TryCreate(target, UriKind.Absolute, out var url) &&
                    url.Scheme is "steam" or "com.epicgames.launcher" or "goggalaxy" or "ms-xbox" ? LibraryActionKind.Storefront :
                    Path.IsPathFullyQualified(target) && Path.GetExtension(target).Equals(".lnk", StringComparison.OrdinalIgnoreCase)
                        ? LibraryActionKind.Shortcut : LibraryActionKind.Executable;
                if (kind is LibraryActionKind.Executable or LibraryActionKind.Emulator && (!Path.IsPathFullyQualified(target) ||
                    !Path.GetExtension(target).Equals(".exe", StringComparison.OrdinalIgnoreCase))) continue;
                string actionName = Value(item, "Name");
                string working = Value(item, "WorkingDir");
                if (install.Length > 0)
                    working = working.Replace("{InstallDir}", install, StringComparison.OrdinalIgnoreCase);
                actions.Add(new(actionName.Length == 0 ? "Play" : actionName, kind, target, Value(item, "Arguments"), working, rom));
            }
            if (actions.Count == 0) continue;
            string platform = Value(game, "Platform");
            var metadata = new LibraryMetadata(Description: Value(game, "Description"), Genres: Value(game, "Genres"),
                Platforms: platform, Developers: Value(game, "Developers"), Publishers: Value(game, "Publishers"),
                Released: Value(game, "ReleaseDate"), Source: "Playnite export");
            string identity = Guid.TryParse(Value(game, "Id"), out var guid) ? $"playnite:{guid:D}" :
                actions[0].Kind == LibraryActionKind.Emulator ? actions[0].Rom : actions[0].Target;
            var artwork = new Dictionary<CosmicArtwork.Kind, string>();
            AddArtwork(CosmicArtwork.Kind.Cover, "CoverImage");
            AddArtwork(CosmicArtwork.Kind.Banner, "BackgroundImage");
            AddArtwork(CosmicArtwork.Kind.Logo, "Logo");
            yield return new(new LibraryGame(identity, null, name, actions.ToArray()),
                platform.Length == 0 ? "Windows" : platform, metadata, artwork, ResolveSidecar(Value(game, "TrailerFile")));

            void AddArtwork(CosmicArtwork.Kind kind, string field)
            {
                if (ResolveSidecar(Value(game, field)) is { } file) artwork[kind] = file;
            }
        }

        static string Value(JsonElement item, string key) => item.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? "" : "";

        string? ResolveSidecar(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || Path.IsPathRooted(value)) return null;
            string directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
            string resolved = Path.GetFullPath(value, directory);
            string relative = Path.GetRelativePath(directory, resolved);
            if (relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) ||
                Path.IsPathRooted(relative) || !File.Exists(resolved)) return null;
            return resolved;
        }
    }
}
