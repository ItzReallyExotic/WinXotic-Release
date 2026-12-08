using System.Runtime.InteropServices;

namespace GHelper.Library;

internal sealed partial class CosmicLibraryForm
{
    private Control[] trailerLayers = [];
    private bool editingTrailerSettings;
    private bool trailersPaused;

    private void RefreshSelectedTrailer()
    {
        if (closing || IsDisposed || !Visible || launching || editingTrailerSettings || trailersPaused ||
            consolePrompt.Visible || heroArt.ShowAmbientOnly || Current is not { } game ||
            (fullscreenBrowsing && AppConfig.Is("cosmic_console_low_power"))) return;
        if (!ContainsFocus && AppConfig.IsNotFalse("cosmic_trailer_stop_inactive")) return;
        var metadata = library.Get(game.Path).Metadata;
        string? micro = File.Exists(metadata?.LocalMicroVideo) ? metadata.LocalMicroVideo : null;
        string? full = metadata?.LocalVideo;
        switch (AppConfig.Get("cosmic_trailer_presentation", 0))
        {
            case 1: trailer.Select(micro, micro: true); break;
            case 2: trailer.Select(micro ?? full, micro: micro != null, next: micro != null && File.Exists(full) ? full : null); break;
            case 3: trailer.Stop(); break;
            default: trailer.Select(full); break;
        }
    }
    private void ToggleTrailerPlayback()
    {
        if (trailer.HasRequest)
        {
            trailersPaused = true;
            trailer.Stop();
        }
        else if (Current is { } current)
        {
            trailersPaused = false;
            trailer.PlaySelected(library.Get(current.Path).Metadata?.LocalVideo);
        }
        UpdateTrailerAction();
    }

    private void UpdateTrailerAction()
    {
        if (closing || trailerAction.IsDisposed) return;
        trailerAction.Enabled = Current is { } current && File.Exists(library.Get(current.Path).Metadata?.LocalVideo);
        string label = trailer.HasRequest ? "Stop trailer" : trailersPaused ? "Resume trailers" : "Play trailer";
        trailerAction.Text = trailerAction.AccessibleName = label;
    }

    private void OpenMediaSettings(bool trailerTab)
    {
        editingTrailerSettings = true;
        RestoreBrowsing(false);
        trailer.Stop();
        try { LibraryTrailer.Configure(this, trailerTab, media, Current, SearchTrailersAsync, SearchYouTubeAsync); }
        finally
        {
            editingTrailerSettings = false;
            if (!closing && !IsDisposed)
            {
                trailer.Stop();
                ApplyTrailerLayerOpacity();
                Select(selected, false);
                RestoreBrowsing(true);
            }
        }
    }

    private Panel actionBar = null!;
    private void ApplyTrailerLayerOpacity()
    {
        const int extendedStyle = -20;
        const int layered = 0x80000;
        double opacity = CosmicAppearance.Value("library") * Math.Clamp(AppConfig.Get("cosmic_trailer_panels", 90), 75, 100) / 100d -
            (UseConsoleLayout ? 8 + 14 * cinematicProgress : 27 * cinematicProgress);
        byte alpha = CosmicAppearance.LayerAlpha(Math.Clamp(opacity, 40, 100));
        if (actionBar != null)
            GHelper.UI.ScreenNavigation.SetSurfaceOpacity(actionBar, CosmicAppearance.LayerAlpha(
                Math.Clamp(CosmicAppearance.Value("actions") - 22 * cinematicProgress, 48, 100)));
        foreach (var layer in trailerLayers)
        {
            if (!layer.IsHandleCreated || layer.IsDisposed) continue;
            nint hwnd = layer.Handle;
            nint style = GetWindowLongPtr(hwnd, extendedStyle);
            if ((style & layered) == 0) SetWindowLongPtr(hwnd, extendedStyle, style | layered);
            SetLayeredWindowAttributes(hwnd, 0, alpha, 2);
        }
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern nint GetWindowLongPtr(nint window, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern nint SetWindowLongPtr(nint window, int index, nint value);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetLayeredWindowAttributes(nint window, uint colorKey, byte alpha, uint flags);
}
