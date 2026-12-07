using System.Diagnostics;

namespace GHelper.Library;

internal static class EmulatorProfiles
{
    internal static EmulatorScan Detect(string emulator, string romDirectory)
    {
        var version = FileVersionInfo.GetVersionInfo(emulator);
        string[] identifiers = [Path.GetFileNameWithoutExtension(emulator), Path.GetFileNameWithoutExtension(version.OriginalFilename) ?? "",
            version.ProductName ?? ""];
        bool Matches(params string[] names) => identifiers.Any(id => names.Contains(id, StringComparer.OrdinalIgnoreCase));

        if (Matches("Dolphin", "Dolphin Emulator"))
            return Profile("Dolphin", "-b -e {rom}", "iso gcm rvz wia wbfs gcz ciso", "GameCube / Wii");
        if (Matches("pcsx2", "pcsx2-qt", "PCSX2 Emulator"))
            return Profile("PCSX2", "-batch -- {rom}", "iso chd cso zso bin cue gz", "PlayStation 2");
        if (Matches("PPSSPP", "PPSSPPWindows", "PPSSPPWindows64"))
            return Profile("PPSSPP", "{rom}", "iso cso chd pbp", "PlayStation Portable");
        if (Matches("xenia", "xenia_canary", "Xenia Canary"))
            return Profile("Xenia", "{rom}", "iso xex", "Xbox 360");
        throw new InvalidOperationException("WinXotic could not identify this emulator. Use Advanced emulator setup to enter its supported formats and launch arguments.");

        EmulatorScan Profile(string name, string arguments, string extensions, string platform) =>
            new(name, emulator, Path.GetDirectoryName(emulator)!, arguments, extensions, platform, romDirectory);
    }

    internal static bool IsGameFile(EmulatorScan scan, string path)
    {
        string file = Path.GetFileName(path);
        return scan.Name switch
        {
            "Xenia" when Path.GetExtension(path).Equals(".xex", StringComparison.OrdinalIgnoreCase) =>
                file.Equals("default.xex", StringComparison.OrdinalIgnoreCase),
            "PPSSPP" when Path.GetExtension(path).Equals(".pbp", StringComparison.OrdinalIgnoreCase) =>
                !file.Equals("UPDATE.PBP", StringComparison.OrdinalIgnoreCase),
            _ => true
        };
    }

    internal static string Platform(EmulatorScan scan, string path)
    {
        if (scan.Platform != "GameCube / Wii") return scan.Platform;
        string extension = Path.GetExtension(path).ToLowerInvariant();
        if (extension == ".wbfs") return "Wii";
        if (extension is not (".iso" or ".gcm" or ".rvz" or ".wia")) return scan.Platform;
        try
        {
            using var stream = File.OpenRead(path);
            Span<byte> header = stackalloc byte[120];
            int count = stream.ReadAtLeast(header, header.Length, throwOnEndOfStream: false);
            int offset = extension is ".rvz" or ".wia" ? 0x58 : 0;
            if (count >= offset + 32)
            {
                if (header.Slice(offset + 0x18, 4).SequenceEqual(new byte[] { 0x5D, 0x1C, 0x9E, 0xA3 })) return "Wii";
                if (header.Slice(offset + 0x1C, 4).SequenceEqual(new byte[] { 0xC2, 0x33, 0x9F, 0x3D })) return "GameCube";
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return scan.Platform;
    }
}
