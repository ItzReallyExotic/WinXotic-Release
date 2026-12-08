using System.Security.Cryptography;
using System.Text;
using GHelper.Display;
using GHelper.Library;
using GHelper.Mode;

namespace GHelper.Streaming;

internal sealed record PlayStationConsole(string Nickname, string Address, string Profile, int Presentation)
{
    internal LibraryGame ToLibraryGame()
    {
        _ = PlayStationBackend.StreamArguments(Nickname, Address, Profile, Presentation);
        string identity = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            Profile + "\n" + Nickname + "\n" + Address.ToLowerInvariant())));
        return new LibraryGame("playstation:" + identity, null, Nickname,
            [new("Connect to PlayStation", LibraryActionKind.PlayStation, "", Console: this)]);
    }
}

internal sealed class PlayStationDeviceLease : IDisposable
{
    private string? panel;
    private DisplayNative.DEVMODE before;
    private int originalMode = -1;
    private int appliedMode = -1;

    internal PlayStationDeviceLease(bool enabled, bool useProfile = true)
    {
        if (!enabled) return;
        int profile = AppConfig.Get("exotic_ps_performance_profile", -1);
        if (useProfile && AppConfig.Is("exotic_ps_auto_performance") && Program.modeControl != null &&
            Modes.GetDictonary().ContainsKey(profile) && profile != Modes.GetCurrent())
        {
            originalMode = Modes.GetCurrent();
            Program.modeControl.SetPerformanceMode(profile);
            if (Modes.GetCurrent() == profile) appliedMode = profile;
        }
        if (!AppConfig.Is("exotic_ps_match_refresh") || ScreenNative.IsExternalDisplayConnected()) return;
        string? display = ScreenNative.FindLaptopScreen();
        if (display != null && CosmicDisplayModes.TryPreviewRefresh(display, 60, out before)) panel = display;
    }

    public void Dispose()
    {
        string? display = panel;
        panel = null;
        bool restoreDisplay = display != null && CosmicDisplayModes.IsCurrentMode(display, before, 60);
        int mode = originalMode;
        originalMode = -1;
        if (mode >= 0 && appliedMode >= 0 && Modes.GetCurrent() == appliedMode)
            Program.modeControl.SetPerformanceMode(mode);
        // Restore the display only when the session still owns the temporary mode.
        if (restoreDisplay && display != null && CosmicDisplayModes.IsCurrentMode(display, before, 60))
            CosmicDisplayModes.RestoreResolution(display, before);
    }
}
