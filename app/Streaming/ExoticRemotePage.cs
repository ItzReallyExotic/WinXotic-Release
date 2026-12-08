using System.ComponentModel;
using System.Diagnostics;
using System.Net.Sockets;
using GHelper.UI;
using GHelper.Display;

namespace GHelper.Streaming;

internal enum RemoteSection { Overview, Hosts, Games, Video, AudioInput, Network, Setup }

internal sealed class ExoticRemotePage : RForm
{
    private readonly SettingsForm hud;
    private readonly CancellationTokenSource lifetime = new();
    private readonly FlowLayoutPanel body = new()
    {
        Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false,
        AutoScroll = true, Padding = new Padding(13, 10, 13, 10)
    };
    private readonly Label status = new GHelper.UI.CosmicLabel()
    {
        Dock = DockStyle.Bottom, Height = 54, Padding = new Padding(12, 5, 12, 2),
        ForeColor = Color.FromArgb(224, 232, 246), AutoEllipsis = true, AccessibleName = "Exotic Remote status"
    };
    private readonly RComboBox host = new() { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Streaming PC" };
    private readonly List<RemoteHost> hosts = [.. RemoteSettings.Hosts()];
    private bool busy;
    private Process? session;

    internal ExoticRemotePage(SettingsForm hud, RemoteSection section)
    {
        this.hud = hud;
        Text = "Exotic Remote · " + (section switch
        {
            RemoteSection.Hosts => "Connected PCs", RemoteSection.Games => "Remote games",
            RemoteSection.Video => "Stream quality and video", RemoteSection.AudioInput => "Audio and input",
            RemoteSection.Network => "Network diagnostics", RemoteSection.Setup => "Host and client setup", _ => "Overview"
        });
        ClientSize = new Size(520, 565);
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96, 96);
        Controls.Add(body);
        Controls.Add(status);
        body.Resize += (_, _) => FitRows();
        switch (section)
        {
            case RemoteSection.Overview: Overview(); break;
            case RemoteSection.Hosts: Hosts(); break;
            case RemoteSection.Games: Games(); break;
            case RemoteSection.Video: Video(); break;
            case RemoteSection.AudioInput: AudioInput(); break;
            case RemoteSection.Network: Network(); break;
            case RemoteSection.Setup: Setup(); break;
        }
        FitRows();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !lifetime.IsCancellationRequested) { lifetime.Cancel(); lifetime.Dispose(); }
        base.Dispose(disposing);
    }

    private void FitRows()
    {
        int width = Math.Max(180, body.ClientSize.Width - body.Padding.Horizontal - SystemInformation.VerticalScrollBarWidth);
        body.SuspendLayout();
        foreach (Control control in body.Controls) control.Width = width;
        body.ResumeLayout();
    }

    private RButton Button(string text, Action action)
    {
        var control = new RButton { Text = text, Height = 35, Font = CosmicTypography.Command,
            HudAppearance = new HudButtonAppearance(HudGlyph.None, Color.FromArgb(23, 29, 43), Color.FromArgb(32, 47, 62),
                Color.FromArgb(58, 72, 90), Color.White, Color.Silver, CosmicAccent, false, true) };
        control.Click += (_, _) => action();
        body.Controls.Add(control);
        return control;
    }

    private void AsyncButton(string text, Func<CancellationToken, Task> operation) => Button(text, async () =>
    {
        if (busy) return;
        var cancellation = lifetime.Token;
        busy = true;
        try { await operation(cancellation); }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (Exception ex) when (ex is IOException or SocketException or Win32Exception or InvalidOperationException or
            HttpRequestException or TimeoutException or UnauthorizedAccessException or InvalidDataException or FormatException)
        {
            Note(ex.Message);
        }
        finally { busy = false; }
    });

    private void Note(string text) { if (!IsDisposed && !Disposing) status.Text = text; }

    private void Paragraph(string text, int height = 56) => body.Controls.Add(new GHelper.UI.CosmicLabel
    {
        Text = text, Height = height, Padding = new Padding(6, 1, 4, 1), AutoEllipsis = true,
        ForeColor = Color.FromArgb(220, 230, 246)
    });

    private void Row(string label, Control field, int height = 36)
    {
        var row = new TableLayoutPanel { Height = height, ColumnCount = 2, RowCount = 1 };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 44));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 56));
        row.Controls.Add(new GHelper.UI.CosmicLabel { Text = label, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true }, 0, 0);
        field.Dock = DockStyle.Fill;
        field.AccessibleName = label;
        row.Controls.Add(field, 1, 0);
        body.Controls.Add(row);
    }

    private RComboBox Choice(string label, string[] options, string selected)
    {
        var combo = new RComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        combo.Items.AddRange(options);
        combo.SelectedIndex = Math.Max(0, Array.IndexOf(options, selected));
        Row(label, combo);
        return combo;
    }

    private CheckBox Toggle(string label, bool selected)
    {
        var box = new CheckBox { Checked = selected };
        Row(label, box);
        return box;
    }

    private NumericUpDown Number(string label, int min, int max, int value)
    {
        var number = new NumericUpDown { Minimum = min, Maximum = max, Value = Math.Clamp(value, min, max) };
        Row(label, number);
        return number;
    }

    private void Overview()
    {
        Paragraph("Stream a PC game or desktop with Moonlight and Sunshine. Host pairing takes place in Moonlight and requires approval on the gaming PC.", 66);
        Button("Stream from another PC", () => hud.OpenRemoteSection(this, RemoteSection.Hosts));
        Button("Enable this PC as a host", () => hud.OpenRemoteSection(this, RemoteSection.Setup));
        Button("Open remote games", () => hud.OpenRemoteSection(this, RemoteSection.Games));
        var client = StreamingBackend.FindMoonlight();
        Note(client == null ? "Moonlight is not detected. Host and client setup can install a verified portable copy."
            : $"Moonlight detected · {StreamingBackend.VersionOf(client)}");
    }

    private RemoteHost? Chosen => host.SelectedItem is HostEntry entry ? entry.Host : null;
    private sealed record HostEntry(RemoteHost Host)
    {
        public override string ToString() => $"{Host.Name}  ·  {Host.Address}";
    }

    private void SelectHost(string? address = null)
    {
        address ??= AppConfig.GetString("exotic_remote_last_host", "");
        host.Items.Clear();
        host.Items.AddRange(hosts.Select(item => new HostEntry(item)).Cast<object>().ToArray());
        host.SelectedIndex = hosts.Count == 0 ? -1 : Math.Max(0,
            hosts.FindIndex(item => item.Address.Equals(address, StringComparison.OrdinalIgnoreCase)));
    }

    private void HostPicker()
    {
        Row("Streaming PC", host);
        SelectHost();
        host.SelectedIndexChanged += (_, _) =>
        {
            if (Chosen is { } selected) AppConfig.Set("exotic_remote_last_host", selected.Address);
        };
    }

    private bool RequireHost(out RemoteHost selected)
    {
        selected = Chosen!;
        if (selected != null) return true;
        Note("Add or select a PC under Connected PCs.");
        return false;
    }

    private bool RequireClient(out string path)
    {
        path = StreamingBackend.FindMoonlight()!;
        if (path != null) return true;
        Note("Moonlight was not found. Open Host and client setup.");
        return false;
    }

    private void Hosts()
    {
        HostPicker();
        var displayName = new TextBox { PlaceholderText = "Gaming PC", MaxLength = 48 };
        var address = new TextBox { PlaceholderText = "PC name, LAN IP or VPN IP", MaxLength = 253 };
        Row("Friendly name", displayName);
        Row("Hostname or IP", address);
        Button("Save PC", () =>
        {
            if (!RemoteSettings.TryAddress(address.Text, out var target))
            {
                Note("Enter a hostname or an IPv4/IPv6 address without a URL, path, or port.");
                return;
            }
            string name = string.IsNullOrWhiteSpace(displayName.Text) ? target : displayName.Text.Trim();
            int old = hosts.FindIndex(item => item.Address.Equals(target, StringComparison.OrdinalIgnoreCase));
            if (old >= 0) hosts[old] = hosts[old] with { Name = name };
            else if (hosts.Count < 40) hosts.Add(new RemoteHost(name, target));
            else { Note("Remove a saved PC before adding another."); return; }
            RemoteSettings.SaveHosts(hosts);
            SelectHost(target);
            Note("PC saved. Choose Pair with Moonlight to authorize streaming.");
        });
        Button("Use existing Moonlight PCs", () =>
        {
            if (!RequireClient(out string client)) return;
            var existing = StreamingBackend.ExistingMoonlightHosts(client);
            if (existing.Length == 0)
            {
                Note("No saved PCs were found in the installed Moonlight profile. Use discovery or enter the PC manually.");
                return;
            }

            int imported = 0;
            foreach (var entry in existing)
            {
                int index = hosts.FindIndex(saved => saved.MoonlightId == entry.MoonlightId ||
                    saved.Address.Equals(entry.Address, StringComparison.OrdinalIgnoreCase));
                if (index >= 0) hosts[index] = hosts[index] with { MoonlightId = entry.MoonlightId };
                else if (hosts.Count < 40) { hosts.Add(entry); imported++; }
            }
            RemoteSettings.SaveHosts(hosts);
            SelectHost(existing[0].Address);
            Note($"{imported} existing PC shortcuts added. Moonlight retains the pairing. Refresh Remote games to verify access.");
        });
        AsyncButton("Discover nearby PCs", async cancellation =>
        {
            Note("Looking for compatible PCs on the local network…");
            var found = await StreamingDiscovery.ScanAsync(cancellation);
            if (IsDisposed) return;
            if (found.Length == 0)
            {
                Note("No local announcements received. Enter the PC hostname or IP manually.");
                return;
            }
            PickDiscovered(found, address, displayName);
        });
        Button("Pair with Moonlight", () =>
        {
            if (!RequireHost(out var selected) || !RequireClient(out string client)) return;
            if (ScreenNavigation.Message(this,
                "Moonlight will show a PIN. On the gaming PC, open Sunshine’s PIN page and approve this device.",
                "Authorize this device", MessageBoxButtons.OKCancel) != DialogResult.OK) return;
            try
            {
                using var process = StreamingBackend.StartPairing(client, selected.Target);
                Note("Complete the PIN approval in Moonlight and Sunshine, then refresh Remote games.");
            }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException) { Note(ex.Message); }
        });
        Button("Configure host wake", () =>
        {
            if (!RequireHost(out var selected)) return;
            using var page = new RForm { Text = "Host wake", ClientSize = new Size(450, 420) };
            var form = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown,
                WrapContents = false, Padding = new Padding(10), AutoScroll = true };
            var mac = new TextBox { Text = selected.WakeMac ?? "", PlaceholderText = "Wired adapter MAC address",
                AccessibleName = "Wired adapter MAC address", Width = 405, MaxLength = 24 };
            var automatic = new CheckBox { Text = "Wake automatically before streaming", Checked = selected.AutoWake, AutoSize = true };
            var seconds = new NumericUpDown { Minimum = 10, Maximum = 120, Value = Math.Clamp(selected.WakeSeconds, 10, 120),
                AccessibleName = "Wake timeout in seconds" };
            var attempts = new NumericUpDown { Minimum = 1, Maximum = 5, Value = Math.Clamp(selected.WakeAttempts, 1, 5),
                AccessibleName = "Wake packet attempts" };
            var info = new GHelper.UI.CosmicLabel { Width = 405, Height = 86, Text =
                "Wake uses a local IPv4 broadcast. Enable Wake-on-LAN on the gaming PC’s wired adapter and in its firmware. A routed VPN typically needs a separate LAN relay." };
            using var operation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            var detect = new RButton { Text = "Detect MAC address from this LAN", Width = 405, Height = 38 };
            detect.Click += async (_, _) =>
            {
                detect.Enabled = false;
                try
                {
                    var result = await WakeOnLan.DiscoverMacAsync(selected.Address, operation.Token);
                    if (!page.IsDisposed) mac.Text = result;
                }
                catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
                catch (Exception ex) when (ex is IOException or SocketException or FormatException)
                { if (!page.IsDisposed) info.Text = ex.Message; }
                finally { if (!detect.IsDisposed) detect.Enabled = true; }
            };
            var save = new RButton { Text = "Save wake settings", Width = 405, Height = 38 };
            save.Click += (_, _) =>
            {
                string value = mac.Text.Trim();
                if (automatic.Checked || value.Length != 0)
                {
                    try { _ = WakeOnLan.MagicPacket(value); }
                    catch (FormatException ex) { info.Text = ex.Message; return; }
                }
                int index = hosts.IndexOf(selected);
                if (index < 0) return;
                hosts[index] = selected with { WakeMac = value, AutoWake = automatic.Checked, WakeSeconds = (int)seconds.Value, WakeAttempts = (int)attempts.Value };
                RemoteSettings.SaveHosts(hosts);
                SelectHost(selected.Address);
                page.DialogResult = DialogResult.OK;
            };
            form.Controls.AddRange([mac, automatic, new GHelper.UI.CosmicLabel { Text = "Timeout in seconds", AutoSize = true }, seconds,
                new GHelper.UI.CosmicLabel { Text = "Packet attempts", AutoSize = true }, attempts, detect, save, info]);
            page.Controls.Add(form);
            ScreenNavigation.Show(this, page);
            operation.Cancel();
        });
        AsyncButton("Wake PC", async token =>
        {
            if (!RequireHost(out var selected)) return;
            if (string.IsNullOrWhiteSpace(selected.WakeMac)) { Note("Configure the PC’s MAC address first."); return; }
            Note("Waiting for Sunshine to respond…");
            Note(await WakeOnLan.WakeAsync(selected, token) ? "Sunshine responded. Refresh Remote games to verify access."
                : "Sunshine did not respond before the wake timeout.");
        });        Button("Remove saved PC", () =>
        {
            if (!RequireHost(out var selected)) return;
            if (ScreenNavigation.Message(this, $"Remove {selected.Name} from Exotic Remote? Revoke device access on the host in Sunshine.",
                "Remove PC", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            hosts.Remove(selected);
            RemoteSettings.SaveHosts(hosts);
            SelectHost();
            if (Chosen == null) AppConfig.Set("exotic_remote_last_host", "");
            Note("PC removed from WinXotic.");
        });
        Paragraph("Saved PCs are shortcuts. Sunshine controls access and lets you revoke paired devices on the host.", 45);
    }

    private void PickDiscovered(RemoteHost[] found, TextBox address, TextBox displayName)
    {
        using var page = new RForm { Text = "Discovered PCs", ClientSize = new Size(440, 340) };
        var list = new ListBox { Dock = DockStyle.Fill, AccessibleName = "Discovered PCs" };
        list.Items.AddRange(found.Select(item => new HostEntry(item)).Cast<object>().ToArray());
        list.SelectedIndex = 0;
        var use = new RButton { Text = "Use selected PC", Dock = DockStyle.Bottom, Height = 40, DialogResult = DialogResult.OK };
        page.Controls.Add(list);
        page.Controls.Add(use);
        page.AcceptButton = use;
        if (ScreenNavigation.Show(this, page) != DialogResult.OK || list.SelectedItem is not HostEntry entry) return;
        address.Text = entry.Host.Address;
        displayName.Text = entry.Host.Name[..Math.Min(48, entry.Host.Name.Length)];
        Note("Select Save PC to remember this address. Discovery does not authorize the host.");
    }

    private void Games()
    {
        HostPicker();
        var backdrop = new StreamBackdrop { Height = 215, AccessibleName = "Remote games and live stream" };
        RemoteHost? catalogHost = null;
        Button("Refresh host catalog", async () =>
        {
            if (busy || !RequireHost(out var selected) || !RequireClient(out string client)) return;
            var cancellation = lifetime.Token;
            busy = true;
            backdrop.Items.Clear();
            catalogHost = null;
            Note("Requesting the authorized application list from Moonlight…");
            try
            {
                if (!await WakeIfNeeded(selected, cancellation)) return;
                var apps = await StreamingBackend.ListAppsAsync(client, selected.Target, cancellation);
                if (IsDisposed || Chosen != selected) return;
                backdrop.Items.AddRange(apps);
                if (apps.Length > 0) backdrop.SelectedIndex = 0;
                backdrop.Invalidate();
                catalogHost = selected;
                Note($"{apps.Length} published apps from {selected.Name}.");
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
            catch (Exception ex) when (ex is Win32Exception or IOException or InvalidOperationException or TimeoutException or SocketException or FormatException) { Note(ex.Message); }
            finally { busy = false; }
        });
        host.SelectedIndexChanged += (_, _) => { catalogHost = null; backdrop.Items.Clear(); };
        body.Controls.Add(backdrop);
        async Task Start(bool preview)
        {
            if (busy || !RequireHost(out var selected) || !RequireClient(out string client)) return;
            if (catalogHost != selected || backdrop.SelectedItem is not string app)
            {
                Note("Refresh this PC’s catalog and select a game or Desktop first.");
                return;
            }
            var cancellation = lifetime.Token;
            busy = true;
            bool hidden = false, changedRefresh = false;
            var before = default(DisplayNative.DEVMODE);
            string? display = null;
            var request = RemoteSettings.Options();
            if (preview) request = request with { Display = "windowed", MatchRefresh = false, Statistics = false };
            try
            {
                // A successful catalog fetch already established authenticated access.
                // Saved Moonlight identities can also use negotiated ports and alternate addresses.
                if (!await WakeIfNeeded(selected, cancellation)) return;
                if (!selected.AutoWake && selected.MoonlightId == null && await StreamingBackend.ProbeAsync(selected.Address, cancellation) == null)
                {
                    Note("The default Sunshine streaming port did not respond. Check the host and network.");
                    return;
                }
                cancellation.ThrowIfCancellationRequested();
                if (BackgroundActivity.Streaming) throw new InvalidOperationException("Disconnect the current stream first.");
                if (request.MatchRefresh && !ScreenNative.IsExternalDisplayConnected())
                {
                    display = ScreenNative.FindLaptopScreen();
                    if (display != null) changedRefresh = CosmicDisplayModes.TryPreviewRefresh(display, request.Fps, out before);
                }
                var measurements = new StreamMeasurements();
                using var process = StreamingBackend.StartStream(client, selected.Target, app, request, measurements);
                session = process;
                BackgroundActivity.BeginStream(process);

                hud.Hide();
                hidden = true;
                var exit = process.WaitForExitAsync();
                if (preview)
                {
                    for (int tick = 0; tick < 100 && !exit.IsCompleted && !cancellation.IsCancellationRequested; tick++)
                    {
                        process.Refresh();
                        if (process.MainWindowHandle != 0 && process.MainWindowTitle.EndsWith(" - Moonlight", StringComparison.Ordinal))
                        {
                            hud.Show();
                            hud.ShowAll();
                            hud.Activate();
                            hidden = false;
                            backdrop.Follow(process.MainWindowHandle);
                            Note("Live stream preview. Switch to Moonlight to play.");
                            break;
                        }
                        await Task.WhenAny(exit, Task.Delay(150));
                    }
                }
                await exit;
                BackgroundActivity.EndStream(process);

                var report = measurements.Report(selected.Address, request);
                if (report.Rendered != null) RemoteSettings.SaveReport(report);
                Note(process.ExitCode == 0 ? "Moonlight closed. Your game selection was preserved."
                    : $"Moonlight closed with exit code {process.ExitCode}. Review the host and Moonlight settings before retrying.");
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
            catch (Exception ex) when (ex is Win32Exception or IOException or InvalidOperationException or SocketException or FormatException) { Note(ex.Message); }
            finally
            {
                if (!backdrop.IsDisposed) backdrop.Stop();
                if (session is { } ended) BackgroundActivity.EndStream(ended);
                session = null;
                if (changedRefresh && display != null && CosmicDisplayModes.IsCurrentMode(display, before, request.Fps))
                    CosmicDisplayModes.RestoreResolution(display, before);
                busy = false;
                if (hidden && !hud.IsDisposed && !cancellation.IsCancellationRequested)
                {
                    hud.Show();
                    hud.ShowAll();
                    backdrop.Focus();
                }
            }
        }
        AcceptButton = Button("Start selected stream", async () => await Start(false));
        backdrop.DoubleClick += async (_, _) => await Start(false);
        Button("Start with live HUD preview", async () => await Start(true));
        Button("Disconnect this stream", () =>
        {
            if (session is not { HasExited: false } running)
            {
                Note("Exotic Remote has no active Moonlight process.");
                return;
            }
            if (!running.CloseMainWindow()) Note("Use Moonlight’s disconnect shortcut Ctrl+Alt+Shift+Q.");
        });
        Paragraph("Moonlight renders the stream in its own window. Closing the stream leaves the remote game running.", 44);
    }

    private async Task<bool> WakeIfNeeded(RemoteHost selected, CancellationToken token)
    {
        if (!selected.AutoWake) return true;
        Note("Checking the selected PC and waking it if needed…");
        if (await WakeOnLan.WakeAsync(selected, token)) return true;
        Note("Sunshine did not respond within the wake timeout. Verify the host and local network.");
        return false;
    }
    private void Video()
    {
        StreamOptions options = RemoteSettings.Options();
        var preset = Choice("Quality preset", [.. StreamOptions.Presets.Select(item => item.Name), "Custom"], "Custom");
        var width = Number("Width (pixels)", 640, 3840, options.Width);
        var height = Number("Height (pixels)", 360, 2160, options.Height);
        var fps = Number("Requested FPS", 30, 120, options.Fps);
        var bitrate = Number("Requested Mbps", 5, 100, options.Mbps);
        var display = Choice("Presentation", ["borderless", "fullscreen", "windowed"], options.Display);
        var codec = Choice("Video codec", ["auto", "HEVC"], options.Codec);
        var decoder = Choice("Video decoding", ["auto", "hardware"], options.Decoder);
        var refresh = Toggle("Temporarily match panel Hz to FPS", options.MatchRefresh);
        var hostDisplay = Toggle("Request host display optimization", options.RequestHostDisplay);
        var pacing = Toggle("Frame pacing", options.FramePacing);
        var statistics = Toggle("Moonlight statistics overlay", options.Statistics);
        preset.SelectedIndexChanged += (_, _) =>
        {
            if (preset.SelectedIndex >= StreamOptions.Presets.Length) return;
            var choice = StreamOptions.Presets[preset.SelectedIndex];
            (width.Value, height.Value, fps.Value, bitrate.Value) = (choice.Width, choice.Height, choice.Fps, choice.Mbps);
            if (RemoteSettings.Report() is { Codec: "HEVC", Decoder: not null })
            {
                codec.SelectedItem = "HEVC";
                decoder.SelectedItem = "hardware";
            }
        };
        Button("Match this display", () =>
        {
            var displaySize = Screen.FromControl(hud).Bounds.Size;
            width.Value = Math.Clamp(displaySize.Width, 640, 3840);
            height.Value = Math.Clamp(displaySize.Height, 360, 2160);
            preset.SelectedIndex = StreamOptions.Presets.Length;
        });
        Button("Save video settings", () =>
        {
            RemoteSettings.SaveOptions(RemoteSettings.Options() with
            {
                Width = (int)width.Value, Height = (int)height.Value, Fps = (int)fps.Value, Mbps = (int)bitrate.Value,
                Display = display.SelectedItem?.ToString() ?? "borderless", FramePacing = pacing.Checked, Statistics = statistics.Checked,
                Codec = codec.SelectedItem?.ToString() ?? "auto", Decoder = decoder.SelectedItem?.ToString() ?? "auto",
                MatchRefresh = refresh.Checked, RequestHostDisplay = hostDisplay.Checked
            });
            Note("Video settings saved. They apply to the next stream.");
        });
        Button("Sunshine display and virtual monitor setup", () => OpenUrl("https://docs.lizardbyte.dev/projects/sunshine/latest/md_docs_2configuration.html"));
        Paragraph("Host display selection and restoration are controlled by Sunshine. Enable host display optimization only after configuring the target display on the host.", 58);
        Paragraph("HDR is off for these profiles. Use automatic codec and decoding on an untested host. Refresh matching is optional and restores the prior internal-panel mode when streaming ends.", 60);
    }

    private void AudioInput()
    {
        StreamOptions options = RemoteSettings.Options();
        var audio = Choice("Audio channels", ["stereo", "5.1-surround", "7.1-surround"], options.Audio);
        var hostAudio = Toggle("Also play audio on host", options.HostAudio);
        var controller = Toggle("Allow multiple controllers", options.MultiController);
        var mouse = Toggle("Absolute desktop mouse", options.AbsoluteMouse);
        var touch = Toggle("Use touchscreen as trackpad", options.Trackpad);
        Button("Save audio and input", () =>
        {
            RemoteSettings.SaveOptions(RemoteSettings.Options() with
            {
                Audio = audio.SelectedItem?.ToString() ?? "stereo", HostAudio = hostAudio.Checked,
                MultiController = controller.Checked, AbsoluteMouse = mouse.Checked, Trackpad = touch.Checked
            });
            Note("Audio and input settings saved for the next stream.");
        });
        Paragraph("Moonlight handles stream input. Gamepad forwarding in the background is disabled when another window takes focus.", 55);
    }

    private void Network()
    {
        HostPicker();
        AsyncButton("Test PC connectivity", async cancellation =>
        {
            if (!RequireHost(out var selected)) return;
            Note($"Testing {selected.Address} on the default Sunshine TCP port…");
            var ms = await StreamingBackend.ProbeAsync(selected.Address, cancellation);
            Note(ms == null ? "No TCP response on port 47984. Check the PC, LAN/VPN, and Sunshine firewall settings."
                : $"TCP port 47984 responded in {ms} ms including connection setup.");
        });
        Paragraph("For off-LAN use, enter the PC’s address on your existing private VPN. The test measures TCP setup time. Stream metrics appear in Moonlight’s statistics overlay.", 70);
        Button("Evaluate last stream", () =>
        {
            if (RemoteSettings.Report() is not { } result)
            {
                Note("No completed stream with measurements is available yet.");
                return;
            }
            static string Format(double? value, string unit) => value is double n ? $"{n:0.##} {unit}" : "N/A";
            string metrics = $"Rendered: {Format(result.Rendered, "FPS")}  ·  Incoming: {Format(result.Incoming, "FPS")}" +
                $"{Environment.NewLine}Network: {Format(result.Rtt, "ms")}  ·  Variance: {Format(result.Variance, "ms")}" +
                $"{Environment.NewLine}Decode: {Format(result.DecodeMs, "ms")}  ·  Host processing: {Format(result.HostMs, "ms")}" +
                $"{Environment.NewLine}Network drops: {Format(result.NetworkDrops, "%")}  ·  Jitter drops: {Format(result.JitterDrops, "%")}" +
                $"{Environment.NewLine}Codec: {result.Codec ?? "N/A"}  ·  Decoder: {result.Decoder ?? "N/A"}" +
                $"{Environment.NewLine}{Environment.NewLine}{result.Recommend()}";
            ScreenNavigation.Message(this, metrics, "Last stream measurements");
        });
        Button("Sunshine networking documentation", () => OpenUrl("https://docs.lizardbyte.dev/projects/sunshine/latest/"));
    }

    private void Setup()
    {
        void Status()
        {
            string Format(string? path) => path == null ? "not detected" : StreamingBackend.VersionOf(path);
            Note($"Moonlight · {Format(StreamingBackend.FindMoonlight())}   |   Sunshine · {Format(StreamingBackend.FindSunshine())}");
        }
        Paragraph("Install Moonlight on the handheld and Sunshine on the gaming PC. A detected installation keeps its existing configuration and authorizations.", 63);
        Button("Detect installed software", Status);
        Button("Use an existing Moonlight executable", () =>
        {
            using var file = new OpenFileDialog { Filter = "Moonlight (Moonlight.exe)|Moonlight.exe" };
            if (ScreenNavigation.Pick(this, file) != DialogResult.OK) return;
            if (!StreamingBackend.IsMoonlight(file.FileName)) { Note("Choose an installed Moonlight.exe."); return; }
            AppConfig.Set("exotic_remote_moonlight", file.FileName);
            Status();
        });
        AsyncButton("Install verified Moonlight portable", async cancellation =>
        {
            if (StreamingBackend.FindMoonlight() != null) { Status(); return; }
            if (ScreenNavigation.Message(this, "Install the verified official Moonlight 6.2.0 portable client for this Windows user?",
                "Install Moonlight", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            Note("Downloading and verifying the official Moonlight package…");
            await StreamingBackend.InstallMoonlightAsync(cancellation);
            Status();
        });
        AsyncButton("Install Sunshine on this PC", async cancellation =>
        {
            if (StreamingBackend.FindSunshine() != null) { Status(); return; }
            if (ScreenNavigation.Message(this,
                "Install Sunshine only on the gaming PC you want to use as a host. Windows will ask for administrator approval.",
                "Install Sunshine host", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            Note("Downloading and verifying the official Sunshine installer…");
            int result = await StreamingBackend.InstallSunshineAsync(cancellation);
            Note(result is 0 or 3010 ? "Sunshine installer completed. Use local host setup to create credentials."
                : $"Windows Installer returned {result}.");
        });
        Button("Open local Sunshine setup", () =>
        {
            if (StreamingBackend.FindSunshine() == null) { Note("Sunshine was not detected on this PC."); return; }
            OpenUrl("https://localhost:47990/");
        });
        Button("Official Sunshine setup guide", () => OpenUrl("https://docs.lizardbyte.dev/projects/sunshine/latest/"));
        Status();
    }

    private void OpenUrl(string url)
    {
        try { using var process = Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Win32Exception ex) { Note(ex.Message); }
    }
}
