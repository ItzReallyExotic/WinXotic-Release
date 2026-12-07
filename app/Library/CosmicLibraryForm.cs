using GHelper.UI;
using System.Diagnostics;

namespace GHelper.Library;

internal sealed class CosmicLibraryForm : RForm
{
    private const int PageSize = 24;
    private readonly GameLibrary library;
    private readonly Action<int> applyProfile;
    private readonly Action beginGameplay;
    private readonly Action returnToHud;
    private readonly TextBox search = new() { PlaceholderText = "Find a game", AccessibleName = "Search games" };
    private readonly ComboBox platform = new RComboBox { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Platform" };
    private readonly ComboBox view = new RComboBox { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Library view" };
    private readonly ComboBox sort = new RComboBox { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Sort games" };
    private readonly CheckBox favorites = new() { Text = "Favorites", AutoSize = true };
    private readonly FlowLayoutPanel cards = new() { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(8) };
    private readonly Label details = new() { Dock = DockStyle.Fill, Padding = new Padding(12), AutoEllipsis = true };
    private readonly Label status = new() { Dock = DockStyle.Bottom, Height = 30, Padding = new Padding(8) };
    private readonly Button play;
    private readonly Button favorite;
    private readonly Button artwork;
    private readonly Button previous;
    private readonly Button next;
    private readonly System.Windows.Forms.Timer gamepad = new() { Interval = 65 };
    private readonly List<(LibraryGame Game, RButton Button, PictureBox Cover)> visibleGames = [];
    private readonly PictureBox heroArt = new() { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom };
    private readonly LibraryTrailer trailer;
    private IReadOnlyList<LibraryGame> matching = [];
    private CancellationTokenSource? artworkLoad;
    private CancellationTokenSource? automaticArtwork;
    private CancellationTokenSource? bulkMetadata;
    private int page;
    private int selected = -1;
    private ushort previousInput;
    private bool building;
    private bool launching;
    private bool returnOnClose = true;
    private readonly CancellationTokenSource libraryLifetime = new();

    internal CosmicLibraryForm(GameLibrary library, Rectangle bounds, Action<int> applyProfile, Action beginGameplay, Action returnToHud)
    {
        this.library = library;
        this.applyProfile = applyProfile;
        this.beginGameplay = beginGameplay;
        this.returnToHud = returnToHud;
        Text = "WinXotic Game Library";
        Icon = WinXoticBrand.AppIcon;
        StartPosition = FormStartPosition.Manual;
        Bounds = bounds;
        FormBorderStyle = FormBorderStyle.None;
        AutoScaleMode = AutoScaleMode.Dpi;
        KeyPreview = true;

        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(12), WrapContents = true };
        var title = new Label { Text = "WinXotic Game Library", AutoSize = true, Font = new Font(Font.FontFamily, 18, FontStyle.Bold),
            ForeColor = CosmicAccent, Margin = new Padding(3, 4, 18, 4) };
        view.Items.AddRange(["Cover row", "Grid"]);
        sort.Items.AddRange(["Title", "Recently played"]);
        view.SelectedIndex = sort.SelectedIndex = 0;
        search.Width = 210;
        platform.Width = 130;
        toolbar.Controls.AddRange([title, search, platform, view, sort, favorites,
            Button("Add game", AddGame), Button("Bulk import", async () => await ImportGamesAsync()),
            Button("Fill missing metadata", async () => await FillMetadataAsync()),
            Button("Trailer settings", () => { trailer.Stop(); LibraryTrailer.Configure(this); Select(selected, false); }),
            Button("Performance HUD", Close)]);

        play = Button("Play", async () => await LaunchSelectedAsync());
        favorite = Button("Favorite", ToggleFavorite);
        artwork = Button("Game artwork", EditArtwork);
        previous = Button("Previous", () => ChangePage(-1));
        next = Button("Next", () => ChangePage(1));
        var footer = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 51, Padding = new Padding(8) };
        footer.Controls.AddRange([play, favorite, artwork, Button("Launch actions", EditActions), Button("Edit metadata", EditMetadata),
            Button("Change platform", EditPlatform), previous, next]);
        var content = new Panel { Dock = DockStyle.Fill };
        var info = new Panel { Dock = DockStyle.Right, Width = 275, BackColor = Color.FromArgb(27, 29, 42) };
        var hero = new Panel { Dock = DockStyle.Top, Height = 155, BackColor = Color.FromArgb(17, 19, 28) };
        hero.Controls.Add(heroArt);
        trailer = new LibraryTrailer(hero, heroArt);
        info.Controls.Add(details);
        info.Controls.Add(hero);
        content.Controls.Add(cards);
        content.Controls.Add(info);
        Controls.Add(content);
        Controls.Add(status);
        Controls.Add(footer);
        Controls.Add(toolbar);

        search.TextChanged += (_, _) => ResetPage();
        platform.SelectedIndexChanged += (_, _) => ResetPage();
        view.SelectedIndexChanged += (_, _) => ResetPage();
        sort.SelectedIndexChanged += (_, _) => ResetPage();
        favorites.CheckedChanged += (_, _) => ResetPage();
        Shown += async (_, _) =>
        {
            RefreshPlatforms();
            if (AppConfig.Is("cosmic_rescan_roms")) await RescanSavedRomsAsync();
        };
        VisibleChanged += (_, _) =>
        {
            gamepad.Enabled = Visible;
            if (!Visible)
            {
                artworkLoad?.Cancel();
                automaticArtwork?.Cancel();
                trailer.Stop();
                previousInput = 0;
            }
        };
        gamepad.Tick += (_, _) => ReadController();
        FormClosed += (_, _) =>
        {
            artworkLoad?.Cancel();
            artworkLoad?.Dispose();
            automaticArtwork?.Cancel();
            automaticArtwork?.Dispose();
            bulkMetadata?.Cancel();
            libraryLifetime.Cancel();
            libraryLifetime.Dispose();
            gamepad.Dispose();
            trailer.Dispose();
            heroArt.Image?.Dispose();
            foreach (var item in visibleGames) item.Cover.Image?.Dispose();
            if (returnOnClose) returnToHud();
        };
    }

    private static RButton Button(string text, Action action)
    {
        var button = new RButton { Text = text, AccessibleName = text, AutoSize = true, MinimumSize = new Size(88, 34) };
        button.Click += (_, _) => action();
        return button;
    }

    private void RefreshPlatforms()
    {
        building = true;
        var before = platform.SelectedItem;
        platform.Items.Clear();
        platform.Items.Add("All platforms");
        platform.Items.AddRange(library.Games().Select(game => library.Get(game.Path).Platform)
            .Distinct(StringComparer.OrdinalIgnoreCase).Order().Cast<object>().ToArray());
        platform.SelectedItem = before;
        if (platform.SelectedIndex < 0) platform.SelectedIndex = 0;
        building = false;
        ResetPage();
    }

    private void ResetPage()
    {
        if (building) return;
        page = 0;
        var games = library.Games().Where(game =>
            game.Name.Contains(search.Text.Trim(), StringComparison.OrdinalIgnoreCase) &&
            (platform.SelectedIndex <= 0 || library.Get(game.Path).Platform == (string?)platform.SelectedItem) &&
            (!favorites.Checked || library.Get(game.Path).Favorite));
        matching = sort.SelectedIndex == 1
            ? games.OrderByDescending(game => library.Get(game.Path).LastPlayed).ThenBy(game => game.Name).ToArray()
            : games.OrderBy(game => game.Name).ToArray();
        Render();
    }

    private void ChangePage(int direction, bool selectLast = false)
    {
        int target = page + direction;
        if (target < 0 || target * PageSize >= matching.Count) return;
        page = target;
        Render();
        if (selectLast) Select(visibleGames.Count - 1, true);
    }

    private void Render()
    {
        artworkLoad?.Cancel();
        artworkLoad?.Dispose();
        artworkLoad = new();
        var token = artworkLoad.Token;
        cards.SuspendLayout();
        foreach (var item in visibleGames)
        {
            item.Cover.Image?.Dispose();
            item.Button.Parent?.Dispose();
        }
        visibleGames.Clear();
        cards.WrapContents = view.SelectedIndex == 1;
        cards.FlowDirection = FlowDirection.LeftToRight;
        foreach (var game in matching.Skip(page * PageSize).Take(PageSize))
        {
            int index = visibleGames.Count;
            var tile = new Panel { Width = 180, Height = 252, Margin = new Padding(6), Padding = new Padding(5),
                BackColor = Color.FromArgb(27, 29, 42) };
            var image = new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom };
            var button = new RButton { Dock = DockStyle.Bottom, Text = game.Name, AccessibleName = game.Name, Height = 55 };
            button.Click += (_, _) => Select(index, true);
            button.Enter += (_, _) => Select(index, false);
            image.Click += (_, _) => Select(index, true);
            tile.Controls.Add(image);
            tile.Controls.Add(button);
            cards.Controls.Add(tile);
            visibleGames.Add((game, button, image));
        }
        cards.ResumeLayout();
        previous.Enabled = page > 0;
        next.Enabled = (page + 1) * PageSize < matching.Count;
        Select(0, false);
        _ = LoadCoversAsync(visibleGames.ToArray(), token);
    }

