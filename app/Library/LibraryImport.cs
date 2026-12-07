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
    private static readonly Regex DiscNumber = new(
        @"^(?<title>.+?)\s*[\(\[]\s*(?:disc|disk)\s*(?<number>[1-9]\d?)\s*[\)\]]$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    internal static EmulatorScan[] SavedScans() =>
        JsonSerializer.Deserialize<EmulatorScan[]>(AppConfig.GetString(ScanKey, "[]")) ?? [];

    internal static void SaveScan(EmulatorScan scan) => AppConfig.Set(ScanKey, JsonSerializer.Serialize(
        SavedScans().Where(item => !item.Emulator.Equals(scan.Emulator, StringComparison.OrdinalIgnoreCase) ||
            !item.RomDirectory.Equals(scan.RomDirectory, StringComparison.OrdinalIgnoreCase)).Append(scan)));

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

    internal static IEnumerable<ImportedGame> ScanRoms(EmulatorScan scan, CancellationToken ct) => ScanRoms(scan, ct, null);

    internal static IEnumerable<ImportedGame> ScanRoms(EmulatorScan scan, CancellationToken ct, IProgress<int>? progress)
    {
        var extensions = scan.Extensions.Split([';', ',', ' '], StringSplitOptions.RemoveEmptyEntries)
            .Select(ext => "." + ext.TrimStart('.')).ToHashSet(StringComparer.OrdinalIgnoreCase);
        int examined = 0;
        var files = Directory.EnumerateFiles(scan.RomDirectory, "*", Options).Where(path =>
        {
            ct.ThrowIfCancellationRequested();
            if (++examined % 100 == 0) progress?.Report(examined);
            return extensions.Contains(Path.GetExtension(path)) && EmulatorProfiles.IsGameFile(scan, path);
        }).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var discs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var cue in files.Where(path => Path.GetExtension(path).Equals(".cue", StringComparison.OrdinalIgnoreCase)))
            foreach (var line in File.ReadLines(cue))
            {
                ct.ThrowIfCancellationRequested();
                var match = Regex.Match(line, @"^\s*FILE\s+""([^""]+)""\s", RegexOptions.IgnoreCase);
                if (match.Success) AddDisc(cue, match.Groups[1].Value);
            }
        foreach (var playlist in files.Where(path => Path.GetExtension(path).Equals(".m3u", StringComparison.OrdinalIgnoreCase)))
        {
            ct.ThrowIfCancellationRequested();
            foreach (var line in File.ReadLines(playlist).Select(line => line.Trim()).Where(line => line.Length > 0 && !line.StartsWith('#')))
            {
                AddDisc(playlist, line);
            }
        }
        var bootFiles = files.Except(discs, StringComparer.OrdinalIgnoreCase).ToArray();
        var numbered = bootFiles.Select(path => (Path: path, Match: DiscNumber.Match(Path.GetFileNameWithoutExtension(path))))
            .Where(item => item.Match.Success)
            .GroupBy(item => Path.Combine(Path.GetDirectoryName(item.Path)!, item.Match.Groups["title"].Value),
                StringComparer.OrdinalIgnoreCase);
        foreach (var group in numbered)
        {
            ct.ThrowIfCancellationRequested();
            var set = group.Select(item => (item.Path, Number: int.Parse(item.Match.Groups["number"].Value)))
                .OrderBy(item => item.Number).ToArray();
            if (set.Length < 2 || set.Where((item, index) => item.Number != index + 1).Any()) continue;
            var platform = EmulatorProfiles.Platform(scan, set[0].Path);
            if (set.Any(item => EmulatorProfiles.Platform(scan, item.Path) != platform)) continue;
            foreach (var item in set) discs.Add(item.Path);
            yield return new(new LibraryGame(set[0].Path, null, Path.GetFileName(group.Key),
                set.Select(item => Launch($"Disc {item.Number}", item.Path)).ToArray()), platform);
        }
        foreach (var path in bootFiles.Where(path => !discs.Contains(path)))
        {
            ct.ThrowIfCancellationRequested();
            string title = Path.GetFileNameWithoutExtension(path);
            if (title.Equals("default", StringComparison.OrdinalIgnoreCase) || title.Equals("EBOOT", StringComparison.OrdinalIgnoreCase))
                title = Path.GetFileName(Path.GetDirectoryName(path)!);
            yield return new(new LibraryGame(path, null, title,
                [Launch(scan.Name, path)]),
                EmulatorProfiles.Platform(scan, path));
        }

        LibraryAction Launch(string name, string path) =>
            new(name, LibraryActionKind.Emulator, scan.Emulator, scan.Arguments, scan.WorkingDirectory, path);

        void AddDisc(string index, string relative)
        {
            if (Path.IsPathRooted(relative)) return;
            try
            {
                string disc = Path.GetFullPath(relative, Path.GetDirectoryName(index)!);
                if (files.Contains(disc) && !Path.GetExtension(disc).Equals(".m3u", StringComparison.OrdinalIgnoreCase)) discs.Add(disc);
            }
            catch (ArgumentException) { }
        }
    }

    internal static IEnumerable<ImportedGame> ScanSteam(CancellationToken ct)
    {
        var root = new[]
        {
            Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string,
            Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath", null) as string,
            Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Valve\Steam", "InstallPath", null) as string
        }.FirstOrDefault(path => !string.IsNullOrWhiteSpace(path) && Directory.Exists(Path.Combine(path, "steamapps")));
        if (root is null) yield break;
        var libraries = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { root };
        var appIds = new HashSet<int>();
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
            if (!int.TryParse(Field("appid"), out int id) || id <= 0 || id == 228980 || name.Length == 0 || !appIds.Add(id)) continue;
            string uri = "steam://rungameid/" + id;
            yield return new(new LibraryGame(uri, null, name, [new("Steam", LibraryActionKind.Storefront, uri)], id));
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
