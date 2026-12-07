using GHelper.Mode;
using GHelper.UI;
using GHelper.Display;
using GHelper.Library;
using System.Diagnostics;
using System.Text.Json;

namespace GHelper;

public partial class SettingsForm
{
    private CheckBox? cosmicFrameSync;
    private RButton? cosmicRis;
    private Label? cosmicBattery;
    private Label? cosmicBatteryRuntime;
    private CosmicLibraryForm? fullscreenLibrary;
    private Action? returnToPerformance;

    internal void RefreshCosmicFrameSync()
    {
        if (InvokeRequired)
        {
            BeginInvoke(RefreshCosmicFrameSync);
            return;
        }
        if (cosmicFrameSync != null) cosmicFrameSync.Checked = AppConfig.Is("cosmic_sync_refresh");
    }

    private void SyncCosmicDisplayRefresh()
    {
        if (IsDisposed || changingResolution || !AppConfig.IsAlly() || !AppConfig.Is("cosmic_sync_refresh")) return;
        allyControl.SyncFrameLimit(ScreenNative.GetRefreshRate(ScreenNative.FindLaptopScreen()));
    }
    private sealed record CosmicShortcut(string Path, int? Profile, string? Title = null)
    {
        public override string ToString() => string.IsNullOrWhiteSpace(Title) ? System.IO.Path.GetFileNameWithoutExtension(Path) : Title;
    }

