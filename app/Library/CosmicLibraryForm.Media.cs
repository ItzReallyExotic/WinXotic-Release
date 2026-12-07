using GHelper.UI;
using System.Diagnostics;

namespace GHelper.Library;

internal sealed partial class CosmicLibraryForm
{
    private ContextMenuStrip? gameMenu;

    private static ContextMenuStrip NewMenu() => new()
    {
        BackColor = Color.FromArgb(27, 29, 42), ForeColor = Color.FromArgb(239, 246, 249),
        ShowImageMargin = false
    };

    private void AddOption(ContextMenuStrip menu, string label, Action command) =>
        menu.Items.Add(label, null, (_, _) =>
        {
            menu.Close();
            BeginInvoke(() =>
            {
                if (!closing && !IsDisposed) command();
            });
        });

    private ContextMenuStrip MediaMenu()
    {
        var menu = NewMenu();
        AddOption(menu, "Library settings", () => OpenMediaSettings(false));
        AddOption(menu, "Download all missing trailers", () => media.Enqueue(library.Games(), false, true));
        AddOption(menu, "Download trailers for selected games", () => media.Enqueue(
            markedGames.Count > 0 ? library.Games().Where(game => markedGames.Contains(game.Path)) :
            Current is { } game ? [game] : [], false, true));
        AddOption(menu, "Refresh all game metadata", () => media.Enqueue(library.Games(), true, false));
        AddOption(menu, "Pause or resume media downloads", media.TogglePause);
        AddOption(menu, "Retry media downloads", media.Retry);
        AddOption(menu, "Check for media updates", async () => await UpdateMediaToolsAsync(false));
        AddOption(menu, "Repair media dependencies", async () => await UpdateMediaToolsAsync(true));
        AddOption(menu, "Manage media storage", async () => await ManageStorageAsync());
        return menu;
    }

    private void ShowGameMenu(LibraryGame game, Control anchor, Point position)
    {
        gameMenu?.Dispose();
        var menu = NewMenu();
        gameMenu = menu;
        AddOption(menu, "Game artwork", EditArtwork);
        AddOption(menu, "Toggle favorite", ToggleFavorite);
        AddOption(menu, "Manage collections", EditCollections);
        AddOption(menu, "Launch actions", EditActions);
        AddOption(menu, "Edit metadata", EditMetadata);
        AddOption(menu, "Change platform", EditPlatform);
        AddOption(menu, markedGames.Contains(game.Path) ? "Unmark for bulk download" : "Mark for bulk download", () =>
        {
            if (!markedGames.Add(game.Path)) markedGames.Remove(game.Path);
            status.Text = $"{markedGames.Count} games marked for bulk download";
        });
        menu.Items.Add(new ToolStripSeparator());
        AddOption(menu, "Automatically find trailer", () => media.Enqueue([game], false, true));
        AddOption(menu, "Search for trailer", async () => await SearchTrailersAsync(game));
        AddOption(menu, "Add trailer URL", () => EnterTrailerUrl(game, false));
        AddOption(menu, "Import local video", async () => await ImportVideoAsync(game));
        AddOption(menu, "Replace trailer", () => EnterTrailerUrl(game, true));
        AddOption(menu, "Remove trailer", () =>
        {
            media.Cancel(game.Path);
            var state = library.Get(game.Path);
            library.Save(game.Path, state with { Metadata = (state.Metadata ?? new()) with { LocalVideo = "", Trailer = "" } });
            RefreshMedia(game.Path);
            status.Text = "Trailer removed. Manage media storage to reclaim unused files.";
        });
        AddOption(menu, "Refresh metadata", () => media.Enqueue([game], true, false));
        AddOption(menu, "Cancel queued media for this game", () => media.Cancel(game.Path));
        menu.Show(anchor, position);
    }

