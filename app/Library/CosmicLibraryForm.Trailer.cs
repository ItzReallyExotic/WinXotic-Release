using System.Runtime.InteropServices;

namespace GHelper.Library;

internal sealed partial class CosmicLibraryForm
{
    private Control[] trailerLayers = [];
    private bool editingTrailerSettings;
    private bool trailersPaused;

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
        try { LibraryTrailer.Configure(this, trailerTab); }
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

    private void ApplyTrailerLayerOpacity()
    {
        const int extendedStyle = -20;
        const int layered = 0x80000;
        double opacity = Math.Clamp(AppConfig.Get("cosmic_trailer_panels", 90), 75, 100) -
            (UseConsoleLayout ? 8 + 14 * cinematicProgress : 27 * cinematicProgress);
        byte alpha = (byte)Math.Round(opacity * 255 / 100);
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
