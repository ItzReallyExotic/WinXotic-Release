using GHelper.Library;
using GHelper.UI;
using System.Diagnostics;
using Windows.Media.Control;

namespace GHelper;

public partial class SettingsForm
{
    private void AddCosmicSettings()
    {
        var topmost = new CheckBox { Text = "Keep Performance HUD on top", AutoSize = true, Checked = AppConfig.Is("topmost") };
        topmost.CheckedChanged += (_, _) =>
        {
            AppConfig.Set("topmost", topmost.Checked ? 1 : 0);
            TopMost = topmost.Checked;
        };
        var overlayInGames = new CheckBox { Text = "Limit hardware overlay to games", AutoSize = true, Checked = AppConfig.IsOverlayGameOnly() };
        overlayInGames.CheckedChanged += (_, _) =>
        {
            if (overlayInGames.Checked != AppConfig.IsOverlayGameOnly()) ToggleOverlayGameOnly();
        };
        AddHudSection(CosmicStack(topmost, overlayInGames), HudPage.Settings, HudGlyph.Settings, "HUD and overlay");

        var spotify = new CheckBox { Text = "Show Spotify widget", AutoSize = true, Checked = AppConfig.IsNotFalse("cosmic_spotify_widget") };
        spotify.CheckedChanged += (_, _) =>
        {
            AppConfig.Set("cosmic_spotify_widget", spotify.Checked ? 1 : 0);
            QueueHudLayout();
        };
        var rescan = new CheckBox { Text = "Rescan saved ROM folders on open", AutoSize = true, Checked = AppConfig.Is("cosmic_rescan_roms") };
        rescan.CheckedChanged += (_, _) => AppConfig.Set("cosmic_rescan_roms", rescan.Checked ? 1 : 0);
        var media = CosmicControl("Media and metadata", () => LibraryTrailer.Configure(this));
        var trailers = CosmicControl("Trailer Settings", () => LibraryTrailer.Configure(this, true));
        AddHudSection(CosmicStack(trailers, media, rescan, spotify), HudPage.Settings, HudGlyph.Media, "Library and media");
    }

    private void AddSessionWidget(string name, string applicationId, Action open)
    {
        var track = CreateHudLabel($"Open {name} to see what's playing", 9, HudMuted);
        track.Height = HudPixels(32);
        track.AutoEllipsis = true;
        GlobalSystemMediaTransportControlsSessionManager? manager = null;
        GlobalSystemMediaTransportControlsSession? session = null;
        bool busy = false;

        var play = CreateHudLink("Play / Pause", $"{name} play or pause");
        var previous = CreateHudLink("Previous", $"{name} previous track");
        var next = CreateHudLink("Next", $"{name} next track");
        var buttonRow = new TableLayoutPanel { ColumnCount = 3, RowCount = 1, Height = HudPixels(35), Margin = Padding.Empty };
        foreach (var button in new[] { previous, play, next })
        {
            button.Enabled = false;
            button.Dock = DockStyle.Fill;
            buttonRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 3));
            buttonRow.Controls.Add(button);
        }
        var panel = CosmicStack(track, buttonRow, CosmicControl($"Open {name}", open));

        async Task RefreshAsync()
        {
            if (!panel.Visible || panel.IsDisposed || busy) return;
            busy = true;
            try
            {
                manager ??= await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
                session = manager.GetSessions().FirstOrDefault(item =>
                    item.SourceAppUserModelId.Contains(applicationId, StringComparison.OrdinalIgnoreCase));
                var info = session?.GetPlaybackInfo();
                var song = session == null ? null : await session.TryGetMediaPropertiesAsync();
                if (panel.IsDisposed || !panel.Visible) return;
                track.Text = song == null || string.IsNullOrWhiteSpace(song.Title)
                    ? $"Open {name} and play a track"
                    : string.IsNullOrWhiteSpace(song.Artist) ? song.Title : $"{song.Title} · {song.Artist}";
                play.Text = info?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing ? "Pause" : "Play";
                play.Enabled = info?.Controls.IsPlayPauseToggleEnabled == true ||
                    info?.Controls.IsPlayEnabled == true || info?.Controls.IsPauseEnabled == true;
                previous.Enabled = info?.Controls.IsPreviousEnabled == true;
                next.Enabled = info?.Controls.IsNextEnabled == true;
            }
            catch (Exception ex)
            {
                if (panel.IsDisposed) return;
                Logger.WriteLine("Media widget: " + ex.GetType().Name);
                track.Text = $"{name} playback status is unavailable";
                play.Enabled = previous.Enabled = next.Enabled = false;
            }
            finally { busy = false; }
        }

        async Task CommandAsync(Func<GlobalSystemMediaTransportControlsSession, Task<bool>> command)
        {
            if (session == null || busy) return;
            try
            {
                if (!await command(session) && !panel.IsDisposed) track.Text = $"{name} did not accept that control.";
                else await RefreshAsync();
            }
            catch (Exception ex)
            {
                Logger.WriteLine("Media widget control: " + ex.GetType().Name);
                if (!panel.IsDisposed) track.Text = $"{name} playback control is unavailable.";
            }
        }

        play.Click += async (_, _) => await CommandAsync(async item =>
            item.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing
                ? await item.TryPauseAsync() : await item.TryPlayAsync());
        previous.Click += async (_, _) => await CommandAsync(async item => await item.TrySkipPreviousAsync());
        next.Click += async (_, _) => await CommandAsync(async item => await item.TrySkipNextAsync());
        var timer = new System.Windows.Forms.Timer { Interval = 2500 };
        timer.Tick += async (_, _) => await RefreshAsync();
        panel.VisibleChanged += async (_, _) =>
        {
            timer.Enabled = panel.Visible;
            if (panel.Visible) await RefreshAsync();
        };
        panel.Disposed += (_, _) => timer.Dispose();
        AddHudSection(panel, HudPage.Media, HudGlyph.Media, name);
    }

    private void OpenSpotify()
    {
        try
        {
            Process.Start(new ProcessStartInfo("spotify:") { UseShellExecute = true });
        }
        catch (System.ComponentModel.Win32Exception)
        {
            OpenCosmicTarget("https://open.spotify.com/");
        }
    }
}