    private void InitializeCosmicPages()
    {
        AddCosmicAction(HudPage.Home, HudGlyph.Controller, "Open fullscreen library", OpenFullscreenLibrary);
        AddCosmicLauncher(HudPage.Home, "Game Library", true);
        AddCosmicAction(HudPage.Home, HudGlyph.Home, "Open Steam Library", () => OpenCosmicTarget("steam://open/games"));
        AddCosmicLauncher(HudPage.Shortcuts, "Application Shortcuts", false);

        AddCosmicAction(HudPage.Capture, HudGlyph.Capture, "Take a screenshot", () =>
        {
            HideAll();
            KeyboardHook.KeyKeyKeyPress(Keys.LWin, Keys.LShiftKey, Keys.S);
        });
        AddCosmicAction(HudPage.Capture, HudGlyph.Capture, "Toggle game recording", () =>
        {
            HideAll();
            KeyboardHook.KeyKeyKeyPress(Keys.LWin, Keys.LMenu, Keys.R);
        });
        AddCosmicAction(HudPage.Capture, HudGlyph.Frames, "Open Xbox Game Bar", () =>
        {
            HideAll();
            KeyboardHook.KeyKeyPress(Keys.LWin, Keys.G);
        });
        AddCosmicAction(HudPage.Social, HudGlyph.Social, "Open Discord", () => OpenCosmicTarget("https://discord.com/app"));
        AddCosmicAction(HudPage.Social, HudGlyph.Controller, "Steam Friends", () => OpenCosmicTarget("steam://open/friends"));
        AddSessionWidget("Spotify", "Spotify", OpenSpotify);
        AddCosmicAction(HudPage.Media, HudGlyph.Media, "Play / Pause", () => KeyboardHook.KeyPress(Keys.MediaPlayPause));
        AddCosmicAction(HudPage.Media, HudGlyph.Media, "Next track", () => KeyboardHook.KeyPress(Keys.MediaNextTrack));
        AddCosmicAction(HudPage.Media, HudGlyph.Media, "Previous track", () => KeyboardHook.KeyPress(Keys.MediaPreviousTrack));
        AddCosmicAction(HudPage.Media, HudGlyph.Media, "Mute / Unmute", () => KeyboardHook.KeyPress(Keys.VolumeMute));
        AddCosmicAction(HudPage.Media, HudGlyph.Media, "Volume down", () => KeyboardHook.KeyPress(Keys.VolumeDown));
        AddCosmicAction(HudPage.Media, HudGlyph.Media, "Volume up", () => KeyboardHook.KeyPress(Keys.VolumeUp));

        var address = new TextBox { PlaceholderText = "https://example.com", AccessibleName = "Web address" };
        AddHudSection(CosmicStack(address, CosmicControl("Open in browser", () =>
        {
            string input = address.Text.Trim();
            if (!input.Contains("://", StringComparison.Ordinal))
                input = "https://" + input;
            if (!Uri.TryCreate(input, UriKind.Absolute, out var uri) || uri.Host.Length == 0 ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                ShowMessage("Enter a valid HTTP or HTTPS address.", "Browser");
                return;
            }
            OpenCosmicTarget(uri.AbsoluteUri);
        })), HudPage.Browser, HudGlyph.Browser, "Web address");

        var accent = new RComboBox { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Cosmic accent" };
        accent.Items.AddRange(["Electric aqua", "Indigo", "Nebula purple", "Stellar pink", "Aurora green"]);
        accent.SelectedIndex = Math.Clamp(AppConfig.Get("cosmic_accent", 0), 0, accent.Items.Count - 1);
        accent.SelectedIndexChanged += (_, _) =>
        {
            AppConfig.Set("cosmic_accent", accent.SelectedIndex);
            ApplyHudTheme();
        };
        var opacity = new RComboBox { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "HUD opacity" };
        opacity.Items.AddRange(["85%", "90%", "94%", "97%", "100%"]);
        int[] levels = [85, 90, 94, 97, 100];
        opacity.SelectedIndex = Math.Max(0, Array.IndexOf(levels, (int)Math.Round(Opacity * 100)));
        opacity.SelectedIndexChanged += (_, _) =>
        {
            int value = levels[opacity.SelectedIndex];
            AppConfig.Set("cosmic_opacity", value);
            Opacity = value / 100d;
        };
        AddHudSection(CosmicStack(accent, opacity), HudPage.Settings, HudGlyph.Sun, "Cosmic theme");
        AddCosmicSettings();

    }

    private void OpenFullscreenLibrary()
    {
        if (fullscreenLibrary is { IsDisposed: false })
        {
            if (fullscreenLibrary.Visible) fullscreenLibrary.Activate();
            return;
        }
        fullscreenLibrary = new CosmicLibraryForm(new GameLibrary(), Screen.FromControl(this).Bounds,
            profile =>
            {
                if (Modes.GetDictonary().ContainsKey(profile)) Program.modeControl.SetPerformanceMode(profile);
            },
            () =>
            {
                if (IsDisposed || Disposing) return;
                returnToPerformance?.Invoke();
                Show();
                ShowAll();
            });
        HideAll();
        fullscreenLibrary.Show(this);
    }

    private void InitializePerformanceGroups()
    {
        cosmicBattery = CreateHudLabel("", 11, HudText);
        cosmicBattery.Height = HudPixels(27);
        cosmicBatteryRuntime = CreateHudLabel("", 9, HudMuted);
        cosmicBatteryRuntime.Height = HudPixels(24);
        panelBattery.Padding = Padding.Empty;
        var batteryDetails = CosmicStack(cosmicBatteryRuntime, panelBattery);
        var batteryToggle = CosmicExpansion("Battery details", batteryDetails);
        AddHudSection(CosmicStack(cosmicBattery, batteryToggle, batteryDetails), HudPage.Quick,
            HudGlyph.Battery, "Battery", HudFilter.Battery);
        RefreshCosmicBattery();

        if (AppConfig.IsAlly())
        {
            buttonBacklight.Text = "Controller Lighting";
            buttonController.AccessibleName = "Open controller mapping";
            var mouse = CosmicControl("Desktop mouse mode", () => allyControl.UseDesktopMouseMode());
            foreach (var button in new[] { buttonController, buttonControllerMode, buttonBacklight })
            {
                button.Height = HudPixels(30);
                button.Image = null;
            }
            var inputs = CosmicStack(buttonControllerMode, mouse, buttonBacklight, buttonController);
            var expansion = CosmicExpansion("Controller settings", inputs);
            AddHudSection(CosmicStack(expansion, inputs), HudPage.Quick, HudGlyph.Controller,
                "Controller", HudFilter.Controller);
            tableLayoutAlly.Visible = false;
        }
        AddHudSection(panelPeripherals, HudPage.Quick, HudGlyph.Controller, "Peripherals", HudFilter.Controller);
    }

    private RButton CosmicExpansion(string title, Control content)
    {
        bool expanded = false;
        content.Visible = false;
        var toggle = CreateHudLink(title + " ▾", title);
        toggle.Height = HudPixels(29);
        toggle.AccessibleDescription = "Collapsed";
        toggle.Click += (_, _) =>
        {
            expanded = !expanded;
            content.Visible = expanded;
            toggle.Text = title + (expanded ? " ▴" : " ▾");
            toggle.AccessibleDescription = expanded ? "Expanded" : "Collapsed";
            QueueHudLayout();
        };
        return toggle;
    }

    private void RefreshCosmicBattery()
    {
        if (cosmicBattery == null) return;
        var status = SystemInformation.PowerStatus;
        if (status.BatteryChargeStatus.HasFlag(BatteryChargeStatus.NoSystemBattery))
        {
            cosmicBattery.Text = "No battery detected";
            cosmicBatteryRuntime!.Text = "";
            return;
        }
        string level = status.BatteryLifePercent is >= 0 and <= 1 ? $"{status.BatteryLifePercent:P0}" : "Unknown";
        string source = status.PowerLineStatus switch
        {
            PowerLineStatus.Online => status.BatteryChargeStatus.HasFlag(BatteryChargeStatus.Charging) ? "Charging" : "Plugged in",
            PowerLineStatus.Offline => "Discharging",
            _ => "Power source unknown"
        };
        cosmicBattery.Text = $"{level} · {source}";
        int seconds = status.BatteryLifeRemaining;
        cosmicBatteryRuntime!.Text = seconds >= 0
            ? $"Estimated runtime: {seconds / 3600} h {seconds / 60 % 60:D2} min"
            : "Estimated runtime unavailable";
    }

    private Panel CreateCosmicTdpControls()
    {
        int[] rates = [30, 40, 45, 50, 60, 75, 90, 120];
        var target = new RComboBox { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Dynamic TDP target FPS" };
        target.Items.Add("Follow FPS limit");
        target.Items.AddRange(rates.Cast<object>().ToArray());
        target.SelectedIndex = Array.IndexOf(rates, AppConfig.Get("cosmic_target_fps", 0)) + 1;
        target.SelectedIndexChanged += (_, _) =>
            AppConfig.Set("cosmic_target_fps", target.SelectedItem is int value ? value : 0);
        buttonAutoTDP.Height = HudPixels(28);
        return CosmicStack(buttonAutoTDP, target);
    }

    private void InitializeCosmicFrameControls()
    {
        int[] rates = [30, 40, 45, 50, 60, 75, 90, 120];
        var limit = new RComboBox { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "FPS limit" };
        limit.Items.Add("Off");
        limit.Items.AddRange(rates.Cast<object>().ToArray());
        limit.SelectedIndex = 0;
        limit.DropDown += (_, _) => limit.SelectedIndex = Array.IndexOf(rates, allyControl.ReadFrameLimit()) + 1;
        var sync = new CheckBox { Text = "Sync limit to refresh rate", Checked = AppConfig.Is("cosmic_sync_refresh"),
            Height = HudPixels(30), AutoSize = false };
        cosmicFrameSync = sync;
        limit.SelectionChangeCommitted += (_, _) =>
        {
            int value = limit.SelectedItem is int fps ? fps : 240;
            if (!allyControl.TrySetFrameLimit(value))
            {
                ShowMessage("The AMD driver rejected the requested frame limit.", "FPS limit");
                limit.SelectedIndex = Array.IndexOf(rates, allyControl.ReadFrameLimit()) + 1;
                return;
            }
            sync.Checked = false;
        };
        sync.CheckedChanged += (_, _) =>
        {
            AppConfig.Set("cosmic_sync_refresh", sync.Checked ? 1 : 0);
            if (!sync.Checked) return;
            int hz = ScreenNative.GetRefreshRate(ScreenNative.FindLaptopScreen());
            if (!allyControl.SyncFrameLimit(hz))
            {
                sync.Checked = false;
                ShowMessage("Synchronization requires an active internal display and a supported AMD frame limit from 30 to 120 Hz.", "FPS synchronization");
            }
        };
        AddHudSection(CosmicStack(limit, sync), HudPage.Quick, HudGlyph.Frames, "FPS Limit", HudFilter.Frames);
    }

    private void AddCosmicLauncher(HudPage page, string title, bool games)
    {
        string key = games ? "cosmic_games" : "cosmic_shortcuts";
        List<CosmicShortcut> entries;
        try
        {
            entries = JsonSerializer.Deserialize<List<CosmicShortcut>>(AppConfig.GetString(key, "[]")) ?? [];
        }
        catch (JsonException ex)
        {
            Logger.WriteLine("Invalid WinXotic shortcuts: " + ex.Message);
            entries = [];
        }

        var list = new RComboBox { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = title };
        var profiles = new RComboBox { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Game power profile",
            BindingContext = new BindingContext() };
        var cover = new PictureBox { Name = "cosmicGameCover", SizeMode = PictureBoxSizeMode.Zoom,
            Height = HudPixels(122), AccessibleName = "Game cover" };
        var artworkStatus = CreateHudLabel("", 8, HudMuted);
        artworkStatus.Height = HudPixels(28);
        artworkStatus.AutoEllipsis = true;
        var artwork = CreateHudLink("Game artwork", "Manage game artwork");
        artwork.Height = HudPixels(30);
        var attemptedArtwork = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        CancellationTokenSource? artworkOperation = null;
        bool updatingList = false;
        bool launching = false;
        var launch = CreateHudLink("Launch", "Launch");
        launch.Height = HudPixels(30);
        launch.Click += async (_, _) =>
        {
            if (launching || list.SelectedItem is not CosmicShortcut shortcut) return;
            launching = true;
            launch.Enabled = false;

            try
            {
                await Task.Run(() =>
                {
                    if (!File.Exists(shortcut.Path)) throw new FileNotFoundException("The selected executable is missing.");
                    using var process = Process.Start(new ProcessStartInfo(shortcut.Path)
                    {
                        UseShellExecute = true,
                        WorkingDirectory = Path.GetDirectoryName(shortcut.Path) ?? ""
                    });
                });
                if (IsDisposed) return;
                if (games && shortcut.Profile is int mode && Modes.GetDictonary().ContainsKey(mode))
                    Program.modeControl.SetPerformanceMode(mode);
                HideAll();
            }
            catch (Exception ex)
            {
                if (!IsDisposed) ShowMessage(ex.Message, title);
            }
            finally
            {
                launching = false;
                if (!IsDisposed) launch.Enabled = list.SelectedItem is CosmicShortcut;
            }
        };
        var remove = CreateHudLink("Remove shortcut", "Remove shortcut");
        var assign = CreateHudLink("Save game profile", "Save game profile");
        remove.Height = assign.Height = HudPixels(30);
        remove.Click += (_, _) =>
        {
            int index = list.SelectedIndex;
            if (index < 0) return;
            entries.RemoveAt(index);
            Save();
            RefreshList(Math.Min(index, entries.Count - 1));
        };
        assign.Click += (_, _) =>
        {
            int index = list.SelectedIndex;
            if (index < 0 || profiles.SelectedItem is not KeyValuePair<int, string> profile) return;
            entries[index] = entries[index] with { Profile = profile.Key >= 0 ? profile.Key : null };
            Save();
            RefreshList(index);
        };

        void Save() => AppConfig.Set(key, JsonSerializer.Serialize(entries));

        async Task RefreshArtworkAsync(bool automaticallyFetch = true)
        {
            artworkOperation?.Cancel();
            artworkOperation?.Dispose();
            artworkOperation = new CancellationTokenSource();
            var token = artworkOperation.Token;
            cover.Image?.Dispose();
            cover.Image = null;
            cover.Visible = false;
            if (!games || !list.Visible || list.SelectedItem is not CosmicShortcut shortcut) return;
            string path = shortcut.Path;
            bool attempted = false;
            try
            {
                await ShowCoverAsync();
                if (token.IsCancellationRequested || IsDisposed) return;
                if (!automaticallyFetch || !attemptedArtwork.Add(path)) return;
                attempted = true;
                using var lookup = CancellationTokenSource.CreateLinkedTokenSource(token);
                lookup.CancelAfter(TimeSpan.FromSeconds(20));
                var lookupToken = lookup.Token;
                foreach (var kind in Enum.GetValues<CosmicArtwork.Kind>())
                {
                    lookupToken.ThrowIfCancellationRequested();
                    if (await Task.Run(() => File.Exists(CosmicArtwork.Slots(path, kind)), lookupToken)) continue;
                    lookupToken.ThrowIfCancellationRequested();
                    string title = shortcut.ToString();
                    artworkStatus.Text = "Looking up artwork…";
                    artworkStatus.Visible = true;
                    try
                    {
                        var choices = await CosmicArtwork.SearchAsync(path, title, kind, true, lookupToken);
                        string stem = Path.GetFileNameWithoutExtension(path);
                        if (choices.Count == 0 && CosmicArtwork.Normalize(stem) != CosmicArtwork.Normalize(title))
                            choices = await CosmicArtwork.SearchAsync(path, stem, kind, true, lookupToken);
                        foreach (var match in choices)
                        {
                            try
                            {
                                await CosmicArtwork.SaveAsync(path, kind, match.Source, lookupToken, replace: false);
                                break;
                            }
                            catch (Exception ex) when (!token.IsCancellationRequested && ex is IOException or HttpRequestException or ArgumentException)
                            {
                                Logger.WriteLine("Artwork candidate unavailable: " + ex.GetType().Name);
                            }
                        }
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        Logger.WriteLine("Game artwork lookup failed for " + kind + ": " + ex.GetType().Name);
                    }
                }
                await ShowCoverAsync();
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                if (attempted) attemptedArtwork.Remove(path);
            }
            catch (OperationCanceledException)
            {
                if (!IsDisposed && !token.IsCancellationRequested)
                    artworkStatus.Text = "Artwork lookup paused. Open Game artwork to retry.";
            }
            catch (Exception ex)
            {
                if (!token.IsCancellationRequested && !IsDisposed)
                    artworkStatus.Text = "Artwork unavailable. Open Game artwork to retry or import an image.";
                Logger.WriteLine("Game artwork preview failed: " + ex.GetType().Name);
            }

            async Task ShowCoverAsync()
            {
                var image = await CosmicArtwork.ReadCachedAsync(path, CosmicArtwork.Kind.Cover, token);
                if (token.IsCancellationRequested || IsDisposed)
                {
                    image?.Dispose();
                    return;
                }
                cover.Image?.Dispose();
                cover.Image = image;
                cover.Visible = image != null;
                artworkStatus.Text = image == null ? "No cover matched. Search or import artwork." : "";
                artworkStatus.Visible = image == null;
            }
        }

        void RefreshSelection()
        {
            var selected = list.SelectedItem as CosmicShortcut;
            launch.Enabled = selected != null && !launching;
            remove.Enabled = assign.Enabled = selected != null;
            artwork.Enabled = selected != null;
            if (!games) return;
            profiles.SelectedValue = selected?.Profile ?? -1;
            if (profiles.SelectedIndex < 0) profiles.SelectedIndex = 0;
        }

        void RefreshList(int index)
        {
            updatingList = true;
            list.BeginUpdate();
            try
            {
                list.Items.Clear();
                list.Items.AddRange(entries.Cast<object>().ToArray());
                list.SelectedIndex = index;
            }
            finally
            {
                list.EndUpdate();
                updatingList = false;
            }
            RefreshSelection();
            if (games) _ = RefreshArtworkAsync();
        }

        profiles.DisplayMember = "Value";
        profiles.ValueMember = "Key";
        list.SelectedIndexChanged += async (_, _) =>
        {
            if (updatingList) return;
            RefreshSelection();
            if (games) await RefreshArtworkAsync();
        };
        void RefreshProfiles()
        {
            var prior = profiles.SelectedValue ?? (list.SelectedItem as CosmicShortcut)?.Profile ?? -1;
            var choices = Modes.GetDictonary().Prepend(new KeyValuePair<int, string>(-1, "Use current profile")).ToArray();
            if (profiles.DataSource is KeyValuePair<int, string>[] existing && existing.SequenceEqual(choices)) return;
            profiles.DataSource = choices;
            profiles.SelectedValue = prior;
            if (profiles.SelectedIndex < 0) profiles.SelectedIndex = 0;
        }
        if (games) RefreshProfiles();
        RefreshList(entries.Count == 0 ? -1 : 0);

        string addText = games ? "Add game executable" : "Add application";
        var add = CreateHudLink(addText, addText);
        add.Height = HudPixels(30);
        add.Click += async (_, _) =>
        {
            using var picker = new OpenFileDialog
            {
                Filter = "Windows executables (*.exe)|*.exe", CheckFileExists = true, RestoreDirectory = true,
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)
            };
            if (picker.ShowDialog(this) != DialogResult.OK) return;
            string path = picker.FileName;
            add.Enabled = false;
            try
            {
                int index = entries.FindIndex(item => string.Equals(item.Path, path, StringComparison.OrdinalIgnoreCase));
                if (index < 0)
                {
                    if (games && new GameLibrary().Games().Any(item =>
                        item.ImportIdentity.Equals(new LibraryGame(path, null, null).ImportIdentity, StringComparison.OrdinalIgnoreCase)))
                    {
                        ShowMessage("That game is already in your library.", "Add game executable");
                        return;
                    }
                    string? product = games ? await Task.Run(() => ReadGameTitle(path)) : null;
                    if (IsDisposed) return;
                    index = entries.Count;
                    entries.Add(new CosmicShortcut(path, null, product));
                    Save();
                    if (games)
                    {
                        if (fullscreenLibrary is { IsDisposed: false }) fullscreenLibrary.QueueHudGame(path);
                        else LibraryMediaQueue.EnqueueHudGame(path);
                    }
                }
                RefreshList(index);
            }
            finally
            {
                if (!IsDisposed) add.Enabled = true;
            }
        };
        var controls = new List<Control> { list, launch, add, remove };
        if (games)
        {
            artwork.Click += async (_, _) =>
            {
                int index = list.SelectedIndex;
                if (index < 0) return;
                artworkOperation?.Cancel();
                var game = entries[index];
                using var dialog = new CosmicArtworkDialog(game.Path, game.ToString());
                if (dialog.ShowDialog(this) == DialogResult.OK && dialog.GameTitle.Length > 0 && dialog.GameTitle != game.ToString())
                {
                    entries[index] = game with { Title = dialog.GameTitle };
                    attemptedArtwork.Remove(game.Path);
                    Save();
                    RefreshList(index);
                }
                await RefreshArtworkAsync(automaticallyFetch: false);
            };
            list.VisibleChanged += async (_, _) =>
            {
                if (list.Visible) RefreshProfiles();
                await RefreshArtworkAsync();
            };
            Disposed += (_, _) =>
            {
                artworkOperation?.Cancel();
                artworkOperation?.Dispose();
                cover.Image?.Dispose();
            };
            controls.InsertRange(1, [cover, artworkStatus, artwork]);
            controls.AddRange([profiles, assign]);
        }
        AddHudSection(CosmicStack(controls.ToArray()), page, games ? HudGlyph.Controller : HudGlyph.Shortcuts, title);
    }

    private static string? ReadGameTitle(string path)
    {
        try { return FileVersionInfo.GetVersionInfo(path).ProductName; }
        catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception or UnauthorizedAccessException)
        { return null; }
    }

