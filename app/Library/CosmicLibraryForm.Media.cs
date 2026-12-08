using GHelper.Mode;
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
        AddOption(menu, "Fill missing library metadata and trailers", () => media.Enqueue(library.Games(), true, true));
        AddOption(menu, "Import All Missing Trailers", () => media.Enqueue(library.Games(), false, true, micro: false));
        AddOption(menu, "Import All Missing Micro Trailers", () => media.Enqueue(library.Games(), false, false, micro: true));
        AddOption(menu, "Verify Existing Media", () => media.Enqueue(library.Games(), false, false, verify: true));
        AddOption(menu, "View Import Queue", () => media.ShowQueue(this));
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
        AddOption(menu, "Repair invalid cached artwork", async () => await RepairArtworkAsync(game));
        AddOption(menu, "Toggle favorite", ToggleFavorite);
        AddOption(menu, "Manage collections", EditCollections);
        AddOption(menu, "Launch actions", EditActions);
        AddOption(menu, "Game power profile", () => SetGamePowerProfile(game));
        AddOption(menu, "Remove from WinXotic library", () =>
        {
            if (ScreenNavigation.Message(this, $"Remove {game.Name} from the library? Game files and saves are kept.",
                "Remove game", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            try { library.RemoveFromCatalog(game.Path); media.Cancel(game.Path); RefreshPlatforms(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Logger.Capture("Remove library entry", ex);
                status.Text = "The library entry could not be removed. See Health & Diagnostics.";
            }
        });
        AddOption(menu, "Edit metadata", EditMetadata);
        AddOption(menu, "Change platform", EditPlatform);
        AddOption(menu, markedGames.Contains(game.Path) ? "Unmark for bulk download" : "Mark for bulk download", () =>
        {
            if (!markedGames.Add(game.Path)) markedGames.Remove(game.Path);
            status.Text = $"{markedGames.Count} games marked for bulk download";
        });
        menu.Items.Add(new ToolStripSeparator());
        AddOption(menu, "Automatically find trailer", () => media.Enqueue([game], false, true));
        AddOption(menu, "Find or generate micro trailer", () => media.Enqueue([game], false, false, micro: true));
        AddOption(menu, "Retry failed retrieval", () => media.Retry(game.Path));
        if (File.Exists(library.Get(game.Path).Metadata?.LocalVideo))
            AddOption(menu, "Preview full trailer", () =>
            {
                trailersPaused = false;
                trailer.PlaySelected(library.Get(game.Path).Metadata?.LocalVideo);
            });
        AddOption(menu, "Search Steam trailers", async () => await SearchTrailersAsync(game));
        AddOption(menu, "Search YouTube trailers", async () => await SearchYouTubeAsync(game));
        AddOption(menu, "Save YouTube link without downloading", async () => await EnterYouTubeLinkAsync(game));
        if (YouTubeTrailerSearch.WatchUri(library.Get(game.Path).Metadata?.Trailer) is { } videoLink)
            AddOption(menu, "Open YouTube trailer", () => OpenTrailerLink(videoLink));
        AddOption(menu, "Add trailer URL", () => EnterTrailerUrl(game, false));
        AddOption(menu, "Import local video", async () => await ImportVideoAsync(game));
        AddOption(menu, "Replace trailer", () => EnterTrailerUrl(game, true));
        AddOption(menu, "Import or replace local micro trailer", async () => await SaveMicroTrailerAsync(game, false));
        if (File.Exists(library.Get(game.Path).Metadata?.LocalVideo))
            AddOption(menu, "Generate micro trailer", async () => await SaveMicroTrailerAsync(game, true));
        if (File.Exists(library.Get(game.Path).Metadata?.LocalMicroVideo))
        {
            AddOption(menu, "Preview micro trailer", () =>
            {
                trailersPaused = false;
                trailer.PlayMicro(library.Get(game.Path).Metadata?.LocalMicroVideo);
            });
            AddOption(menu, "Remove micro trailer", () =>
            {
                if (ScreenNavigation.Message(this, "Remove the micro trailer association?", "Remove micro trailer",
                    MessageBoxButtons.YesNo) != DialogResult.Yes) return;
                var state = library.Get(game.Path);
                library.Save(game.Path, state with { Metadata = (state.Metadata ?? new()) with { LocalMicroVideo = "" } });
                RefreshMedia(game.Path);
            });
        }
        AddOption(menu, "Remove trailer", () =>
        {
            media.Cancel(game.Path);
            var state = library.Get(game.Path);
            library.Save(game.Path, state with { Metadata = (state.Metadata ?? new()).WithTrailer("", false) with { LocalVideo = "" } });
            RefreshMedia(game.Path);
            status.Text = "Trailer removed. Manage media storage to reclaim unused files.";
        });
        AddOption(menu, "Refresh metadata", () => media.Enqueue([game], true, false));
        AddOption(menu, "Cancel queued media for this game", () => media.Cancel(game.Path));
        ScreenNavigation.Menu(this, game.Name, menu.Items);
    }

    private void SetGamePowerProfile(LibraryGame game)
    {
        using var dialog = new LibraryDialog { Text = "Game power profile", ClientSize = new Size(405, 116), Padding = new Padding(12) };
        var choices = new RComboBox { Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Game power profile" };
        choices.DisplayMember = "Value";
        choices.ValueMember = "Key";
        choices.DataSource = Modes.GetDictonary().Prepend(new KeyValuePair<int, string>(-1, "Use current profile")).ToArray();
        choices.SelectedValue = game.Profile ?? -1;
        if (choices.SelectedIndex < 0) choices.SelectedIndex = 0;
        var save = Button("Save game profile", () => dialog.DialogResult = DialogResult.OK);
        save.Dock = DockStyle.Bottom;
        dialog.Controls.Add(choices);
        dialog.Controls.Add(save);
        dialog.AcceptButton = save;
        if (ScreenNavigation.Show(this, dialog) != DialogResult.OK || choices.SelectedValue is not int mode) return;
        library.Update(game with { Profile = mode >= 0 ? mode : null });
        RefreshPlatforms();
    }

    private async Task RepairArtworkAsync(LibraryGame game)
    {
        if (ScreenNavigation.Message(this, "Check cached artwork and replace only unreadable images with a verified match? The old cache file will be retained.",
            "Repair artwork", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
        using var operation = CancellationTokenSource.CreateLinkedTokenSource(libraryLifetime.Token);
        operation.CancelAfter(TimeSpan.FromSeconds(45));
        var token = operation.Token;
        int repaired = 0;
        int invalid = 0;
        try
        {
            foreach (var kind in Enum.GetValues<CosmicArtwork.Kind>())
            {
                string path = CosmicArtwork.Slots(game.Path, kind);
                if (!File.Exists(path)) continue;
                using var decoded = await CosmicArtwork.ReadCachedAsync(game.Path, kind, token);
                if (decoded != null) continue;
                invalid++;
                var choices = await CosmicArtwork.SearchAsync(game.MetadataIdentity, game.Name, kind, true, token);
                foreach (var choice in choices)
                {
                    try
                    {
                        if (await CosmicArtwork.RepairInvalidAsync(path, choice.Source, token)) repaired++;
                        break;
                    }
                    catch (Exception ex) when (!token.IsCancellationRequested && ex is HttpRequestException or IOException or ArgumentException)
                    {
                        Logger.WriteLine("Artwork repair candidate failed: " + WinXoticHealth.Cause(ex));
                    }
                }
            }
            if (invalid > repaired)
                WinXoticHealth.Report("Artwork cache", "Action required", "Some unreadable artwork had no verified replacement");
            if (!IsDisposed)
            {
                RefreshMedia(game.Path);
                status.Text = invalid == 0 ? "No unreadable artwork found." : $"Repaired {repaired} of {invalid} unreadable images.";
            }
        }
        catch (OperationCanceledException) when (closing) { }
        catch (Exception ex)
        {
            WinXoticHealth.Report("Artwork cache", "Action required", WinXoticHealth.Cause(ex));
            Logger.Capture("Artwork cache repair", ex);
            if (!IsDisposed) status.Text = "Artwork repair stopped. See Health & Diagnostics.";
        }
    }

    internal void ShowMediaStatus(string message)
    {
        if (!closing && !IsDisposed) status.Text = message;
    }

    internal void RefreshMedia(string path)
    {
        if (closing || IsDisposed) return;
        if (Current?.Path.Equals(path, StringComparison.OrdinalIgnoreCase) == true && Visible) Select(selected, false);
        var item = visibleGames.FirstOrDefault(item => item.Game.Path.Equals(path, StringComparison.OrdinalIgnoreCase));
        if (item.Cover != null && artworkLoad is { IsCancellationRequested: false })
            _ = LoadCoversAsync([item], artworkLoad.Token);
    }

    private string TrailerQuery(LibraryGame game)
    {
        return YouTubeTrailerSearch.Query(game, library.Get(game.Path));
    }

    private void OpenTrailerLink(Uri uri)
    {
        try
        {
            trailer.Stop();
            Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true })?.Dispose();
        }
        catch (System.ComponentModel.Win32Exception ex) { status.Text = ex.Message; }
    }

    private async Task SearchYouTubeAsync(LibraryGame game)
    {
        using var screen = new LibraryDialog { Text = "Find a YouTube trailer", ClientSize = new Size(625, 360) };
        using var operation = CancellationTokenSource.CreateLinkedTokenSource(libraryLifetime.Token);
        screen.FormClosed += (_, _) => operation.Cancel();
        var results = new ListBox { Dock = DockStyle.Fill, AccessibleName = "Trailer candidates with channel names" };
        var message = new CosmicLabel { Text = "Searching YouTube…", Dock = DockStyle.Top, Height = 30 };
        var actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 55 };
        var preview = Button("Preview on YouTube", () =>
        {
            if (results.SelectedItem is YouTubeTrailerSearch.Candidate item) OpenTrailerLink(item.WatchUri);
        }, 6);
        var apply = Button("Save video link", () => screen.DialogResult = DialogResult.OK);
        apply.Enabled = preview.Enabled = false;
        results.SelectedIndexChanged += (_, _) => apply.Enabled = preview.Enabled = results.SelectedIndex >= 0;
        actions.Controls.AddRange([apply, preview, Button("Search on YouTube", () => OpenTrailerSearch(game), 5)]);
        screen.Controls.Add(results);
        screen.Controls.Add(message);
        screen.Controls.Add(actions);
        screen.Shown += async (_, _) =>
        {
            try
            {
                var candidates = await YouTubeTrailerSearch.FindAsync(TrailerQuery(game), operation.Token);
                if (operation.IsCancellationRequested || screen.IsDisposed) return;
                results.Items.AddRange(candidates);
                message.Text = candidates.Length == 0 ? "No results. Try the browser search." : "Preview a result and confirm it matches this game.";
            }
            catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
            catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidDataException or OperationCanceledException or System.Text.Json.JsonException)
            {
                string cause = WinXoticHealth.Cause(ex);
                WinXoticHealth.Report("YouTube search", "Degraded", cause);
                Logger.Capture("YouTube candidate search", ex);
                if (!screen.IsDisposed) message.Text = ex.Message + " Browser search is also available.";
            }
        };
        if (await ScreenNavigation.ShowAsync(this, screen) != DialogResult.OK ||
            results.SelectedItem is not YouTubeTrailerSearch.Candidate selectedVideo) return;
        var state = library.Get(game.Path);
        var metadata = state.Metadata ?? new();
        if (!string.IsNullOrWhiteSpace(metadata.Trailer) && metadata.Trailer != selectedVideo.WatchUri.AbsoluteUri &&
            ScreenNavigation.Message(this, "Replace the saved online trailer link?", "Save YouTube trailer",
                MessageBoxButtons.YesNo) != DialogResult.Yes) return;
        library.Save(game.Path, state with { Metadata = metadata.WithTrailer(selectedVideo.WatchUri.AbsoluteUri,
            metadata.Trailer == selectedVideo.WatchUri.AbsoluteUri && metadata.AuthorizedTrailer) });
        RefreshMedia(game.Path);
        status.Text = "YouTube trailer link saved.";
    }

    private void OpenTrailerSearch(LibraryGame game)
    {
        try
        {
            string query = Uri.EscapeDataString(TrailerQuery(game));
            OpenTrailerLink(new Uri("https://www.youtube.com/results?search_query=" + query));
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
        var message = new GHelper.UI.CosmicLabel { Text = "Checking for an official Steam match…", Dock = DockStyle.Top, Height = 30 };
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
        if (GHelper.UI.ScreenNavigation.Show(this, dialog) == DialogResult.OK && results.SelectedItem is LibraryMetadataProviders.SteamTrailer chosen)
            media.Enqueue([game], false, true, true, chosen.Source.AbsoluteUri);
    }

    private async Task EnterYouTubeLinkAsync(LibraryGame game)
    {
        using var dialog = new LibraryDialog { Text = "Associate YouTube trailer", ClientSize = new Size(510, 125), Padding = new Padding(10) };
        var input = new TextBox { Text = YouTubeTrailerSearch.WatchUri(library.Get(game.Path).Metadata?.Trailer)?.AbsoluteUri ?? "",
            Dock = DockStyle.Top, PlaceholderText = "YouTube watch URL", AccessibleName = "YouTube watch URL" };
        var confirm = Button("Save link", () => dialog.DialogResult = DialogResult.OK);
        confirm.Dock = DockStyle.Bottom;
        dialog.Controls.Add(input);
        dialog.Controls.Add(confirm);
        dialog.AcceptButton = confirm;
        if (ScreenNavigation.Show(this, dialog) != DialogResult.OK) return;
        var link = YouTubeTrailerSearch.WatchUri(input.Text.Trim());
        if (link == null) { status.Text = "Enter a valid YouTube watch or share link."; return; }
        var state = library.Get(game.Path);
        var metadata = state.Metadata ?? new();
        if (!string.IsNullOrWhiteSpace(metadata.Trailer) && metadata.Trailer != link.AbsoluteUri &&
            ScreenNavigation.Message(this, "Replace the saved trailer link? Local media will be kept.",
                "Replace trailer link", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
        var token = libraryLifetime.Token;
        try
        {
            if (!await YouTubeTrailerSearch.IsPublicVideoAsync(link, token))
            {
                status.Text = "YouTube did not report an available public or unlisted video.";
                return;
            }
            token.ThrowIfCancellationRequested();
            state = library.Get(game.Path);
            library.Save(game.Path, state with { Metadata = (state.Metadata ?? new()).WithTrailer(link.AbsoluteUri, false) });
            RefreshMedia(game.Path);
            status.Text = "YouTube link verified and saved.";
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) when (ex is HttpRequestException or IOException or OperationCanceledException or System.Text.Json.JsonException)
        {
            Logger.Capture("Verify YouTube trailer link", ex);
            if (!IsDisposed) status.Text = "YouTube verification failed. Existing media was kept. Retry from Game Options.";
        }
    }

    private void EnterTrailerUrl(LibraryGame game, bool replace)
    {
        using var dialog = new LibraryDialog
        {
            Text = replace ? "Replace trailer" : "Add trailer URL", ClientSize = new Size(580, 142),
            Padding = new Padding(12), FormBorderStyle = FormBorderStyle.FixedDialog
        };
        var url = new TextBox { Dock = DockStyle.Top, AccessibleName = "Authorized HTTPS trailer URL" };
        var note = new GHelper.UI.CosmicLabel { Text = "Enter an HTTPS link for a video you have permission to download.", Dock = DockStyle.Top, Height = 24 };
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
        var result = GHelper.UI.ScreenNavigation.Show(this, dialog);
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
        using var picker = new OpenFileDialog
        {
            Filter = "Video files|*.mp4;*.m4v;*.wmv;*.mov;*.mkv;*.webm",
            CheckFileExists = true
        };
        if (LibraryDialog.ShowPicker(this, picker) != DialogResult.OK) return;
        media.Cancel(game.Path);
        var token = libraryLifetime.Token;
        try
        {
            string path = picker.FileName;
            string target = await Task.Run(() => TrailerDownload.ImportLocalAsync(game.Path, path, token), token);
            token.ThrowIfCancellationRequested();
            var state = library.Get(game.Path);
            library.Save(game.Path, state with { Metadata = (state.Metadata ?? new()).WithTrailer("", false) with { LocalVideo = target } });
            RefreshMedia(game.Path);
            status.Text = $"Local trailer imported for {game.Name}";
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) { if (!IsDisposed) status.Text = ex.Message; }
    }

    private bool savingMicroTrailer;

    private async Task SaveMicroTrailerAsync(LibraryGame game, bool generate)
    {
        if (savingMicroTrailer) return;
        savingMicroTrailer = true;
        var token = libraryLifetime.Token;
        try
        {
            var existing = library.Get(game.Path).Metadata;
            string? input = existing?.LocalVideo;
            if (generate)
            {
                if (!File.Exists(input)) return;
                if (ScreenNavigation.Message(this, "Generate a preview only if the platform and rights holder authorize editing this video. Continue?",
                    "Generate micro trailer", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            }
            else
            {
                using var picker = new OpenFileDialog { Filter = "Video (*.mp4;*.m4v;*.wmv)|*.mp4;*.m4v;*.wmv", CheckFileExists = true };
                if (await ScreenNavigation.PickAsync(this, picker) != DialogResult.OK) return;
                input = picker.FileName;
            }
            status.Text = generate ? "Generating micro trailer…" : "Checking micro trailer…";
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromMinutes(2));
            string target = await Task.Run(() => TrailerDownload.CreateMicroTrailerAsync(game.Path, input!, generate, timeout.Token), timeout.Token);
            token.ThrowIfCancellationRequested();
            var state = library.Get(game.Path);
            library.Save(game.Path, state with { Metadata = (state.Metadata ?? new()) with { LocalMicroVideo = target } });
            WinXoticHealth.Report("Micro trailers", "Healthy", "Video decoded and association committed");
            RefreshMedia(game.Path);
            status.Text = "Micro trailer saved.";
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            WinXoticHealth.Report("Micro trailers", "Action required", WinXoticHealth.Cause(ex));
            Logger.Capture("Micro trailer import or generation", ex);
            if (!IsDisposed) status.Text = ex is OperationCanceledException ? "Micro trailer operation timed out." : ex.Message;
        }
        finally { savingMicroTrailer = false; }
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
        if (media.Busy || savingMicroTrailer) { status.Text = "Pause media downloads before clearing unused cache."; return; }
        var retained = library.Games().SelectMany(game =>
            {
                var metadata = library.Get(game.Path).Metadata;
                return new[] { metadata?.LocalVideo, metadata?.LocalMicroVideo };
            })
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
            if (media.Busy || savingMicroTrailer) { status.Text = "Pause media downloads before clearing unused cache."; return; }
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
