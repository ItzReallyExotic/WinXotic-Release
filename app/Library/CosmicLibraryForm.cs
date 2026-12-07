using GHelper.UI;
using System.Diagnostics;

namespace GHelper.Library;

internal sealed partial class CosmicLibraryForm : RForm
{
    private const int PageSize = 24;
    private readonly GameLibrary library;
    private readonly Action<int> applyProfile;
    private readonly Action returnToHud;
    private readonly TextBox search = new() { PlaceholderText = "Find a game", AccessibleName = "Search games" };
    private readonly ComboBox platform = new RComboBox { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Platform" };
    private readonly ComboBox view = new RComboBox { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Library view" };
    private readonly ComboBox sort = new RComboBox { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Sort games" };
    private readonly CheckBox favorites = new() { Text = "Favorites", AutoSize = true };
    private readonly FlowLayoutPanel cards = new() { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(8) };
    private readonly Label details = new() { Dock = DockStyle.Fill, Padding = new Padding(14), AutoEllipsis = true };
    private readonly Label status = new() { Dock = DockStyle.Bottom, Height = 30, Padding = new Padding(8) };
    private readonly Button play;
    private readonly Button favorite;
    private readonly Button artwork;
    private readonly Button previous;
    private readonly Button next;
    private readonly Button mediaButton;
    private readonly System.Windows.Forms.Timer gamepad = new() { Interval = 65 };
    private readonly List<(LibraryGame Game, RButton Button, PictureBox Cover)> visibleGames = [];
    private readonly PictureBox heroArt = new() { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom };
    private readonly PictureBox heroLogo = new() { Dock = DockStyle.Top, Height = 88, SizeMode = PictureBoxSizeMode.Zoom };
    private CancellationTokenSource? heroLoad;
    private readonly LibraryTrailer trailer;
    private readonly LibraryMediaQueue media;
    private readonly HashSet<string> markedGames = new(StringComparer.OrdinalIgnoreCase);
    private readonly ContextMenuStrip libraryMenu;
    private IReadOnlyList<LibraryGame> matching = [];
    private CancellationTokenSource? artworkLoad;
    private int page;
    private int selected = -1;
    private ushort previousInput;
    private int heldDirection;
    private long nextRepeat;
    private bool building;
    private bool launching;
    private bool closing;
    private bool returnOnClose = true;
    private readonly CancellationTokenSource libraryLifetime = new();

    internal CosmicLibraryForm(GameLibrary library, Rectangle bounds, Action<int> applyProfile, Action returnToHud)
    {
        this.library = library;
        this.applyProfile = applyProfile;
        this.returnToHud = returnToHud;
        media = new LibraryMediaQueue(library, message => status.Text = message, RefreshMedia);
        Text = "WinXotic Game Library";
        Icon = WinXoticBrand.AppIcon;
        StartPosition = FormStartPosition.Manual;
        Bounds = bounds;
        FormBorderStyle = FormBorderStyle.None;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96, 96);
        ShowInTaskbar = false;
        KeyPreview = true;

        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(12), WrapContents = true };
        var title = new Label { Text = "WinXotic Game Library", AutoSize = true, Font = new Font(Font.FontFamily, 18, FontStyle.Bold),
            ForeColor = CosmicAccent, Margin = new Padding(3, 4, 18, 4) };
        view.Items.AddRange(["Cover row", "Grid"]);
        sort.Items.AddRange(["Title", "Recently played"]);
        view.SelectedIndex = sort.SelectedIndex = 0;
        search.Width = 210;
        platform.Width = 130;
        mediaButton = new RButton { Text = "Media and metadata", AccessibleName = "Media and metadata", AutoSize = true, MinimumSize = new Size(88, 34) };
        libraryMenu = MediaMenu();
        mediaButton.Click += (_, _) => libraryMenu.Show(mediaButton, new Point(0, mediaButton.Height));
        toolbar.Controls.AddRange([search, platform, view, sort, favorites,
            Button("Add game", AddGame), Button("Bulk import", async () => await ImportGamesAsync()), mediaButton]);
        var header = new Panel { Dock = DockStyle.Top, Height = 56, Padding = new Padding(12, 8, 12, 8) };
        var back = Button("Return to WinXotic", Close);
        back.Dock = DockStyle.Right;
        header.Controls.Add(back);
        title.Dock = DockStyle.Left;
        header.Controls.Add(title);

        play = Button("Play", async () => await LaunchSelectedAsync());
        favorite = Button("Favorite", ToggleFavorite);
        artwork = Button("Game artwork", EditArtwork);
        previous = Button("Previous", () => ChangePage(-1));
        next = Button("Next", () => ChangePage(1));
        var footer = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 51, Padding = new Padding(8) };
        var options = new RButton { Text = "Game options", AccessibleName = "Game options", AutoSize = true, MinimumSize = new Size(88, 34) };
        options.Click += (_, _) =>
        {
            if (Current is { } game) ShowGameMenu(game, options, new Point(0, options.Height));
        };
        footer.Controls.AddRange([play, favorite, artwork, options, previous, next]);
        var content = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        content.RowStyles.Add(new RowStyle(SizeType.Percent, 58));
        content.RowStyles.Add(new RowStyle(SizeType.Percent, 42));
        var showcase = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Padding = new Padding(12, 0, 12, 0) };
        showcase.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 32));
        showcase.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 68));
        var info = new Panel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(22, 22, 32), Padding = new Padding(6, 12, 6, 6) };
        var hero = new Panel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(17, 19, 28) };
        hero.Controls.Add(heroArt);
        trailer = new LibraryTrailer(hero, heroArt);
        info.Controls.Add(details);
        info.Controls.Add(heroLogo);
        showcase.Controls.Add(info, 0, 0);
        showcase.Controls.Add(hero, 1, 0);
        content.Controls.Add(showcase, 0, 0);
        content.Controls.Add(cards, 0, 1);
        view.SelectedIndexChanged += (_, _) =>
        {
            content.RowStyles[0].Height = view.SelectedIndex == 0 ? 58 : 37;
            content.RowStyles[1].Height = 100 - content.RowStyles[0].Height;
        };
        Controls.Add(content);
        Controls.Add(status);
        Controls.Add(footer);
        Controls.Add(toolbar);
        Controls.Add(header);

        search.TextChanged += (_, _) => ResetPage();
        platform.SelectedIndexChanged += (_, _) => ResetPage();
        view.SelectedIndexChanged += (_, _) => ResetPage();
        sort.SelectedIndexChanged += (_, _) => ResetPage();
        favorites.CheckedChanged += (_, _) => ResetPage();
        Shown += async (_, _) =>
        {
            Bounds = bounds;
            RefreshPlatforms();
            Select(0, true);
            media.ResumeWork();
            if (AppConfig.Is("cosmic_rescan_roms")) await RescanSavedRomsAsync();
        };
        VisibleChanged += (_, _) =>
        {
            gamepad.Enabled = Visible;
            media.Suspend(!Visible);
            if (!Visible)
            {
                artworkLoad?.Cancel();
                heroLoad?.Cancel();
                trailer.Stop();
                previousInput = 0;
            }
        };
        gamepad.Tick += (_, _) => ReadController();
        Deactivate += (_, _) => trailer.Stop();
        Activated += (_, _) =>
        {
            if (!launching && Current is { } current) trailer.Select(library.Get(current.Path).Metadata?.LocalVideo);
        };
        FormClosed += (_, args) =>
        {
            closing = true;
            artworkLoad?.Cancel();
            artworkLoad?.Dispose();
            artworkLoad = null;
            media.Dispose();
            libraryMenu.Dispose();
            gameMenu?.Dispose();
            libraryLifetime.Cancel();
            libraryLifetime.Dispose();
            gamepad.Dispose();
            trailer.Dispose();
            heroLoad?.Cancel();
            heroLoad?.Dispose();
            heroLoad = null;
            heroArt.Image?.Dispose();
            heroLogo.Image?.Dispose();
            foreach (var item in visibleGames) item.Cover.Image?.Dispose();
            if (returnOnClose && args.CloseReason == CloseReason.UserClosing) returnToHud();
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
            int Scale(int value) => (int)Math.Round(value * DeviceDpi / 96d);
            int height = Math.Clamp(cards.ClientSize.Height - Scale(39), Scale(115), Scale(285));
            var tile = new Panel { Width = height * 2 / 3, Height = height, Margin = new Padding(Scale(6)), Padding = new Padding(Scale(3)),
                BackColor = Color.FromArgb(33, 34, 50) };
            var image = new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom };
            var button = new RButton { Dock = DockStyle.Bottom, Text = game.Name, AccessibleName = game.Name, Height = Scale(34) };
            button.Click += (_, _) => Select(index, true);
            button.Enter += (_, _) => Select(index, false);
            image.Click += (_, _) => Select(index, true);
            void OpenTileMenu(object? sender, MouseEventArgs eventArgs)
            {
                if (eventArgs.Button != MouseButtons.Right || sender is not Control target) return;
                Select(index, false);
                ShowGameMenu(game, target, eventArgs.Location);
            }
            image.MouseUp += OpenTileMenu;
            button.MouseUp += OpenTileMenu;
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
                else ReplaceImage(game.Cover, cover);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) { Logger.WriteLine("Library cover preview: " + ex.GetType().Name); }
    }

    private LibraryGame? Current => selected >= 0 && selected < visibleGames.Count ? visibleGames[selected].Game : null;

    private void Select(int index, bool focus)
    {
        if (closing || IsDisposed || Disposing) return;
        int prior = selected;
        if (selected >= 0 && selected < visibleGames.Count)
        {
            var old = visibleGames[selected].Button;
            old.Activated = false;
            old.Parent.BackColor = Color.FromArgb(33, 34, 50);
        }
        selected = index >= 0 && index < visibleGames.Count ? index : -1;
        var game = Current;
        favorite.Enabled = artwork.Enabled = game != null && !launching;
        play.Enabled = game != null && !launching && LibraryLauncher.Actions(game).Count > 0;
        if (game == null)
        {
            heroLoad?.Cancel();
            trailer.Stop();
            UpdateHeroArt(null);
            ReplaceImage(heroLogo, null);
            details.Text = "No games match this view.";
            return;
        }
        var item = visibleGames[selected];
        item.Button.BorderColor = CosmicAccent;
        item.Button.Activated = true;
        item.Button.Parent.BackColor = CosmicAccent;
        if (focus)
        {
            item.Button.Focus();
            cards.ScrollControlIntoView(item.Button.Parent);
        }
        var state = library.Get(game.Path);
        if (prior != selected || !focus)
        {
            heroLoad?.Cancel();
            heroLoad?.Dispose();
            heroLoad = new CancellationTokenSource();
            ReplaceImage(heroLogo, null);
            UpdateHeroArt(item.Cover.Image);
            _ = LoadHeroAsync(game.Path, heroLoad.Token);
            if (!launching && ContainsFocus) trailer.Select(state.Metadata?.LocalVideo);
        }
        favorite.Text = state.Favorite ? "Remove favorite" : "Favorite";
        string last = state.LastPlayed?.ToLocalTime().ToString("g") ?? "Never";
        details.Text = $"{game.Name}\n\n{state.Platform}\nLast played: {last}\nPlaytime: {TimeSpan.FromSeconds(state.PlayedSeconds):g}";
        if (state.Metadata is { } metadata)
            details.Text += $"\n\n{metadata.Genres}\n{metadata.Released}\n{metadata.Developers}\n\n{metadata.Description}";
        status.Text = $"{matching.Count} games · D-pad Browse · A Confirm · B Return · X Media · Y Game options";
    }

    private void UpdateHeroArt(Image? cover)
    {
        ReplaceImage(heroArt, cover == null ? null : (Image)cover.Clone());
    }

    private static void ReplaceImage(PictureBox target, Image? image)
    {
        var previous = target.Image;
        target.Image = image;
        previous?.Dispose();
    }

    private async Task LoadHeroAsync(string path, CancellationToken token)
    {
        try
        {
            var background = await CosmicArtwork.ReadThumbnailAsync(path, CosmicArtwork.Kind.Banner, 1280, token)
                ?? await CosmicArtwork.ReadThumbnailAsync(path, CosmicArtwork.Kind.Cover, 480, token);
            if (token.IsCancellationRequested) { background?.Dispose(); return; }
            ReplaceImage(heroArt, background);
            var logo = await CosmicArtwork.ReadThumbnailAsync(path, CosmicArtwork.Kind.Logo, 480, token);
            if (token.IsCancellationRequested) logo?.Dispose();
            else ReplaceImage(heroLogo, logo);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) { Logger.WriteLine("Library showcase: " + ex.GetType().Name); }
    }

    private void ToggleFavorite()
    {
        if (Current is not { } game) return;
        var state = library.Get(game.Path);
        library.Save(game.Path, state with { Favorite = !state.Favorite });
        if (favorites.Checked) ResetPage();
        else Select(selected, false);
    }

    private void AddGame()
    {
        using var picker = new OpenFileDialog { Filter = "Windows executables (*.exe)|*.exe", CheckFileExists = true, RestoreDirectory = true };
        if (LibraryDialog.ShowPicker(this, picker) != DialogResult.OK) return;
        var imported = library.Import([new LibraryGame(picker.FileName, null, null)]);
        QueueImported(imported);
        RefreshPlatforms();
    }

    private void QueueImported(IReadOnlyList<LibraryGame> imported, bool start = true) =>
        media.Enqueue(imported, AppConfig.IsNotFalse("cosmic_metadata_auto"),
            AppConfig.IsNotFalse("cosmic_trailer_auto_download"), start: start);

    internal void QueueHudGame(string path) => QueueImported(library.Games()
        .Where(game => game.Path.Equals(path, StringComparison.OrdinalIgnoreCase)).ToArray());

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
        QueueImported(imported, start: false);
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
        media.ResumeWork();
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

    internal static async Task FillArtworkAsync(LibraryGame game, CancellationToken token)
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
        using var dialog = new LibraryDialog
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
        if (action.Kind == LibraryActionKind.TrustedScript && LibraryDialog.ShowMessage(this,
                $"Run this trusted script?\n\n{action.Target}", "Launch script", MessageBoxButtons.YesNo,
                MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        launching = true;
        MediaDependencies.Gameplay = true;
        media.Suspend(true);
        play.Enabled = false;
        var watch = Stopwatch.StartNew();
        var token = libraryLifetime.Token;
        try
        {
            trailer.Stop();
            var previous = await Task.Run(() => LibraryLauncher.ExistingProcessIds(action.TrackingExecutable), token);
            using var process = await Task.Run(() => LibraryLauncher.Start(action), token);
            if (closing || IsDisposed) return;
            if (game.Profile is int profile) applyProfile(profile);
            Hide();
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
            if (!closing && !IsDisposed)
            {
                Show(Owner);
                Activate();
                ResetPage();
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (!closing && !IsDisposed)
            {
                if (!Visible) Show(Owner);
                Select(selected, false);
                status.Text = "Could not launch the game. " + ex.Message;
            }
        }
        finally
        {
            launching = false;
            MediaDependencies.Gameplay = false;
            if (!closing && !IsDisposed && Visible)
            {
                media.Suspend(false);
                Select(selected, false);
            }
        }
    }

    private void ReadController()
    {
        ushort now = LibraryGamepad.Read();
        int pressed = now & ~previousInput;
        previousInput = now;
        var menu = gameMenu is { Visible: true } ? gameMenu : libraryMenu.Visible ? libraryMenu : null;
        if (menu != null && Enabled)
        {
            if ((pressed & 0x2000) != 0) menu.Close();
            else if ((pressed & 0x1000) != 0 && menu.Items.Cast<ToolStripItem>().FirstOrDefault(item => item.Selected) is { } selectedItem)
            {
                menu.Close();
                selectedItem.PerformClick();
            }
            else if ((pressed & 0x0003) != 0)
                menu.GetNextItem(menu.Items.Cast<ToolStripItem>().FirstOrDefault(item => item.Selected),
                    (pressed & 1) != 0 ? ArrowDirection.Up : ArrowDirection.Down)?.Select();
            return;
        }
        if (!ContainsFocus || !Enabled) return;
        if ((pressed & 0x2000) != 0)
        {
            if (ActiveControl is ComboBox { DroppedDown: true } dropdown) dropdown.DroppedDown = false;
            else Close();
        }
        else if ((pressed & 0x4000) != 0) mediaButton.PerformClick();
        else if ((pressed & 0x0010) != 0)
        {
            if (cards.ContainsFocus) platform.Focus();
            else Select(selected, true);
        }
        else if ((pressed & 0x8000) != 0 && Current is { } game)
            ShowGameMenu(game, visibleGames[selected].Button, Point.Empty);
        else if ((pressed & 0x1000) != 0)
        {
            if (cards.ContainsFocus) _ = LaunchSelectedAsync();
            else if (ActiveControl is IButtonControl button) button.PerformClick();
            else if (ActiveControl is ComboBox combo) combo.DroppedDown = !combo.DroppedDown;
            else if (ActiveControl is CheckBox check) check.Checked = !check.Checked;
        }
        else
        {
            int direction = now & 0x000F;
            if (direction == 0) { heldDirection = 0; return; }
            long time = Environment.TickCount64;
            if (direction == heldDirection && time < nextRepeat) return;
            nextRepeat = time + (direction == heldDirection ? 130 : 350);
            heldDirection = direction;
            if (!cards.ContainsFocus && selected >= 0)
            {
                bool forward = (direction & 0x0005) == 0;
                if (ActiveControl is ComboBox { DroppedDown: true } combo && combo.Items.Count > 0)
                    combo.SelectedIndex = Math.Clamp(combo.SelectedIndex + (forward ? 1 : -1), 0, combo.Items.Count - 1);
                else SelectNextControl(ActiveControl, forward, true, true, true);
                return;
            }
            int delta = (direction & 4) != 0 ? -1 : (direction & 8) != 0 ? 1 : (direction & 1) != 0 ? -Columns : Columns;
            MoveSelection(delta);
        }
    }

    private int Columns => cards.WrapContents && cards.Controls.Count > 0
        ? Math.Max(1, (cards.ClientSize.Width - cards.Padding.Horizontal) /
            (cards.Controls[0].Width + cards.Controls[0].Margin.Horizontal)) : 1;

    private void MoveSelection(int delta)
    {
        int index = selected + delta;
        if (index >= visibleGames.Count && next.Enabled) ChangePage(1);
        else if (index < 0 && previous.Enabled) ChangePage(-1, true);
        else if (visibleGames.Count > 0) Select(Math.Clamp(index, 0, visibleGames.Count - 1), true);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keys)
    {
        if (keys == Keys.Escape && ActiveControl is not ComboBox { DroppedDown: true }) { Close(); return true; }
        if (cards.ContainsFocus)
        {
            if (keys == Keys.Left) { MoveSelection(-1); return true; }
            if (keys == Keys.Right) { MoveSelection(1); return true; }
            if (keys == Keys.Up) { MoveSelection(-Columns); return true; }
            if (keys == Keys.Down) { MoveSelection(Columns); return true; }
            if (keys == Keys.Enter && Current != null) { _ = LaunchSelectedAsync(); return true; }
        }
        return base.ProcessCmdKey(ref msg, keys);
    }
}
