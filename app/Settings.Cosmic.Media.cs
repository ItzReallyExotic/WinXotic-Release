using GHelper.Library;
using GHelper.UI;
using System.Diagnostics;
using Windows.Media.Control;

namespace GHelper;

public partial class SettingsForm
{
    private LibraryMediaQueue? backgroundMedia;

    private void AddCosmicSettings()
    {
        var catalog = new GameLibrary();
        backgroundMedia = new LibraryMediaQueue(catalog,
            message => fullscreenLibrary?.ShowMediaStatus(message),
            path => fullscreenLibrary?.RefreshMedia(path));
        Disposed += (_, _) => backgroundMedia.Dispose();
        // Defer the first catalog snapshot until the startup message loop is running.
        var start = new System.Windows.Forms.Timer { Interval = 1000 };
        start.Tick += (_, _) =>
        {
            start.Dispose();
            if (AppConfig.IsNotFalse("cosmic_trailer_auto_download") && !AppConfig.Is("cosmic_trailer_backfill_v4"))
            {
                backgroundMedia.Enqueue(catalog.Games().OrderByDescending(game => File.Exists(catalog.Get(game.Path).Metadata?.LocalVideo)),
                    false, true, start: false, micro: true);
                AppConfig.Set("cosmic_trailer_backfill_v4", 1);
            }
            backgroundMedia.ResumeWork();
        };
        start.Start();
        AddCosmicAction(HudPage.Settings, HudGlyph.Settings, "Customize sidebar", EditSidebarLayout);
        AddCosmicAction(HudPage.Settings, HudGlyph.Settings, "Restore Default Sidebar Layout", RestoreDefaultSidebarLayout);
        var overlayInGames = new CheckBox { Text = "Limit hardware overlay to games", AutoSize = true, Checked = AppConfig.IsOverlayGameOnly() };
        overlayInGames.CheckedChanged += (_, _) =>
        {
            if (overlayInGames.Checked != AppConfig.IsOverlayGameOnly()) ToggleOverlayGameOnly();
        };
        var alwaysOnTop = new CheckBox { Text = "Always on Top", AutoSize = true, Checked = AppConfig.IsNotFalse(HudAlwaysOnTopKey) };
        alwaysOnTop.CheckedChanged += (_, _) =>
        {
            AppConfig.Set(HudAlwaysOnTopKey, alwaysOnTop.Checked ? 1 : 0);
            RefreshHudTopMost();
        };
        AddHudSection(CosmicStack(alwaysOnTop, overlayInGames), HudPage.Settings, HudGlyph.Settings, "HUD and overlay");

        var spotify = new CheckBox { Text = "Show Spotify widget", AutoSize = true, Checked = AppConfig.IsNotFalse("cosmic_spotify_widget") };
        spotify.CheckedChanged += (_, _) =>
        {
            AppConfig.Set("cosmic_spotify_widget", spotify.Checked ? 1 : 0);
            QueueHudLayout();
        };
        var rescan = new CheckBox { Text = "Rescan saved ROM folders on open", AutoSize = true, Checked = AppConfig.Is("cosmic_rescan_roms") };
        rescan.CheckedChanged += (_, _) => AppConfig.Set("cosmic_rescan_roms", rescan.Checked ? 1 : 0);
        var media = CosmicControl("Media and metadata", () => LibraryTrailer.Configure(this, queue: backgroundMedia));
        var trailers = CosmicControl("Trailer Settings", () => LibraryTrailer.Configure(this, true, backgroundMedia));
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
