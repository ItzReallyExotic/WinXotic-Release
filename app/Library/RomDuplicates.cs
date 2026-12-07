using System.Security.Cryptography;

namespace GHelper.Library;

internal static class RomDuplicates
{
    private static readonly HashSet<string> Images = new(StringComparer.OrdinalIgnoreCase)
    {
        ".iso", ".gcm", ".rvz", ".wia", ".wbfs", ".gcz", ".ciso", ".chd",
        ".cso", ".zso", ".pbp", ".nes", ".sfc", ".smc", ".gb", ".gbc", ".gba", ".n64", ".z64"
    };

    private sealed record Candidate(string Path)
    {
        internal byte[]? Sample;
        internal byte[]? Digest;
    }

    internal static ImportedGame[] SkipCopies(ImportedGame[] incoming, LibraryGame[] existing, CancellationToken token)
    {
        var known = existing.Select(game => game.ImportIdentity).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var bySize = new Dictionary<long, List<Candidate>>();
        foreach (var game in existing)
        {
            token.ThrowIfCancellationRequested();
            if (Length(game) is long length) Bucket(length).Add(new(game.Path));
        }

        var unique = new List<ImportedGame>();
        foreach (var item in incoming)
        {
            token.ThrowIfCancellationRequested();
            var game = item.Game;
            if (!known.Add(game.ImportIdentity)) continue;
            if (Length(game) is long length)
            {
                var candidates = Bucket(length);
                var next = new Candidate(game.Path);
                if (candidates.Any(candidate => SameContent(candidate, next, length, token))) continue;
                candidates.Add(next);
            }
            unique.Add(item);
        }
        return unique.ToArray();

        List<Candidate> Bucket(long length)
        {
            if (!bySize.TryGetValue(length, out var candidates)) bySize.Add(length, candidates = []);
            return candidates;
        }
    }

    private static long? Length(LibraryGame game)
    {
        if (game.Actions is not [{ Kind: LibraryActionKind.Emulator }] ||
            !Images.Contains(Path.GetExtension(game.Path))) return null;
        try { return new FileInfo(game.Path).Length; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    private static bool SameContent(Candidate first, Candidate second, long length, CancellationToken token)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            first.Sample ??= Sample(first.Path, length);
            second.Sample ??= Sample(second.Path, length);
            if (!first.Sample.AsSpan().SequenceEqual(second.Sample)) return false;
            first.Digest ??= Hash(first.Path, token);
            second.Digest ??= Hash(second.Path, token);
            return first.Digest.AsSpan().SequenceEqual(second.Digest);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    private static byte[] Sample(string path, long length)
    {
        int size = (int)Math.Min(length, 4096);
        var bytes = new byte[size * 3];
        using var stream = File.OpenRead(path);
        for (int i = 0; i < 3; i++)
        {
            stream.Position = (length - size) / 2 * i;
            stream.ReadExactly(bytes.AsSpan(i * size, size));
        }
        return bytes;
    }

    private static byte[] Hash(string path, CancellationToken token)
    {
        using var stream = File.OpenRead(path);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var bytes = new byte[128 * 1024];
        int count;
        while ((count = stream.Read(bytes)) > 0)
        {
            token.ThrowIfCancellationRequested();
            hash.AppendData(bytes.AsSpan(0, count));
        }
        return hash.GetHashAndReset();
    }
}