    private Panel CosmicStack(params Control[] controls)
    {
        var panel = new Panel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top };
        foreach (var control in controls.Reverse())
        {
            control.Dock = DockStyle.Top;
            panel.Controls.Add(control);
        }
        return panel;
    }

    private RButton CosmicControl(string label, Action action)
    {
        var button = CreateHudLink(label, label);
        button.Height = HudPixels(30);
        button.Click += (_, _) => action();
        return button;
    }

    private void AddCosmicAction(HudPage page, HudGlyph icon, string label, Action action, HudFilter filter = HudFilter.All)
    {
        var button = new RButton { Text = label, AccessibleName = label, UseVisualStyleBackColor = false };
        button.Click += (_, _) => action();
        AddHudAction(button, filter, icon, page: page);
    }

    private void OpenCosmicTarget(string target)
    {
        try
        {
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception ex)
        {
            ShowMessage(ex.Message, "Could not open");
        }
    }

    private ContextMenuStrip CreateCosmicPowerMenu()
    {
        var menu = new ContextMenuStrip(components);
        menu.Items.Add("Hide HUD", null, (_, _) => HideAll());
        menu.Items.Add("Lock Windows", null, (_, _) => NativeMethods.LockScreen());
        menu.Items.Add("Sleep", null, (_, _) =>
        {
            if (ShowMessage("Put Windows to sleep?", "Power", MessageBoxButtons.YesNo) == DialogResult.Yes)
                Application.SetSuspendState(PowerState.Suspend, false, false);
        });
        menu.Items.Add("Restart", null, (_, _) => RequestWindowsShutdown(true));
        menu.Items.Add("Shut down", null, (_, _) => RequestWindowsShutdown(false));
        return menu;
    }

    private void RequestWindowsShutdown(bool restart)
    {
        string prompt = restart ? "Restart Windows now?" : "Shut down Windows now?";
        if (ShowMessage(prompt, "Power", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
        try
        {
            Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "shutdown.exe"),
                restart ? "/r /t 0" : "/s /t 0") { CreateNoWindow = true, UseShellExecute = false })?.Dispose();
        }
        catch (Exception ex)
        {
            ShowMessage(ex.Message, "Power");
        }
    }
}
