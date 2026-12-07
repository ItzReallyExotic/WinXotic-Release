using System.Runtime.InteropServices;
using GHelper.UI;

namespace GHelper.Library;

internal sealed class LibraryTrailer : IDisposable
{
    private readonly Panel surface;
    private readonly PictureBox fallback;
    private readonly System.Windows.Forms.Timer delay = new();
    private readonly System.Windows.Forms.Timer health = new() { Interval = 200 };
    private PlayerHost? host;
    private string? pending;
    private int startupTicks;

    internal LibraryTrailer(Panel surface, PictureBox fallback)
    {
        this.surface = surface;
        this.fallback = fallback;
        delay.Tick += (_, _) =>
        {
            delay.Stop();
            if (pending is { } file) Play(file);
        };
        health.Tick += (_, _) =>
        {
            if (host == null) { health.Stop(); return; }
            try
            {
                if (host.HasError || (!host.Playing && ++startupTicks >= 40)) Stop();
                else if (host.Playing)
                {
                    startupTicks = 0;
                    fallback.Visible = false;
                }
            }
            catch (Exception ex) when (ex is COMException or InvalidOperationException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
            {
                Stop();
            }
        };
    }

    internal void Select(string? file)
    {
        Stop();
        if (AppConfig.Get("cosmic_trailer_enabled", 1) == 0 || string.IsNullOrWhiteSpace(file)) return;
        if (AppConfig.Is("cosmic_media_save_battery") && SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Offline) return;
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
            fallback.BringToFront();
            startupTicks = 0;
            health.Start();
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
        health.Stop();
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
        health.Dispose();
    }

    private sealed class PlayerHost() : AxHost("6BF52A52-394A-11D3-B153-00C04F79FAA6")
    {
        internal bool Playing => (int)((dynamic)GetOcx()!).playState == 3;
        internal bool HasError => (int)((dynamic)GetOcx()!).Error.errorCount > 0;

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
                dynamic? player = GetOcx();
                if (player == null) return;
                player.controls.stop();
                player.close();
            }
            catch (Exception ex) when (ex is COMException or InvalidOperationException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { }
        }
    }

