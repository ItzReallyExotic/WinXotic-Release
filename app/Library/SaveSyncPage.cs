using GHelper.UI;
using System.Text.Json;
using System.Xml;

namespace GHelper.Library;

internal sealed class SaveSyncPage : RForm
{
    internal SaveSyncPage(string game, string title)
    {
        Text = "Save Sync · " + title;
        ClientSize = new Size(480, 590);
        var body = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown,
            WrapContents = false, AutoScroll = true, Padding = new Padding(12) };
        Controls.Add(body);
        var saved = ExoticSaveSync.Get(game);
        var local = Field("Local game save file", saved?.Local);
        var folder = Field("Existing Syncthing folder ID", saved?.FolderId);
        var shared = Field("Shared filename (same on each device)", saved?.SharedName);
        var status = new GHelper.UI.CosmicLabel { Width = 410, Height = 85, AutoEllipsis = true };
        var lifetime = new CancellationTokenSource();
        Disposed += (_, _) => { lifetime.Cancel(); lifetime.Dispose(); };
        bool busy = false;
        Button("Choose local save file", () =>
        {
            using var chooser = new OpenFileDialog { Title = "Choose this game’s save file", CheckFileExists = true, RestoreDirectory = true };
            if (ScreenNavigation.Pick(this, chooser) == DialogResult.OK)
            {
                local.Text = chooser.FileName;
                if (shared.TextLength == 0) shared.Text = Path.GetFileName(chooser.FileName);
            }
        });
        Button("Enable or update this game", async () => await Run(async token =>
        {
            var mapping = new ExoticSaveSync.Mapping(local.Text.Trim(), folder.Text.Trim(), shared.Text.Trim());
            await ExoticSaveSync.ResolveAsync(mapping, token);
            if (IsDisposed || token.IsCancellationRequested) return "Canceled.";
            ExoticSaveSync.Set(game, mapping);
            return "Save location verified and enabled. Use the same shared filename on each device.";
        }));
        Button("Disable this game", () =>
        {
            if (busy) return;
            ExoticSaveSync.Set(game, null);
            Note("Disabled. Existing saves and backups are kept.");
        });
        Button("Sync now", async () => await Run(token => ExoticSaveSync.SyncAsync(game, token)));
        Button("Keep local version", async () => await ResolveConflict(true));
        Button("Use shared version", async () => await ResolveConflict(false));
        Button("Restore local backup", async () => await Run(async token =>
        {
            var files = ExoticSaveSync.Backups(game);
            if (files.Length == 0) return "No local backup is available.";
            using var picker = new OpenFileDialog { Title = "Restore a WinXotic backup", InitialDirectory = Path.GetDirectoryName(files[0]),
                Filter = "WinXotic save snapshots (*.save)|*.save", CheckFileExists = true, RestoreDirectory = true };
            if (ScreenNavigation.Pick(this, picker) != DialogResult.OK) return "Restore canceled.";
            await ExoticSaveSync.RestoreAsync(game, picker.FileName, token);
            return "Backup restored locally. Use Sync now when you want to reconcile it.";
        }));
        var help = new GHelper.UI.CosmicLabel { Width = 410, Height = 58,
            Text = "Use a Syncthing folder you already share with an authorized device. Keep the game’s live save outside that folder. Use a distinct save from Steam Cloud." };
        body.Controls.Add(help);
        body.Controls.Add(status);
        Note(saved == null ? "This game has no save mapping." : "This game is configured.");

        TextBox Field(string name, string? value)
        {
            var field = new TextBox { PlaceholderText = name, AccessibleName = name, Width = 410, Text = value ?? "" };
            body.Controls.Add(field);
            return field;
        }
        void Button(string text, Action action)
        {
            var button = new RButton { Width = 410, Height = 34, Text = text, Font = CosmicTypography.Command };
            button.Click += (_, _) => action();
            body.Controls.Add(button);
        }
        void Note(string text)
        {
            if (IsDisposed) return;
            string last = ExoticSaveSync.Last(game);
            status.Text = text + (DateTimeOffset.TryParse(last, out var time)
                ? Environment.NewLine + "Last local reconciliation · " + time.ToLocalTime().ToString("g") : "");
        }
        async Task Run(Func<CancellationToken, Task<string>> operation)
        {
            if (busy) return;
            busy = true;
            try { Note(await operation(lifetime.Token)); }
            catch (OperationCanceledException) { }
            catch (Exception ex) when (ex is IOException or HttpRequestException or JsonException or XmlException or
                UnauthorizedAccessException or InvalidOperationException or ArgumentException or KeyNotFoundException)
            { Note(ex.Message); }
            finally { busy = false; }
        }
        async Task ResolveConflict(bool useLocal)
        {
            if (busy || ScreenNavigation.Message(this, "Apply the chosen save? WinXotic keeps backups of both existing versions.",
                "Resolve save versions", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            await Run(token => ExoticSaveSync.SyncAsync(game, token, preferLocal: useLocal, preferRemote: !useLocal));
        }
    }
}
