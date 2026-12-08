using GHelper.Streaming;
using GHelper.UI;

namespace GHelper;

public partial class SettingsForm
{
    private void InitializeExoticRemote()
    {
        (string Title, HudGlyph Icon, RemoteSection Section)[] tiles =
        [
            ("Overview", HudGlyph.Streaming, RemoteSection.Overview),
            ("Connected PCs", HudGlyph.Browser, RemoteSection.Hosts),
            ("Remote games", HudGlyph.Controller, RemoteSection.Games),
            ("Stream quality and video", HudGlyph.Display, RemoteSection.Video),
            ("Audio and input", HudGlyph.Media, RemoteSection.AudioInput),
            ("Network diagnostics", HudGlyph.Frames, RemoteSection.Network),
            ("Host and client setup", HudGlyph.Tools, RemoteSection.Setup)
        ];
        AddCosmicAction(HudPage.PlayStation, HudGlyph.Controller, "PlayStation Remote Play", () =>
        {
            using var page = new ExoticPlayStationPage(this);
            ScreenNavigation.Show(this, page);
        });
        var consoleStatus = CreateHudLabel("Chiaki-ng process running · live metrics in client", 10, HudMuted);
        consoleStatus.Height = HudPixels(33);
        var reconnect = CosmicControl("Reconnect PlayStation", () =>
        {
            if (!BackgroundActivity.ReconnectPlayStation()) consoleStatus.Text = "Reconnect from Exotic PlayStation.";
        });
        reconnect.VisibleChanged += (_, _) => { if (reconnect.Visible) reconnect.Enabled = BackgroundActivity.CanReconnectPlayStation; };
        var boost = CosmicControl("CPU Boost", () => cosmicCpuBoost?.PerformClick());
        void UpdatePlayStationBoost()
        {
            int active = Mode.PowerNative.GetEffectiveCPUBoost();
            boost.Text = active < 0 ? "CPU Boost · unavailable" : active == 0 ? "CPU Boost · Off" : "CPU Boost · On";
            boost.Enabled = active >= 0;
        }
        boost.VisibleChanged += (_, _) => { if (boost.Visible) UpdatePlayStationBoost(); };
        boost.Click += (_, _) => UpdatePlayStationBoost();
        AddHudSection(CosmicStack(consoleStatus, boost,
            CosmicControl("Fans + Power", () => buttonFans.PerformClick()), reconnect,
            CosmicControl("Stream settings · next connection", () =>
        {
            try
            {
                if (PlayStationBackend.Find() is not { } client || !PlayStationBackend.IsManaged(client))
                {
                    consoleStatus.Text = "Native settings require managed Chiaki-ng v1.10.1.";
                    return;
                }
                using var page = new PlayStationSettingsPage("");
                ScreenNavigation.Show(this, page);
            }
            catch (ArgumentException ex) { consoleStatus.Text = ex.Message; }
        }), CosmicControl("Disconnect PlayStation stream", () =>
        {
            if (!BackgroundActivity.DisconnectStream()) consoleStatus.Text = "Use the Chiaki-ng window to disconnect.";
        })), HudPage.Quick, HudGlyph.Controller, "PlayStation Streaming", HudFilter.System);
        AddStreamingPerformance();
        foreach (var tile in tiles)
            AddCosmicAction(HudPage.Remote, tile.Icon, tile.Title, () => OpenRemoteSection(this, tile.Section));
    }

    private void AddStreamingPerformance()
    {
        var state = CreateHudLabel("", 10, HudMuted);
        state.Height = HudPixels(48);
        var options = new RComboBox { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Streaming quality preset" };
        options.Items.AddRange(StreamOptions.Presets.Select(item => (object)item.Name).ToArray());
        bool refreshing = false;
        RButton StreamToggle(string name, Func<StreamOptions, bool> get, Func<StreamOptions, StreamOptions> change)
        {
            var toggle = CreateHudLink(name, name);
            toggle.Height = HudPixels(32);
            void SetCaption()
            {
                bool enabled = get(RemoteSettings.Options());
                toggle.Text = name + (enabled ? " · On" : " · Off");
                toggle.Activated = enabled;
            }
            toggle.Click += (_, _) =>
            {
                RemoteSettings.SaveOptions(change(RemoteSettings.Options()));
                SetCaption();
            };
            toggle.VisibleChanged += (_, _) => { if (toggle.Visible) SetCaption(); };
            SetCaption();
            return toggle;
        }

        var end = CosmicControl("Disconnect stream", () =>
        {
            if (!BackgroundActivity.DisconnectStream()) state.Text = "Use Moonlight’s disconnect shortcut.";
        });
        var panel = CosmicStack(state, options,
            StreamToggle("Match client refresh", setting => setting.MatchRefresh, setting => setting with { MatchRefresh = !setting.MatchRefresh }),
            StreamToggle("Stream statistics", setting => setting.Statistics, setting => setting with { Statistics = !setting.Statistics }),
            StreamToggle("Request host display mode", setting => setting.RequestHostDisplay, setting => setting with { RequestHostDisplay = !setting.RequestHostDisplay }),
            end, CosmicControl("Advanced streaming settings", () => OpenRemoteSection(this, RemoteSection.Video)));

        void Refresh()
        {
            if (!panel.Visible) return;
            var setting = RemoteSettings.Options();
            refreshing = true;
            options.SelectedIndex = Array.FindIndex(StreamOptions.Presets, preset =>
                preset.Width == setting.Width && preset.Height == setting.Height && preset.Fps == setting.Fps && preset.Mbps == setting.Mbps);
            refreshing = false;
            var last = RemoteSettings.Report();
            state.Text = (BackgroundActivity.Streaming ? "Streaming now. Quality changes apply next session." :
                $"Quality · {setting.Width}×{setting.Height} at {setting.Fps} FPS") +
                (last?.Decoder is { } decoder ? Environment.NewLine + "Last measured decoder · " + decoder : "");
            end.Enabled = BackgroundActivity.Streaming;
        }
        options.SelectedIndexChanged += (_, _) =>
        {
            if (refreshing || options.SelectedIndex < 0) return;
            var preset = StreamOptions.Presets[options.SelectedIndex];
            RemoteSettings.SaveOptions(RemoteSettings.Options() with
            { Width = preset.Width, Height = preset.Height, Fps = preset.Fps, Mbps = preset.Mbps });
            Refresh();
        };
        panel.VisibleChanged += (_, _) => Refresh();
        AddHudSection(panel, HudPage.Quick, HudGlyph.Streaming, "Streaming", HudFilter.System);
    }
    internal void OpenRemoteSection(Form previous, RemoteSection section)
    {
        using var page = new ExoticRemotePage(this, section);
        ScreenNavigation.Show(previous, page);
    }
}