    private async Task LoadCoversAsync((LibraryGame Game, RButton Button, PictureBox Cover)[] games, CancellationToken token)
    {
        try
        {
            foreach (var game in games)
            {
                token.ThrowIfCancellationRequested();
                var cover = await CosmicArtwork.ReadThumbnailAsync(game.Game.Path, CosmicArtwork.Kind.Cover, 384, token);
                if (token.IsCancellationRequested || game.Cover.IsDisposed) cover?.Dispose();
                else
                {
                    game.Cover.Image = cover;
                    if (Current?.Path == game.Game.Path) UpdateHeroArt(cover);
                }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) { Logger.WriteLine("Library cover preview: " + ex.GetType().Name); }
    }

    private LibraryGame? Current => selected >= 0 && selected < visibleGames.Count ? visibleGames[selected].Game : null;

    private void Select(int index, bool focus)
    {
        int prior = selected;
        if (selected >= 0 && selected < visibleGames.Count) visibleGames[selected].Button.Activated = false;
        selected = index >= 0 && index < visibleGames.Count ? index : -1;
        var game = Current;
        favorite.Enabled = artwork.Enabled = game != null && !launching;
        play.Enabled = game != null && !launching && LibraryLauncher.Actions(game).Count > 0;
        if (game == null)
        {
            trailer.Stop();
            UpdateHeroArt(null);
            details.Text = "No games match this view.";
            return;
        }
        var item = visibleGames[selected];
        item.Button.BorderColor = CosmicAccent;
        item.Button.Activated = true;
        if (focus)
        {
            item.Button.Focus();
            cards.ScrollControlIntoView(item.Button.Parent);
        }
        var state = library.Get(game.Path);
        if (prior != selected || !focus)
        {
            UpdateHeroArt(item.Cover.Image);
            trailer.Select(state.Metadata?.LocalVideo);
        }
        favorite.Text = state.Favorite ? "Remove favorite" : "Favorite";
        string last = state.LastPlayed?.ToLocalTime().ToString("g") ?? "Never";
        details.Text = $"{game.Name}\n\n{state.Platform}\nLast played: {last}\nPlaytime: {TimeSpan.FromSeconds(state.PlayedSeconds):g}\n\n{game.Path}";
        if (state.Metadata is { } metadata)
            details.Text += $"\n\n{metadata.Genres}\n{metadata.Released}\n{metadata.Developers}\n\n{metadata.Description}";
        status.Text = $"{matching.Count} games · D-pad or left stick to browse · A to play · B to return";
    }

    private void UpdateHeroArt(Image? cover)
    {
        var previous = heroArt.Image;
        heroArt.Image = cover == null ? null : (Image)cover.Clone();
        previous?.Dispose();
    }

    private void ToggleFavorite()
    {
        if (Current is not { } game) return;
        var state = library.Get(game.Path);
        library.Save(game.Path, state with { Favorite = !state.Favorite });
        if (favorites.Checked) ResetPage();
        else Select(selected, false);
    }

    private async void AddGame()
    {
        using var picker = new OpenFileDialog { Filter = "Windows executables (*.exe)|*.exe", CheckFileExists = true, RestoreDirectory = true };
        if (picker.ShowDialog(this) != DialogResult.OK) return;
        string path = picker.FileName;
        library.Add(path);
        RefreshPlatforms();
        automaticArtwork?.Cancel();
        automaticArtwork?.Dispose();
        automaticArtwork = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var token = automaticArtwork.Token;
        try
        {
            var game = new LibraryGame(path, null, Path.GetFileNameWithoutExtension(path));
            var match = await LibraryMetadataProviders.FindAsync(game, game.Name, AppConfig.Is("cosmic_igdb_first"), token);
            token.ThrowIfCancellationRequested();
            if (match != null)
            {
                var state = library.Get(path);
                library.Save(path, state with { Metadata = (state.Metadata ?? new()).FillFrom(match) });
            }
            foreach (var kind in Enum.GetValues<CosmicArtwork.Kind>())
            {
                if (File.Exists(CosmicArtwork.Slots(path, kind))) continue;
                var choices = await CosmicArtwork.SearchAsync(path, Path.GetFileNameWithoutExtension(path), kind, true, token);
                foreach (var choice in choices)
                {
                    try
                    {
                        await CosmicArtwork.SaveAsync(path, kind, choice.Source, token, replace: false);
                        break;
                    }
                    catch (Exception ex) when (!token.IsCancellationRequested && ex is HttpRequestException or IOException or ArgumentException) { }
                }
            }
            if (!IsDisposed && Visible) ResetPage();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) { Logger.WriteLine("New library artwork: " + ex.GetType().Name); }
    }

    private void EditArtwork()
    {
        if (Current is not { } game) return;
        using var dialog = new CosmicArtworkDialog(game.Path, game.Name);
        if (dialog.ShowDialog(this) == DialogResult.OK && dialog.GameTitle.Length > 0)
            library.UpdateTitle(game.Path, dialog.GameTitle);
        ResetPage();
    }

    private void EditActions()
    {
        if (Current is not { } game) return;
        using var editor = new LibraryActionsForm(game);
        if (editor.ShowDialog(this) != DialogResult.OK) return;
        library.Update(game with { Actions = editor.Actions });
        ResetPage();
    }

    private async Task ImportGamesAsync()
    {
        using var importer = new LibraryImportForm();
        if (importer.ShowDialog(this) != DialogResult.OK) return;
        await ImportGamesAsync(importer.Selected);
    }

    private async Task RescanSavedRomsAsync()
    {
        var token = libraryLifetime.Token;
        try
        {
            var candidates = await Task.Run(() => LibraryImport.SavedScans()
                .Where(scan => File.Exists(scan.Emulator) && Directory.Exists(scan.RomDirectory))
                .SelectMany(scan => LibraryImport.ScanRoms(scan, token)).Take(3000).ToArray(), token);
            if (!IsDisposed && !token.IsCancellationRequested && candidates.Length > 0)
                await ImportGamesAsync(candidates);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) { if (!IsDisposed) status.Text = "Saved scan could not complete. " + ex.Message; }
    }

    private async Task ImportGamesAsync(IEnumerable<ImportedGame> candidates)
    {
        var selected = candidates.DistinctBy(item => item.Game.Path, StringComparer.OrdinalIgnoreCase).ToArray();
        var formats = selected.ToDictionary(item => item.Game.Path, StringComparer.OrdinalIgnoreCase);
        var imported = library.Import(selected.Select(item => item.Game));
        foreach (var game in imported)
        {
            var state = library.Get(game.Path);
            var item = formats[game.Path];
            library.Save(game.Path, state with { Platform = item.Platform, Metadata = item.Metadata ?? state.Metadata });
        }
        RefreshPlatforms();
        status.Text = imported.Count > 0 ? $"Imported {imported.Count} games." : "No new games to import.";
        var token = libraryLifetime.Token;
        foreach (var game in imported)
        {
            var item = formats[game.Path];
            try
            {
                if (item.Artwork != null)
                    foreach (var (kind, file) in item.Artwork)
                        await CosmicArtwork.SaveAsync(game.Path, kind, file, token, replace: false);
                if (item.TrailerFile is { } trailerFile)
                {
                    string target = await Task.Run(() => TrailerDownload.ImportLocalAsync(game.Path, trailerFile, token), token);
                    if (IsDisposed || token.IsCancellationRequested) return;
                    var state = library.Get(game.Path);
                    library.Save(game.Path, state with { Metadata = (state.Metadata ?? new()) with { LocalVideo = target } });
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
            catch (Exception ex) { Logger.WriteLine("Read-only import media: " + ex.GetType().Name); }
        }
        if (imported.Count > 0 && bulkMetadata == null) await FillMetadataAsync(imported);
    }

    private void EditMetadata()
    {
        if (Current is not { } game) return;
        using var dialog = new LibraryMetadataForm(game, library.Get(game.Path).Metadata ?? new());
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        if (!string.IsNullOrWhiteSpace(dialog.GameTitle)) library.UpdateTitle(game.Path, dialog.GameTitle);
        var state = library.Get(game.Path);
        library.Save(game.Path, state with { Metadata = dialog.Metadata });
        ResetPage();
    }

    private async Task FillMetadataAsync(IReadOnlyList<LibraryGame>? targets = null)
    {
        if (bulkMetadata != null)
        {
            bulkMetadata.Cancel();
            return;
        }
        var snapshot = (targets ?? matching).ToArray();
        if (snapshot.Length == 0) return;
        using var operation = new CancellationTokenSource();
        bulkMetadata = operation;
        int filled = 0;
        try
        {
            for (int index = 0; index < snapshot.Length; index++)
            {
                operation.Token.ThrowIfCancellationRequested();
                var game = snapshot[index];
                status.Text = $"Metadata {index + 1}/{snapshot.Length}. Select Fill missing metadata to cancel.";
                var match = await LibraryMetadataProviders.FindAsync(game, game.Name, AppConfig.Is("cosmic_igdb_first"), operation.Token);
                operation.Token.ThrowIfCancellationRequested();
                if (match != null)
                {
                    var state = library.Get(game.Path);
                    library.Save(game.Path, state with { Metadata = (state.Metadata ?? new()).FillFrom(match) });
                    filled++;
                }
                await FillArtworkAsync(game, operation.Token);
            }
            if (!IsDisposed)
            {
                ResetPage();
                status.Text = $"Checked {snapshot.Length} games. Found metadata for {filled}.";
            }
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested)
        {
            if (!IsDisposed) status.Text = $"Metadata lookup canceled. Existing results were saved.";
        }
        catch (Exception ex)
        {
            if (!IsDisposed) status.Text = "Metadata lookup stopped. " + ex.Message;
        }
        finally { bulkMetadata = null; }
    }

    private static async Task FillArtworkAsync(LibraryGame game, CancellationToken token)
    {
        foreach (var kind in Enum.GetValues<CosmicArtwork.Kind>())
        {
            token.ThrowIfCancellationRequested();
            if (File.Exists(CosmicArtwork.Slots(game.Path, kind))) continue;
            try
            {
                foreach (var choice in await CosmicArtwork.SearchAsync(game.Path, game.Name, kind, true, token))
                {
                    try
                    {
                        await CosmicArtwork.SaveAsync(game.Path, kind, choice.Source, token, replace: false);
                        break;
                    }
                    catch (Exception ex) when (!token.IsCancellationRequested && ex is HttpRequestException or IOException or ArgumentException) { }
                }
            }
            catch (Exception ex) when (!token.IsCancellationRequested && ex is HttpRequestException or IOException or ArgumentException) { }
        }
    }
    private void EditPlatform()
    {
        if (Current is not { } game) return;
        var current = library.Get(game.Path);
        using var dialog = new RForm
        {
            Text = "Game platform", StartPosition = FormStartPosition.CenterParent,
            ClientSize = new Size(320, 88), FormBorderStyle = FormBorderStyle.FixedDialog
        };
        var platformName = new TextBox { Text = current.Platform, Dock = DockStyle.Top, MaxLength = 70, AccessibleName = "Game platform" };
        var save = new RButton { Text = "Save", DialogResult = DialogResult.OK, Dock = DockStyle.Bottom, Height = 33 };
        dialog.Controls.Add(platformName);
        dialog.Controls.Add(save);
        dialog.AcceptButton = save;
        if (dialog.ShowDialog(this) != DialogResult.OK || string.IsNullOrWhiteSpace(platformName.Text)) return;
        library.Save(game.Path, current with { Platform = platformName.Text.Trim() });
        RefreshPlatforms();
    }

    private async Task LaunchSelectedAsync()
    {
        if (launching || Current is not { } game) return;
        var actions = LibraryLauncher.Actions(game);
        if (actions.Count == 0) return;
        var action = LibraryActionsForm.Choose(this, actions);
        if (action == null) return;
        if (action.Kind == LibraryActionKind.TrustedScript && MessageBox.Show(this,
                $"Run this trusted script?\n\n{action.Target}", "Launch script", MessageBoxButtons.YesNo,
                MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        launching = true;
        Select(selected, false);
        var watch = Stopwatch.StartNew();
        var token = libraryLifetime.Token;
        try
        {
            trailer.Stop();
            var previous = await Task.Run(() => LibraryLauncher.ExistingProcessIds(action.TrackingExecutable), token);
            using var process = await Task.Run(() => LibraryLauncher.Start(action), token);
            if (IsDisposed) return;
            if (game.Profile is int profile) applyProfile(profile);
            Hide();
            beginGameplay();
            using var tracked = !string.IsNullOrWhiteSpace(action.TrackingExecutable)
                ? await Task.Run(() => LibraryLauncher.WaitForTrackedProcessAsync(action.TrackingExecutable, previous, token), token)
                : null;
            var observed = tracked ?? (string.IsNullOrWhiteSpace(action.TrackingExecutable) &&
                action.Kind is LibraryActionKind.Executable or LibraryActionKind.Emulator ? process : null);
            if (observed == null)
            {
                library.MarkPlayed(game.Path, TimeSpan.Zero);
                returnOnClose = false;
                Close();
                return;
            }
            await observed.WaitForExitAsync(token);
            library.MarkPlayed(game.Path, watch.Elapsed);
            if (!IsDisposed)
            {
                Show();
                Activate();
                ResetPage();
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (!IsDisposed) status.Text = "Could not launch the game. " + ex.Message;
        }
        finally
        {
            launching = false;
            if (!IsDisposed) play.Enabled = Current is { } current && LibraryLauncher.Actions(current).Count > 0;
        }
    }

    private void ReadController()
    {
        if (!ContainsFocus) return;
        ushort now = LibraryGamepad.Read();
        int pressed = now & ~previousInput;
        previousInput = now;
        if ((pressed & 0x2000) != 0) Close();
        else if ((pressed & 0x1000) != 0) _ = LaunchSelectedAsync();
        else if ((pressed & 0x000F) != 0)
        {
            int columns = cards.WrapContents ? Math.Max(1, (cards.ClientSize.Width - 16) / 192) : 1;
            int delta = (pressed & 4) != 0 ? -1 : (pressed & 8) != 0 ? 1 : (pressed & 1) != 0 ? -columns : columns;
            MoveSelection(delta);
        }
    }

    private void MoveSelection(int delta)
    {
        int index = selected + delta;
        if (index >= visibleGames.Count && next.Enabled) ChangePage(1);
        else if (index < 0 && previous.Enabled) ChangePage(-1, true);
        else if (visibleGames.Count > 0) Select(Math.Clamp(index, 0, visibleGames.Count - 1), true);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keys)
    {
        if (keys == Keys.Escape) { Close(); return true; }
        if (ActiveControl is not (TextBoxBase or ComboBox))
        {
            if (keys == Keys.Left) { MoveSelection(-1); return true; }
            if (keys == Keys.Right) { MoveSelection(1); return true; }
            if (keys == Keys.Enter && Current != null) { _ = LaunchSelectedAsync(); return true; }
        }
        return base.ProcessCmdKey(ref msg, keys);
    }
}
