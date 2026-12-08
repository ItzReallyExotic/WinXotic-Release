using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;

namespace GHelper.Library;

internal static class ExoticSaveSync
{
    internal const string Enabled = "exotic_sync_enabled";
    internal const string Paused = "exotic_sync_paused";
    internal const string Before = "exotic_sync_before";
    internal const string After = "exotic_sync_after";
    internal sealed record Mapping(string Local, string FolderId, string SharedName);
    internal sealed record Paths(string Local, string Exchange);
    private static readonly string UserData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    private static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false })
    { Timeout = TimeSpan.FromSeconds(5) };
    private static readonly SemaphoreSlim transfer = new(1);
    private static int activeGames;
    internal static bool TransferActive => transfer.CurrentCount == 0;
    internal static bool DuringGame => Volatile.Read(ref activeGames) != 0;
    internal static bool Available => AppConfig.Is(Enabled) && !AppConfig.Is(Paused);
    internal static void EnterGame() => Interlocked.Increment(ref activeGames);
    internal static void LeaveGame() => Interlocked.Decrement(ref activeGames);
    private static string Key(string path) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(path.ToUpperInvariant())));
    private static string ConfigKey(string game) => "exotic_sync_map_" + Key(game);
    internal static Mapping? Get(string game)
    {
        try { return JsonSerializer.Deserialize<Mapping>(AppConfig.GetString(ConfigKey(game), "null")); }
        catch (JsonException) { return null; }
    }

    internal static void Set(string game, Mapping? value)
    {
        if (Get(game) == value) return;
        AppConfig.Set(ConfigKey(game), JsonSerializer.Serialize(value));
        AppConfig.Set("exotic_sync_hash_" + Key(game), "");
        AppConfig.Set("exotic_sync_last_" + Key(game), "");
    }

    internal static string Last(string game) => AppConfig.GetString("exotic_sync_last_" + Key(game), "");
    private static string BackupFolder(string game) => Path.Combine(UserData, "WinXotic", "SaveBackups", Key(game));

    private static (Uri Endpoint, string Key) Connection()
    {
        var configured = Environment.GetEnvironmentVariable("STCONFDIR") ?? Environment.GetEnvironmentVariable("STHOMEDIR");
        string config = Path.Combine(configured ?? Path.Combine(UserData, "Syncthing"), "config.xml");
        if (!File.Exists(config)) throw new IOException("Syncthing configuration was not found on this device.");
        using var xml = XmlReader.Create(config, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, MaxCharactersInDocument = 4_000_000 });
        var gui = XDocument.Load(xml).Root?.Element("gui");
        string? address = gui?.Element("address")?.Value;
        string? apiKey = gui?.Element("apikey")?.Value;
        if (gui?.Attribute("enabled")?.Value == "false" || string.IsNullOrWhiteSpace(apiKey) ||
            !Uri.TryCreate("http://" + address, UriKind.Absolute, out var endpoint) ||
            !IPAddress.TryParse(endpoint.Host.Trim('[', ']'), out var ip) || !IPAddress.IsLoopback(ip) ||
            endpoint.UserInfo.Length != 0 || endpoint.AbsolutePath != "/" || endpoint.Query.Length != 0 ||
            gui?.Attribute("tls")?.Value == "true")
            throw new IOException("Save Sync requires an existing Syncthing GUI bound to loopback HTTP. The API key stays in Syncthing’s config.");
        return (endpoint, apiKey);
    }

    internal static async Task<(int Connected, int Configured)> DeviceStatusAsync(CancellationToken token)
    {
        var (endpoint, key) = Connection();
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(endpoint, "rest/system/connections"));
        request.Headers.Add("X-API-Key", key);
        using var response = await Client.SendAsync(request, token);
        response.EnsureSuccessStatusCode();
        await using var body = await response.Content.ReadAsStreamAsync(token);
        using var json = await JsonDocument.ParseAsync(body, cancellationToken: token);
        return CountDevices(json.RootElement);
    }

    internal static (int Connected, int Configured) CountDevices(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("connections", out var devices) ||
            devices.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Syncthing returned invalid connection status.");
        int online = 0, total = 0;
        foreach (var device in devices.EnumerateObject())
        {
            if (device.Value.ValueKind != JsonValueKind.Object ||
                !device.Value.TryGetProperty("connected", out var status) ||
                status.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) continue;
            total++;
            if (status.ValueKind == JsonValueKind.True) online++;
        }
        return (online, total);
    }
    internal static async Task<Paths> ResolveAsync(Mapping mapping, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(mapping.FolderId) || mapping.FolderId.Length > 64 ||
            string.IsNullOrWhiteSpace(mapping.SharedName) || mapping.SharedName.Length > 120 ||
            Path.GetFileName(mapping.SharedName) != mapping.SharedName || mapping.SharedName is "." or ".." ||
            mapping.SharedName.EndsWith('.') || mapping.SharedName.EndsWith(' ') ||
            mapping.SharedName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || !Path.IsPathFullyQualified(mapping.Local))
            throw new InvalidDataException("Choose a local save file, a Syncthing folder ID, and a simple shared filename.");
        var (endpoint, key) = Connection();
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(endpoint, "rest/config/folders/" + Uri.EscapeDataString(mapping.FolderId)));
        request.Headers.Add("X-API-Key", key);
        using var response = await Client.SendAsync(request, token);
        if (!response.IsSuccessStatusCode) throw new IOException("Syncthing could not verify the selected folder. Check the running service and folder ID.");
        await using var body = await response.Content.ReadAsStreamAsync(token);
        using var json = await JsonDocument.ParseAsync(body, cancellationToken: token);
        var folder = json.RootElement;
        if (folder.GetProperty("type").GetString() != "sendreceive" || folder.GetProperty("paused").GetBoolean() ||
            !folder.TryGetProperty("devices", out var devices) || devices.GetArrayLength() < 2)
            throw new IOException("Use an active send-and-receive folder already shared with a device you authorized in Syncthing.");
        var shared = folder.GetProperty("path").GetString();
        if (shared == null || !Path.IsPathFullyQualified(shared) || !Directory.Exists(shared))
            throw new IOException("The Syncthing folder is unavailable.");
        shared = Path.GetFullPath(shared);
        string local = Path.GetFullPath(mapping.Local);
        if (local.StartsWith(Path.TrimEndingDirectorySeparator(shared) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Select a save outside the Syncthing folder so the game never sees a live remote file change.");
        return new Paths(local, Path.Combine(shared, "WinXoticSaves", mapping.SharedName));
    }

    private static async Task VerifyIndexedSaveAsync(Mapping mapping, CancellationToken token)
    {
        var (endpoint, key) = Connection();
        string query = "rest/db/file?folder=" + Uri.EscapeDataString(mapping.FolderId) +
            "&file=" + Uri.EscapeDataString("WinXoticSaves/" + mapping.SharedName);
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(endpoint, query));
        request.Headers.Add("X-API-Key", key);
        using var response = await Client.SendAsync(request, token);
        if (response.StatusCode == HttpStatusCode.NotFound) return;
        if (!response.IsSuccessStatusCode) throw new IOException("Syncthing could not verify the shared save version.");
        await using var body = await response.Content.ReadAsStreamAsync(token);
        using var json = await JsonDocument.ParseAsync(body, cancellationToken: token);
        var data = json.RootElement;
        if (!data.TryGetProperty("global", out var global) || global.ValueKind == JsonValueKind.Null) return;
        if (!data.TryGetProperty("local", out var local) || local.ValueKind != JsonValueKind.Object ||
            !local.TryGetProperty("version", out var localVersion) || !global.TryGetProperty("version", out var globalVersion) ||
            !JsonElement.DeepEquals(localVersion, globalVersion))
            throw new IOException("Syncthing has a pending shared save update. Wait for it to finish or play using the local save.");
    }
    internal static async Task WaitForSaveWritesAsync(string path, CancellationToken token)
    {
        var previous = ReadStamp(path);
        int stable = 0;
        for (int attempt = 0; attempt < 12; attempt++)
        {
            await Task.Delay(250, token);
            var current = ReadStamp(path);
            stable = current == previous ? stable + 1 : 0;
            if (stable >= 4)
            {
                try
                {
                    using var file = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                    if (ReadStamp(path) == current) return;
                }
                catch (FileNotFoundException) when (current == null) { return; }
                catch (DirectoryNotFoundException) when (current == null) { return; }
                catch (IOException) { stable = 0; }
            }
            previous = current;
        }
        throw new IOException("The local save is still changing or locked. Use Sync Now after writes finish.");

        static (long Length, DateTime LastWrite)? ReadStamp(string file)
        {
            var info = new FileInfo(file);
            return info.Exists ? (info.Length, info.LastWriteTimeUtc) : null;
        }
    }

    internal static async Task<string> SyncAsync(string game, CancellationToken token, bool preferLocal = false, bool preferRemote = false, bool snapshotLocal = false)
    {
        if (!Available || Get(game) is not { } mapping) return "Save Sync is disabled, paused, or unconfigured.";
        if (DuringGame) throw new InvalidOperationException("Close the game before changing save files.");
        await transfer.WaitAsync(token);
        try
        {
            if (DuringGame || !Available) throw new InvalidOperationException("Save transfers are paused or a game is running.");
            var paths = await ResolveAsync(mapping, token);
            await VerifyIndexedSaveAsync(mapping, token);
            string hashKey = "exotic_sync_hash_" + Key(game);
            var hash = await Task.Run(() =>
            {
                var backup = BackupFolder(game);
                if (snapshotLocal)
                {
                    ValidatePath(paths.Local);
                    if (Hash(paths.Local) is { } local) Backup(paths.Local, backup, local, token);
                }
                return Reconcile(paths, backup, AppConfig.GetString(hashKey, ""), preferLocal, preferRemote, token);
            }, token);
            AppConfig.Set(hashKey, hash);
            AppConfig.Set("exotic_sync_last_" + Key(game), DateTimeOffset.UtcNow.ToString("O"));
            return "Save matched with the local Syncthing folder. Syncthing handles delivery to the paired device.";
        }
        finally { transfer.Release(); }
    }

    internal static string Reconcile(Paths paths, string backup, string baseline, bool preferLocal, bool preferRemote, CancellationToken token)
    {
        ValidatePath(paths.Local);
        ValidatePath(paths.Exchange);
        string exchangeFolder = Path.GetDirectoryName(paths.Exchange)!;
        if (Directory.Exists(exchangeFolder) && Directory.EnumerateFiles(exchangeFolder,
                Path.GetFileNameWithoutExtension(paths.Exchange) + ".sync-conflict-*").Any())
            throw new IOException("Syncthing has a conflict copy for this save. Resolve it in Syncthing before continuing.");
        string? local = Hash(paths.Local), remote = Hash(paths.Exchange);
        if (local == null && remote == null) throw new IOException("No save file exists yet. Play once and make a save.");
        if (local == remote) return local!;
        if (local == null && preferLocal || remote == null && preferRemote)
            throw new IOException("The requested source save does not exist.");
        bool localChanged = local != null && local != baseline;
        bool remoteChanged = remote != null && remote != baseline;
        if (localChanged && remoteChanged && !preferLocal && !preferRemote)
            throw new IOException("Both saves changed. Choose which version to keep. Both files remain available.");
        bool send = preferLocal || (!preferRemote && (remote == null || localChanged));
        string from = send ? paths.Local : paths.Exchange;
        string to = send ? paths.Exchange : paths.Local;
        string digest = (send ? local : remote)!;
        string? previous = send ? remote : local;
        if (previous != null) Backup(to, backup, previous, token);
        if (preferLocal || preferRemote) Backup(from, backup, digest, token);
        Replace(from, to, digest, previous, token);
        return digest;
    }

    private static void ValidatePath(string path)
    {
        for (string? current = path; current != null; current = Path.GetDirectoryName(current))
        {
            if (!Path.Exists(current)) continue;
            if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Save Sync does not follow junctions or symbolic links.");
        }
    }

    private static string? Hash(string path)
    {
        if (!File.Exists(path)) return null;
        using var input = File.OpenRead(path);
        if (input.Length > 128L * 1024 * 1024) throw new IOException("Save files must be 128 MiB or smaller.");
        return Convert.ToHexString(SHA256.HashData(input));
    }

    private static void Backup(string file, string folder, string digest, CancellationToken token)
    {
        string snapshot = Path.Combine(folder, digest + ".save");
        if (Hash(snapshot) == digest) return;
        Replace(file, snapshot, digest, Hash(snapshot), token);
    }

    private static void Replace(string source, string target, string digest, string? previous, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        string directory = Path.GetDirectoryName(target)!;
        Directory.CreateDirectory(directory);
        string temporary = Path.Combine(directory, ".syncthing." + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            File.Copy(source, temporary);
            if (Hash(temporary) != digest || Hash(target) != previous)
                throw new IOException("A save changed during the transfer. The current files were preserved. Try again.");
            token.ThrowIfCancellationRequested();
            if (previous == null) File.Move(temporary, target);
            else File.Replace(temporary, target, null);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    internal static string[] Backups(string game)
    {
        string folder = BackupFolder(game);
        return Directory.Exists(folder) ? Directory.GetFiles(folder, "*.save").OrderByDescending(File.GetLastWriteTimeUtc).ToArray() : [];
    }

    internal static async Task RestoreAsync(string game, string snapshot, CancellationToken token)
    {
        if (DuringGame || Get(game) is not { } mapping || !Backups(game).Contains(snapshot, StringComparer.OrdinalIgnoreCase))
            throw new IOException("Close the game and choose one of its WinXotic backups.");
        await transfer.WaitAsync(token);
        try
        {
            if (DuringGame) throw new IOException("Close the game before restoring a backup.");
            await Task.Run(() =>
            {
                ValidatePath(mapping.Local);
                string digest = Path.GetFileNameWithoutExtension(snapshot);
                string? previous = Hash(mapping.Local);
                if (previous != null) Backup(mapping.Local, BackupFolder(game), previous, token);
                Replace(snapshot, mapping.Local, digest, previous, token);
            }, token);
        }
        finally { transfer.Release(); }
    }
}