    private void RefreshMedia(string path)
    {
        if (Current?.Path.Equals(path, StringComparison.OrdinalIgnoreCase) == true && Visible) Select(selected, false);
        var item = visibleGames.FirstOrDefault(item => item.Game.Path.Equals(path, StringComparison.OrdinalIgnoreCase));
        if (item.Cover != null && artworkLoad is { IsCancellationRequested: false })
            _ = LoadCoversAsync([item], artworkLoad.Token);
    }

    private void OpenTrailerSearch(LibraryGame game)
    {
        try
        {
            string query = Uri.EscapeDataString(game.Name + " official game trailer");
            Process.Start(new ProcessStartInfo("https://www.youtube.com/results?search_query=" + query) { UseShellExecute = true });
        }
        catch (Exception ex) { status.Text = ex.Message; }
    }

    private async Task SearchTrailersAsync(LibraryGame game)
    {
        using var dialog = new LibraryDialog
        {
            Text = $"Find a trailer for {game.Name}", Icon = WinXoticBrand.AppIcon,
            ClientSize = new Size(575, 285), Padding = new Padding(12)
        };
        using var operation = CancellationTokenSource.CreateLinkedTokenSource(libraryLifetime.Token);
        dialog.FormClosed += (_, _) => operation.Cancel();
        var message = new Label { Text = "Checking for an official Steam match…", Dock = DockStyle.Top, Height = 30 };
        var results = new ListBox { Dock = DockStyle.Fill, AccessibleName = "Official Steam trailers", IntegralHeight = false };
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(0, 7, 0, 0) };
        var use = LibraryButton("Use selected trailer", 0, primary: true);
        use.DialogResult = DialogResult.OK;
        use.Enabled = false;
        var preview = Button("Preview on Steam", () =>
        {
            if (results.SelectedItem is not LibraryMetadataProviders.SteamTrailer item) return;
            try
            {
                Process.Start(new ProcessStartInfo($"https://store.steampowered.com/app/{item.AppId}/") { UseShellExecute = true });
            }
            catch (Exception ex) { message.Text = ex.Message; }
        });
        preview.Enabled = false;
        results.SelectedIndexChanged += (_, _) => preview.Enabled = use.Enabled = results.SelectedIndex >= 0;
        buttons.Controls.AddRange([use, preview, Button("Search web", () => OpenTrailerSearch(game), 5),
            Button("Cancel", () => dialog.DialogResult = DialogResult.Cancel, 7)]);
        dialog.Controls.Add(results);
        dialog.Controls.Add(message);
        dialog.Controls.Add(buttons);
        dialog.AcceptButton = use;
        dialog.ApplyTrailerChrome();
        dialog.Shown += async (_, _) =>
        {
            var token = operation.Token;
            try
            {
                var choices = await LibraryMetadataProviders.FindSteamTrailersAsync(game, token);
                if (dialog.IsDisposed || token.IsCancellationRequested) return;
                results.Items.AddRange(choices);
                if (choices.Length > 0) results.SelectedIndex = 0;
                message.Text = choices.Length > 0 ? "Choose an official Steam trailer." : "No exact Steam match with trailers.";
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception ex) { if (!dialog.IsDisposed) message.Text = ex.Message; }
        };
        if (dialog.ShowDialog(this) == DialogResult.OK && results.SelectedItem is LibraryMetadataProviders.SteamTrailer chosen)
            media.Enqueue([game], false, true, true, chosen.Source.AbsoluteUri);
    }

    private void EnterTrailerUrl(LibraryGame game, bool replace)
    {
        using var dialog = new LibraryDialog
        {
            Text = replace ? "Replace trailer" : "Add trailer URL", ClientSize = new Size(580, 142),
            Padding = new Padding(12), FormBorderStyle = FormBorderStyle.FixedDialog
        };
        var url = new TextBox { Dock = DockStyle.Top, AccessibleName = "Authorized HTTPS trailer URL" };
        var note = new Label { Text = "Enter an HTTPS link for a video you have permission to download.", Dock = DockStyle.Top, Height = 24 };
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true };
        var download = Button("Queue download", () => dialog.DialogResult = DialogResult.OK, 0, primary: true);
        buttons.Controls.Add(download);
        if (replace) buttons.Controls.Add(Button("Choose a local video", () => dialog.DialogResult = DialogResult.Retry));
        var cancel = Button("Cancel", () => dialog.DialogResult = DialogResult.Cancel, 7);
        buttons.Controls.Add(cancel);
        dialog.Controls.Add(url);
        dialog.Controls.Add(note);
        dialog.Controls.Add(buttons);
        dialog.AcceptButton = download;
        dialog.CancelButton = cancel;
        dialog.ApplyTrailerChrome();
        var result = dialog.ShowDialog(this);
        if (result == DialogResult.Retry) { _ = ImportVideoAsync(game); return; }
        if (result != DialogResult.OK) return;
        if (!Uri.TryCreate(url.Text.Trim(), UriKind.Absolute, out var parsed) || parsed.Scheme != Uri.UriSchemeHttps)
        {
            status.Text = "Enter a valid HTTPS trailer address.";
            return;
        }
        media.Enqueue([game], false, true, replace, parsed.AbsoluteUri);
    }

    private async Task ImportVideoAsync(LibraryGame game)
    {
        using var picker = new OpenFileDialog { Filter = "Video (*.mp4;*.m4v;*.wmv)|*.mp4;*.m4v;*.wmv", CheckFileExists = true };
        if (LibraryDialog.ShowPicker(this, picker) != DialogResult.OK) return;
        media.Cancel(game.Path);
        var token = libraryLifetime.Token;
        try
        {
            string path = picker.FileName;
            string target = await Task.Run(() => TrailerDownload.ImportLocalAsync(game.Path, path, token), token);
            token.ThrowIfCancellationRequested();
            var state = library.Get(game.Path);
            library.Save(game.Path, state with { Metadata = (state.Metadata ?? new()) with { LocalVideo = target, Trailer = "" } });
            RefreshMedia(game.Path);
            status.Text = $"Local trailer imported for {game.Name}";
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) { if (!IsDisposed) status.Text = ex.Message; }
    }

    private async Task UpdateMediaToolsAsync(bool repair)
    {
        status.Text = repair ? "Reinstalling media dependencies…" : "Checking for stable media tool updates…";
        var token = libraryLifetime.Token;
        try
        {
            await Task.Run(() => MediaDependencies.UpdateAsync(repair, false, token), token);
            if (!IsDisposed) status.Text = MediaDependencies.Status();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) { if (!IsDisposed) status.Text = ex.Message; }
    }

    private async Task ManageStorageAsync()
    {
        if (media.Busy) { status.Text = "Pause media downloads before clearing unused cache."; return; }
        var retained = library.Games().Select(game => library.Get(game.Path).Metadata?.LocalVideo)
            .Where(path => !string.IsNullOrEmpty(path)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var token = libraryLifetime.Token;
        try
        {
            var files = await Task.Run(() => TrailerDownload.CachedFiles()
                .Select(path => new FileInfo(path)).ToArray(), token);
            if (IsDisposed) return;
            var unused = files.Where(file => !retained.Contains(file.FullName)).ToArray();
            string summary = $"{files.Sum(file => file.Length) / 1048576d:N1} MB used in {TrailerDownload.Root}.";
            if (unused.Length == 0) { status.Text = summary; return; }
            if (LibraryDialog.ShowMessage(this, summary + $"\n\nClear {unused.Length} unused trailer files?", "Media storage",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            if (media.Busy) { status.Text = "Pause media downloads before clearing unused cache."; return; }
            await Task.Run(() =>
            {
                foreach (var file in unused)
                {
                    token.ThrowIfCancellationRequested();
                    file.Delete();
                }
            }, token);
            if (!IsDisposed) status.Text = $"Cleared {unused.Length} unused trailer files.";
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) { if (!IsDisposed) status.Text = ex.Message; }
    }
}
