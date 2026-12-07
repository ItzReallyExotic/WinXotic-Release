using System.Runtime.InteropServices;
using GHelper.UI;

namespace GHelper.Library;

internal sealed class LibraryTrailer : IDisposable
{
    private readonly Panel surface;
    private readonly PictureBox fallback;
    private readonly System.Windows.Forms.Timer delay = new();
    private PlayerHost? host;
    private string? pending;

    internal LibraryTrailer(Panel surface, PictureBox fallback)
    {
        this.surface = surface;
        this.fallback = fallback;
        delay.Tick += (_, _) =>
        {
            delay.Stop();
            if (pending is { } file) Play(file);
        };
    }

    internal void Select(string? file)
    {
        Stop();
        if (AppConfig.Get("cosmic_trailer_enabled", 1) == 0 || string.IsNullOrWhiteSpace(file)) return;
        pending = file;
        delay.Interval = Math.Clamp(AppConfig.Get("cosmic_trailer_delay", 700), 100, 5000);
        delay.Start();
    }

    private void Play(string path)
    {
        if (!surface.Visible || !File.Exists(path)) return;
        var candidate = new PlayerHost { Dock = DockStyle.Fill, TabStop = false, Enabled = false };
        try
        {
            surface.Controls.Add(candidate);
            candidate.BringToFront();
            candidate.Open(path);
            host = candidate;
            fallback.Visible = false;
        }
        catch (Exception ex)
        {
            Logger.WriteLine("Library trailer player unavailable: " + ex.GetType().Name);
            candidate.Dispose();
            fallback.Visible = true;
        }
    }

    internal void Stop()
    {
        delay.Stop();
        pending = null;
        if (host != null)
        {
            host.StopPlayback();
            host.Dispose();
            host = null;
        }
        if (!fallback.IsDisposed) fallback.Visible = true;
    }

    public void Dispose()
    {
        Stop();
        delay.Dispose();
    }

    private sealed class PlayerHost() : AxHost("6BF52A52-394A-11D3-B153-00C04F79FAA6")
    {
        internal void Open(string file)
        {
            _ = Handle;
            dynamic player = GetOcx() ?? throw new InvalidOperationException("Windows Media Player is unavailable.");
            player.uiMode = "none";
            player.stretchToFit = true;
            player.settings.autoStart = true;
            player.settings.mute = AppConfig.Get("cosmic_trailer_mute", 1) == 1;
            player.settings.volume = Math.Clamp(AppConfig.Get("cosmic_trailer_volume", 15), 0, 100);
            player.settings.setMode("loop", true);
            player.URL = Path.GetFullPath(file);
            try { player.videoSettings.brightness = -Math.Clamp(AppConfig.Get("cosmic_trailer_dim", 20), 0, 70); }
            catch (Exception ex) when (ex is COMException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { }
        }

        internal void StopPlayback()
        {
            try
            {
                dynamic player = GetOcx()!;
                player.controls.stop();
                player.close();
            }
            catch (Exception ex) when (ex is COMException or InvalidOperationException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { }
        }
    }

    internal static void Configure(Form owner)
    {
        using var dialog = new RForm
        {
            Text = "Trailer playback", Icon = WinXoticBrand.AppIcon, ClientSize = new Size(405, 206),
            StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog
        };
        var enabled = new CheckBox { Text = "Autoplay cached trailers", Checked = AppConfig.Get("cosmic_trailer_enabled", 1) == 1,
            Dock = DockStyle.Top, Height = 29 };
        var muted = new CheckBox { Text = "Mute trailers", Checked = AppConfig.Get("cosmic_trailer_mute", 1) == 1,
            Dock = DockStyle.Top, Height = 29 };
        NumericUpDown Number(string label, int min, int max, int value) => new()
        { AccessibleName = label, Dock = DockStyle.Top, Minimum = min, Maximum = max, Value = Math.Clamp(value, min, max) };
        var time = Number("Selection delay in milliseconds", 100, 5000, AppConfig.Get("cosmic_trailer_delay", 700));
        var volume = Number("Trailer volume", 0, 100, AppConfig.Get("cosmic_trailer_volume", 15));
        var dim = Number("Dim percentage", 0, 70, AppConfig.Get("cosmic_trailer_dim", 20));
        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(8), ColumnCount = 2, RowCount = 5 };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 61));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 39));
        grid.Controls.Add(enabled, 0, 0);
        grid.Controls.Add(muted, 0, 1);
        foreach (var (name, control, row) in new[] { ("Selection delay (ms)", time, 2), ("Volume", volume, 3), ("Dimming", dim, 4) })
        {
            grid.Controls.Add(new Label { Text = name, Dock = DockStyle.Top, Height = 29 }, 0, row);
            grid.Controls.Add(control, 1, row);
        }
        for (int row = 0; row < 5; row++) grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 29));
        var save = new RButton { Text = "Save", DialogResult = DialogResult.OK, Dock = DockStyle.Bottom, Height = 32 };
        dialog.Controls.Add(grid);
        dialog.Controls.Add(save);
        dialog.AcceptButton = save;
        if (dialog.ShowDialog(owner) != DialogResult.OK) return;
        AppConfig.Set("cosmic_trailer_enabled", enabled.Checked ? 1 : 0);
        AppConfig.Set("cosmic_trailer_mute", muted.Checked ? 1 : 0);
        AppConfig.Set("cosmic_trailer_delay", (int)time.Value);
        AppConfig.Set("cosmic_trailer_volume", (int)volume.Value);
        AppConfig.Set("cosmic_trailer_dim", (int)dim.Value);
    }
}