    internal static void Configure(Form owner)
    {
        using var dialog = new LibraryDialog
        {
            Text = "Media and metadata settings", Icon = WinXoticBrand.AppIcon, ClientSize = new Size(615, 550),
            FormBorderStyle = FormBorderStyle.Sizable
        };
        var fields = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, AutoScroll = true, Padding = new Padding(12) };
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
        var apply = new List<Action>();
        void Row(string label, Control control)
        {
            int row = fields.RowCount++;
            fields.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            fields.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new Padding(3, 8, 3, 8) }, 0, row);
            fields.Controls.Add(control, 1, row);
            control.Dock = DockStyle.Top;
            control.AccessibleName = label;
        }
        void Toggle(string label, string key, bool defaultValue = false)
        {
            var input = new CheckBox { Checked = AppConfig.Get(key, defaultValue ? 1 : 0) == 1, AutoSize = true };
            Row(label, input);
            apply.Add(() => AppConfig.Set(key, input.Checked ? 1 : 0));
        }
        void Number(string label, string key, int min, int max, int fallback)
        {
            var input = new NumericUpDown { Minimum = min, Maximum = max, Value = Math.Clamp(AppConfig.Get(key, fallback), min, max) };
            Row(label, input);
            apply.Add(() => AppConfig.Set(key, (int)input.Value));
        }

        Toggle("Automatically fill missing metadata", "cosmic_metadata_auto", true);
        Toggle("Automatically cache matched trailers", "cosmic_trailer_auto_download", true);
        Toggle("Autoplay cached trailers", "cosmic_trailer_enabled", true);
        Toggle("Mute trailers", "cosmic_trailer_mute", true);
        Number("Trailer volume", "cosmic_trailer_volume", 0, 100, 15);
        Number("Selection delay (milliseconds)", "cosmic_trailer_delay", 100, 5000, 700);
        Number("Dimming", "cosmic_trailer_dim", 0, 70, 20);
        Toggle("Pause downloads and autoplay on battery", "cosmic_media_save_battery");
        var quality = new RComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        int[] heights = [480, 720, 1080];
        quality.Items.AddRange(heights.Select(height => (object)(height + "p preferred")).ToArray());
        quality.SelectedIndex = Math.Max(0, Array.IndexOf(heights, AppConfig.Get("cosmic_trailer_quality", 720)));
        Row("Download quality", quality);
        apply.Add(() => AppConfig.Set("cosmic_trailer_quality", heights[quality.SelectedIndex]));
        var provider = new RComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        provider.Items.AddRange(["Steam first", "IGDB first"]);
        provider.SelectedIndex = AppConfig.Is("cosmic_igdb_first") ? 1 : 0;
        Row("Metadata provider priority", provider);
        apply.Add(() => AppConfig.Set("cosmic_igdb_first", provider.SelectedIndex));
        var source = new RComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        source.Items.AddRange(["Steam first", "Approved trailer links first"]);
        source.SelectedIndex = AppConfig.Is("cosmic_trailer_authorized_first") ? 1 : 0;
        Row("Trailer source priority", source);
        apply.Add(() => AppConfig.Set("cosmic_trailer_authorized_first", source.SelectedIndex));
        Number("Trailer storage limit (MB)", "cosmic_trailer_storage_mb", 512, 102400, 4096);
        var folder = new RButton { AutoSize = true, Text = "Choose folder" };
        string location = AppConfig.GetString("cosmic_trailer_storage", "");
        folder.Click += (_, _) =>
        {
            using var picker = new FolderBrowserDialog { Description = "Select a directory for new WinXotic trailer downloads" };
            if (LibraryDialog.ShowPicker(dialog, picker) == DialogResult.OK)
            {
                location = picker.SelectedPath;
                folder.Text = Path.GetFileName(location.TrimEnd(Path.DirectorySeparatorChar));
            }
        };
        Row("Storage location for new trailers", folder);
        apply.Add(() => AppConfig.Set("cosmic_trailer_storage", location));
        Toggle("Automatically install missing media tools", "cosmic_media_auto_install");
        Toggle("Automatically update media tools", "cosmic_media_auto_update");
        foreach (var (label, name, secret) in new[]
        {
            ("SteamGridDB key (this session)", "STEAMGRIDDB_API_KEY", true),
            ("IGDB client ID (this session)", "IGDB_CLIENT_ID", false),
            ("IGDB access token (this session)", "IGDB_ACCESS_TOKEN", true)
        })
        {
            var credential = new TextBox { UseSystemPasswordChar = secret, PlaceholderText = "Leave blank to keep current value" };
            Row(label, credential);
            apply.Add(() =>
            {
                if (!string.IsNullOrWhiteSpace(credential.Text))
                    Environment.SetEnvironmentVariable(name, credential.Text.Trim(), EnvironmentVariableTarget.Process);
                credential.Clear();
            });
        }

        var health = new Label { Dock = DockStyle.Top, Height = 42, Padding = new Padding(8), Text = MediaDependencies.Status() };
        var tools = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(8) };
        var save = new RButton { Text = "Save", DialogResult = DialogResult.OK, AutoSize = true };
        using var lifetime = new CancellationTokenSource();
        dialog.FormClosed += (_, _) => lifetime.Cancel();
        var update = new RButton { Text = "Check for Updates", AutoSize = true };
        var repair = new RButton { Text = "Repair / Reinstall", AutoSize = true };
        async Task UpdateAsync(bool force)
        {
            update.Enabled = repair.Enabled = false;
            health.Text = "Checking verified media tool releases…";
            var token = lifetime.Token;
            try
            {
                await Task.Run(() => MediaDependencies.UpdateAsync(force, false, token), token);
                if (!dialog.IsDisposed && !token.IsCancellationRequested) health.Text = MediaDependencies.Status();
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception ex)
            {
                if (!dialog.IsDisposed && !token.IsCancellationRequested)
                    LibraryDialog.ShowMessage(dialog, ex.Message, "Media dependencies", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally
            {
                if (!dialog.IsDisposed && !token.IsCancellationRequested)
                {
                    health.Text = MediaDependencies.Status();
                    update.Enabled = repair.Enabled = true;
                }
            }
        }
        update.Click += async (_, _) => await UpdateAsync(false);
        repair.Click += async (_, _) => await UpdateAsync(true);
        tools.Controls.AddRange([save, update, repair]);
        var credentials = new Label
        {
            Dock = DockStyle.Bottom, Height = 41, Padding = new Padding(8),
            Text = $"SteamGridDB API key: {(CosmicArtwork.HasProviderKey ? "available" : "missing")} · IGDB credentials: {(LibraryMetadataProviders.IgdbAvailable ? "available" : "missing")}"
        };
        dialog.Controls.Add(fields);
        dialog.Controls.Add(health);
        dialog.Controls.Add(credentials);
        dialog.Controls.Add(tools);
        dialog.AcceptButton = save;
        if (dialog.ShowDialog(owner) != DialogResult.OK) return;
        foreach (var write in apply) write();
        MediaDependencies.RequestMaintenance();
    }
}
