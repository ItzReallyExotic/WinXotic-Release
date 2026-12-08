using System.ComponentModel;
using System.Diagnostics;
using GHelper.UI;
using GHelper.Mode;

namespace GHelper.Streaming;

internal sealed class ExoticPlayStationPage : RForm
{
    private readonly SettingsForm hud;
    private readonly CancellationTokenSource life = new();
    private readonly Label status = new GHelper.UI.CosmicLabel() { Dock = DockStyle.Bottom, Height = 80, Padding = new Padding(10), AutoEllipsis = true };
    private readonly FlowLayoutPanel rows = new() { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown,
        WrapContents = false, AutoScroll = true, Padding = new Padding(10) };
    private readonly RComboBox consoles = new() { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Registered console" };
    private readonly TextBox nickname = new() { PlaceholderText = "Registered console nickname", MaxLength = 120 };
    private readonly TextBox address = new() { PlaceholderText = "Console IP address or hostname", MaxLength = 253 };
    private readonly TextBox profile = new() { PlaceholderText = "Chiaki-ng profile name (optional)", MaxLength = 120 };
    private readonly RComboBox display = new() { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "PlayStation presentation" };
    private bool busy;

    internal ExoticPlayStationPage(SettingsForm owner)
    {
        hud = owner;
        Text = "Exotic PlayStation";
        ClientSize = new Size(500, 625);
        Controls.Add(rows);
        Controls.Add(status);
        rows.Resize += (_, _) => { foreach (Control row in rows.Controls) row.Width = Math.Max(260, rows.ClientSize.Width - 45); };
        var heading = new GHelper.UI.CosmicLabel { Text = "PlayStation Remote Play", Font = CosmicTypography.Command, Height = 33 };
        Add(heading);
        Add(consoles);
        consoles.SelectedIndexChanged += (_, _) => { if (consoles.SelectedItem is string name) nickname.Text = name; };
        nickname.AccessibleName = "Registered console nickname";
        address.AccessibleName = "Console address";
        profile.AccessibleName = "Chiaki-ng configuration profile";
        nickname.Text = AppConfig.GetString("exotic_ps_nickname", "");
        address.Text = AppConfig.GetString("exotic_ps_address", "");
        profile.Text = AppConfig.GetString("exotic_ps_profile", "");
        Add(nickname);
        Add(address);
        Add(profile);
        display.Items.AddRange(["Use Chiaki-ng window settings", "Fullscreen", "Fullscreen zoom", "Fullscreen stretch"]);
        display.SelectedIndex = Math.Clamp(AppConfig.Get("exotic_ps_presentation", 1), 0, display.Items.Count - 1);
        Add(display);
        Button("Quick Connect", async token =>
        {
            var client = RequireClient();
            string console = nickname.Text.Trim(), target = address.Text.Trim(), settingsProfile = profile.Text.Trim();
            var args = PlayStationBackend.StreamArguments(console, target, settingsProfile, display.SelectedIndex);
            await RunClient(client, args, true, token, () =>
            {
                AppConfig.Set("exotic_ps_nickname", console);
                AppConfig.Set("exotic_ps_address", target);
                AppConfig.Set("exotic_ps_profile", settingsProfile);
                AppConfig.Set("exotic_ps_presentation", display.SelectedIndex);
            });
        });
        Button("Refresh registered consoles", async token =>
        {
            var hosts = await PlayStationBackend.RegisteredAsync(RequireClient(), profile.Text.Trim(), token);
            if (IsDisposed) return;
            consoles.Items.Clear();
            consoles.Items.AddRange(hosts);
            if (hosts.Contains(nickname.Text, StringComparer.Ordinal)) consoles.SelectedItem = nickname.Text;
            else if (hosts.Length == 1) consoles.SelectedIndex = 0;
            Note(hosts.Length == 0 ? "No registered consoles reported. Open Chiaki-ng to register your console." :
                $"{hosts.Length} registered consoles. Enter the selected console’s address for Quick Connect.");
        });
        Button("Add registered console to library", async token =>
        {
            var details = new PlayStationConsole(nickname.Text.Trim(), address.Text.Trim(), profile.Text.Trim(), display.SelectedIndex);
            var names = await PlayStationBackend.RegisteredAsync(RequireClient(), details.Profile, token);
            if (IsDisposed || token.IsCancellationRequested) return;
            if (!names.Contains(details.Nickname, StringComparer.Ordinal))
                throw new ArgumentException("Choose a console already registered in this Chiaki-ng profile.");
            var library = new Library.GameLibrary();
            var game = details.ToLibraryGame();
            if (library.Import([game]).Count == 0) { Note("This console is already in the library."); return; }
            library.Save(game.Path, library.Get(game.Path) with { Platform = "PlayStation Remote Play" });
            Note("Console added to the library. Add artwork or mark it as a favorite from Game details.");
        });
        Button("Discover, wake, or register in Chiaki-ng", async token =>
            await RunClient(RequireClient(), ["--exit-app-on-stream-exit"], false, token));
        Button("Stream settings in WinXotic", _ =>
        {
            string client = RequireClient();
            if (!PlayStationBackend.IsManaged(client)) throw new IOException("Use the verified managed v1.10.1 backend for WinXotic profile editing.");
            using var page = new PlayStationSettingsPage(profile.Text.Trim());
            ScreenNavigation.Show(this, page);
            return Task.CompletedTask;
        });
        Button("Advanced video, audio and controller settings", async token =>
            await RunClient(RequireClient(), [], false, token));
        var power = new RComboBox { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "WinXotic streaming power profile" };
        var profiles = Modes.GetDictonary().Prepend(new KeyValuePair<int, string>(-1, "Keep current power profile")).ToArray();
        power.DisplayMember = "Value";
        power.ValueMember = "Key";
        power.DataSource = profiles;
        var configuredPower = AppConfig.Get("exotic_ps_performance_profile", -1);
        power.SelectedValue = profiles.Any(item => item.Key == configuredPower) ? configuredPower : -1;
        power.SelectedIndexChanged += (_, _) => { if (power.SelectedValue is int mode) AppConfig.Set("exotic_ps_performance_profile", mode); };
        Add(power);
        var performance = new RButton { Height = 35, AccessibleName = "Auto PlayStation Performance", Font = CosmicTypography.Command };
        void UpdatePerformance()
        {
            bool enabled = AppConfig.Is("exotic_ps_auto_performance");
            performance.Activated = enabled;
            performance.Text = "Auto PlayStation Performance · " + (enabled ? "On" : "Off");
        }
        performance.Click += (_, _) =>
        {
            AppConfig.Set("exotic_ps_auto_performance", AppConfig.Is("exotic_ps_auto_performance") ? 0 : 1);
            UpdatePerformance();
        };
        UpdatePerformance();
        Add(performance);        bool MatchRefresh() => AppConfig.Is("exotic_ps_match_refresh");
        var refresh = new RButton { Height = 35, Font = CosmicTypography.Command,
            AccessibleName = "Temporarily use 60 Hz for Quick Connect" };
        void RefreshCaption() => refresh.Text = "Temporarily use 60 Hz · " + (MatchRefresh() ? "On" : "Off");
        refresh.Click += (_, _) => { AppConfig.Set("exotic_ps_match_refresh", MatchRefresh() ? 0 : 1); RefreshCaption(); };
        RefreshCaption();
        Add(refresh);
        Button("Use an existing Windows client", _ =>
        {
            using var picker = new OpenFileDialog { Filter = "Chiaki-ng (chiaki.exe;chiaki-ng.exe)|chiaki.exe;chiaki-ng.exe", CheckFileExists = true };
            if (ScreenNavigation.Pick(this, picker) == DialogResult.OK && PlayStationBackend.IsClient(picker.FileName))
                AppConfig.Set("exotic_ps_client", picker.FileName);
            Note(BackendStatus());
            return Task.CompletedTask;
        });
        Button("Install official portable Chiaki-ng", async token =>
        {
            if (ScreenNavigation.Message(this, $"Download and verify Chiaki-ng v{PlayStationBackend.Version} from its official GitHub release?"
                + Environment.NewLine + "The optional Windows x64 package is about 119 MB.", "Install Chiaki-ng",
                MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            Note("Downloading and verifying the official Windows x64 backend…");
            string path = await PlayStationBackend.InstallAsync(token);
            if (!IsDisposed) AppConfig.Set("exotic_ps_client", path);
            Note(BackendStatus());
        });
        Button("Check official backend updates", async token => Note(await PlayStationBackend.CheckStableReleaseAsync(token)));
        Button("Chiaki-ng documentation and releases", _ =>
        {
            Process.Start(new ProcessStartInfo(PlayStationBackend.Release) { UseShellExecute = true })?.Dispose();
            return Task.CompletedTask;
        });
        Note(BackendStatus());
        Disposed += (_, _) => { life.Cancel(); life.Dispose(); };
    }

    private void Add(Control control)
    {
        control.Width = Math.Max(260, rows.ClientSize.Width - 45);
        rows.Controls.Add(control);
    }

    private void Button(string label, Func<CancellationToken, Task> action)
    {
        var button = new RButton { Text = label, Height = 35, Font = CosmicTypography.Command };
        button.Click += async (_, _) =>
        {
            if (busy) return;
            var token = life.Token;
            busy = true;
            try { await action(token); }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception ex) when (ex is Win32Exception or IOException or HttpRequestException or InvalidOperationException
                or ArgumentException or TimeoutException or UnauthorizedAccessException or System.Text.Json.JsonException or OperationCanceledException)
            { Note(ex is OperationCanceledException ? "The backend request timed out." : ex.Message); }
            finally { busy = false; }
        };
        Add(button);
    }

    private string RequireClient() => PlayStationBackend.Find() ??
        throw new IOException("Install the official Windows package or select your existing Chiaki-ng installation.");

    private static string BackendStatus()
    {
        var path = PlayStationBackend.Find();
        if (path == null) return "No Chiaki-ng client selected. Install the official portable backend or choose your existing copy.";
        if (PlayStationBackend.IsManaged(path)) return "Verified official Chiaki-ng " + PlayStationBackend.Version + " · Windows x64";
        var version = FileVersionInfo.GetVersionInfo(path).ProductVersion;
        return string.IsNullOrWhiteSpace(version) ? "Chiaki-ng is available. Its version appears in the upstream client." :
            "Chiaki-ng backend · " + version;
    }

    private async Task RunClient(string client, string[] args, bool stream, CancellationToken token, Action? launched = null)
    {
        if (BackgroundActivity.Streaming) throw new InvalidOperationException("Disconnect the current stream first.");
        using var refresh = new PlayStationDeviceLease(stream);
        try
        {
            bool reconnect;
            do
            {
                reconnect = false;
                using var child = PlayStationBackend.Start(client, args);
                if (stream)
                    BackgroundActivity.BeginStream(child, playStation: true, onReconnect: () =>
                    {
                        if (child.HasExited || !child.CloseMainWindow()) return false;
                        reconnect = true;
                        return true;
                    });
                try
                {
                    launched?.Invoke();
                    hud.Hide();
                    await child.WaitForExitAsync();
                    Note(child.ExitCode == 0 ? "Returned from Chiaki-ng." : $"Chiaki-ng exited with code {child.ExitCode}. Check registration and network settings.");
                }
                finally { if (stream) BackgroundActivity.EndStream(child); }
            }
            while (reconnect && !token.IsCancellationRequested && !hud.IsDisposed);
        }
        finally
        {
            refresh.Dispose();
            if (!hud.IsDisposed && !token.IsCancellationRequested)
            {
                hud.Show();
                hud.ShowAll();
            }
        }
    }

    private void Note(string message) { if (!IsDisposed && !Disposing) status.Text = message; }
}
