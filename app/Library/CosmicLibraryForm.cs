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
    private readonly ComboBox installation = new RComboBox { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Installation status", Width = 142 };
    private readonly ComboBox source = new RComboBox { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Game source", Width = 125 };
    private HashSet<int> installedSteamGames = [];
    private readonly CheckBox favorites = new() { Text = "Favorites", AutoSize = true };
    private readonly LibraryScrollSurfaces.Carousel cards = new() { AutoScroll = true, Padding = new Padding(8) };
    private readonly Label details = new() { Dock = DockStyle.Fill, Padding = new Padding(14), AutoEllipsis = true };
    private readonly Label status = new() { Dock = DockStyle.Bottom, Height = 30, Padding = new Padding(8) };
    private readonly Button play;
    private readonly Button favorite;
    private readonly Button artwork;
    private readonly Button previous;
    private readonly Button next;
    private readonly Button mediaButton;
    private readonly Button trailerAction;
    private readonly Button browsingMode;
    private readonly Button addGame;
    private readonly Label gameHeading = new() { Dock = DockStyle.Top, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
    private bool fullscreenBrowsing = AppConfig.IsNotFalse("cosmic_library_cinematic");
    private Action? updateBrowsingLayout;
    private readonly System.Windows.Forms.Timer gamepad = new() { Interval = 65 };
    private readonly List<(LibraryGame Game, RButton Button, PictureBox Cover)> visibleGames = [];
    private readonly PictureBox heroArt = new LibraryBackdrop { Dock = DockStyle.Fill, BackColor = Color.FromArgb(17, 19, 28) };
    private readonly LibraryBackdrop heroLogo = new() { Dock = DockStyle.Top, Height = 88, SizeMode = PictureBoxSizeMode.Zoom,
        Visible = false, FillFrame = false };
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
        var title = new Label { Text = "WinXotic", AutoSize = true, Font = new Font(Font.FontFamily, 18, FontStyle.Bold),
            ForeColor = CosmicAccent, Margin = new Padding(3, 4, 18, 4) };
        view.Items.AddRange(["Cover row", "Grid"]);
        sort.Items.AddRange(["Title", "Recently played"]);
        installation.Items.AddRange(["All games", "Installed", "Uninstalled", "Unknown status"]);
        source.Items.AddRange(["All sources", "Steam", "PC files", "ROMs", "Other"]);
        installation.SelectedIndex = source.SelectedIndex = 0;
        view.SelectedIndex = sort.SelectedIndex = 0;
        search.Width = 210;
        platform.Width = 130;
        mediaButton = LibraryButton("Media and metadata", 3);
        libraryMenu = MediaMenu();
        mediaButton.Click += (_, _) => libraryMenu.Show(mediaButton, new Point(0, mediaButton.Height));
        toolbar.Controls.AddRange([search, platform, source, installation, view, sort, favorites,
            Button("Bulk import", async () => await ImportGamesAsync(), 4), Button("Appearance", ChooseAppearance, 2), mediaButton,
            Button("Trailer settings", () => OpenMediaSettings(true), 6)]);
        var header = new Panel { Dock = DockStyle.Top, Height = 68, Padding = new Padding(16, 9, 16, 9) };
        var back = Button("Return to WinXotic", Close, 7);
        back.Dock = DockStyle.Right;
        header.Controls.Add(back);
        browsingMode = Button("Fullscreen browsing", ToggleBrowsingMode, 1);
        browsingMode.Dock = DockStyle.Right;
        header.Controls.Add(browsingMode);
        addGame = Button("Add game", AddGame, 4);
        addGame.Dock = DockStyle.Right;
        header.Controls.Add(addGame);
        var trailerSettings = Button("Trailer settings", () => OpenMediaSettings(true), 6);
        trailerSettings.Dock = DockStyle.Right;
        header.Controls.Add(trailerSettings);
        title.Dock = DockStyle.Left;
        var consoleTabsPanel = BuildConsoleTabs();
        header.Controls.Add(consoleTabsPanel);
        header.Controls.Add(title);

        play = Button("Play", async () => await LaunchSelectedAsync(), 0, primary: true);
        gameHub = Button("Game details", OpenGameHub, 1);
        favorite = Button("Favorite", ToggleFavorite, 3);
        artwork = Button("Game artwork", EditArtwork, 5);
        previous = Button("Previous", () => ChangePage(-1), 7);
        next = Button("Next", () => ChangePage(1), 4);
        var footer = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(4, 4, 4, 4) };
        var options = LibraryButton("Game options", 2);
        options.Click += (_, _) =>
        {
            if (Current is { } game) ShowGameMenu(game, options, new Point(0, options.Height));
        };
        trailerAction = Button("Play trailer", ToggleTrailerPlayback, 6);
        footer.Controls.AddRange([play, gameHub, favorite, artwork, options, trailerAction, previous, next]);
        var content = new Panel { Dock = DockStyle.Fill };
        var info = new Panel { BackColor = Color.FromArgb(22, 22, 32), Padding = new Padding(6, 12, 6, 6) };
        var shelf = new Panel { BackColor = Color.FromArgb(17, 19, 28) };
        var backdrop = new Panel
        {
            Name = "LibraryTrailerBackground", Bounds = ClientRectangle, BackColor = heroArt.BackColor,
            Enabled = false,
            Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right
        };
        backdrop.Controls.Add(heroArt);
        trailer = new LibraryTrailer(backdrop, heroArt);
        trailer.StateChanged += UpdateTrailerAction;
        ConfigureCinematic();
        gameHeading.Height = 44;
        gameHeading.Font = new Font(Font.FontFamily, 22, FontStyle.Bold);
        gameHeading.ForeColor = RForm.foreMain;
        gameHeading.Padding = new Padding(10, 0, 5, 0);
        info.Controls.Add(details);
        info.Controls.Add(heroLogo);
        info.Controls.Add(gameHeading);
        shelf.Controls.Add(cards);
        content.Controls.Add(info);
        content.Controls.Add(shelf);
        void LayoutForeground()
        {
            int inset = LibraryPixels(fullscreenBrowsing ? 22 : 12);
            int width = Math.Max(0, content.ClientSize.Width - inset * 2);
            if (fullscreenBrowsing)
            {
                int shelfHeight = Math.Min(LibraryPixels((int)((UseTrailerLoversLayout ? 210 : 238) -
                    cinematicProgress * (UseTrailerLoversLayout ? 112 : 128))),
                    content.ClientSize.Height * 34 / 100);
                int shelfTop = Math.Max(inset, content.ClientSize.Height - shelfHeight - inset);
                int infoWidth = width * (UseTrailerLoversLayout ? 44 : 34) / 100;
                int infoHeight = Math.Min(LibraryPixels((int)(245 - cinematicProgress * 144)), Math.Max(0, content.ClientSize.Height - inset * 2));
                if (UseConsoleLayout)
                {
                    shelfHeight = Math.Min(LibraryPixels((int)(192 - cinematicProgress * 82)), content.ClientSize.Height / 3);
                    shelf.Bounds = new Rectangle(inset, inset, width, shelfHeight);
                    heroLogo.Height = LibraryPixels((int)(116 - cinematicProgress * 69));
                    details.Visible = false;
                    infoHeight = Math.Min(LibraryPixels((int)(270 - cinematicProgress * 95)),
                        Math.Max(0, content.ClientSize.Height - shelf.Bottom - inset * 2));
                    int left = inset + width * 6 / 100;
                    int top = Math.Max(shelf.Bottom + inset, (content.ClientSize.Height - infoHeight) * 4 / 5);
                    info.Bounds = new Rectangle(left, top, Math.Min(width * 68 / 100, width - left), infoHeight);
                }
                else if (UseTrailerLoversLayout)
                {
                    heroLogo.Height = LibraryPixels((int)(66 - cinematicProgress * 36));
                    details.Visible = cinematicProgress < .65;
                    int infoBottom = Math.Max(inset, shelfTop - LibraryPixels(8));
                    info.Bounds = new Rectangle(inset, Math.Max(inset, infoBottom - infoHeight),
                        infoWidth, Math.Min(infoHeight, infoBottom - inset));
                    shelf.Bounds = new Rectangle(inset, shelfTop, width, shelfHeight);
                }
                else
                {
                    info.Bounds = new Rectangle(inset, Math.Max(inset, content.ClientSize.Height - infoHeight - inset),
                        infoWidth, infoHeight);
                    shelf.Bounds = new Rectangle(info.Right + inset, shelfTop, Math.Max(0, width - infoWidth - inset), shelfHeight);
                }
            }
            else
            {
                int height = Math.Max(0, content.ClientSize.Height - inset * 3);
                int infoHeight = height * (view.SelectedIndex == 0 ? 57 : 36) / 100;
                info.Bounds = new Rectangle(inset, inset, width / 3, infoHeight);
                shelf.Bounds = new Rectangle(inset, info.Bottom + inset, width, height - infoHeight);
            }
            var priorRegion = content.Region;
            var clipped = new Region(info.Bounds);
            clipped.Union(shelf.Bounds);
            content.Region = clipped;
            priorRegion?.Dispose();
        }
        void LayoutCarousel()
        {
            Size viewport = shelf.ClientSize;
            cards.Bounds = new Rectangle(0, 0, viewport.Width + SystemInformation.VerticalScrollBarWidth,
                viewport.Height + SystemInformation.HorizontalScrollBarHeight);
        }
        updateBrowsingLayout = () =>
        {
            toolbar.Visible = !fullscreenBrowsing;
            consoleTabsPanel.Visible = fullscreenBrowsing;
            categoryRail.Visible = fullscreenBrowsing && categories.Controls.Count > 0;
            trailerSettings.Visible = fullscreenBrowsing;
            gameHeading.Visible = fullscreenBrowsing;
            details.Visible = true;
            info.BackColor = UseTrailerLoversLayout ? Color.FromArgb(15, 18, 25) : Color.FromArgb(22, 22, 32);
            shelf.BackColor = UseTrailerLoversLayout ? Color.FromArgb(12, 15, 22) : Color.FromArgb(17, 19, 28);
            favorite.Visible = artwork.Visible = !fullscreenBrowsing;
            browsingMode.Text = browsingMode.AccessibleName = fullscreenBrowsing ? "Library tools" : "Fullscreen browsing";
            heroLogo.Height = LibraryPixels(fullscreenBrowsing ? 66 : 88);
            cards.WrapContents = !fullscreenBrowsing && view.SelectedIndex == 1;
            Control actionParent = UseConsoleLayout ? info : this;
            if (footer.Parent != actionParent)
            {
                actionParent.Controls.Add(footer);
                actionParent.Controls.SetChildIndex(footer, 1);
            }
            heroLogo.AlignLeft = UseConsoleLayout;
            heroLogo.Invalidate();
            LayoutCarousel();
            LayoutForeground();
            SizeLibraryTiles();
        };
        layoutForeground = LayoutForeground;
        content.SizeChanged += (_, _) => LayoutForeground();
        shelf.SizeChanged += (_, _) => LayoutCarousel();
        cards.SizeChanged += (_, _) => SizeLibraryTiles();
        cards.Scrolled = () =>
        {
            if (!fullscreenBrowsing) return;
            trailer.Stop();
            RestoreBrowsing(true);
        };
        view.SelectedIndexChanged += (_, _) =>
        {
            cards.WrapContents = !fullscreenBrowsing && view.SelectedIndex == 1;
            LayoutCarousel();
            LayoutForeground();
        };
        Controls.Add(backdrop);
        Controls.Add(content);
        Controls.Add(footer);
        Controls.Add(status);
        Controls.Add(toolbar);
        categoryRail.Controls.Add(categories);
        categoryRail.SizeChanged += (_, _) => categories.Bounds = new Rectangle(0, 0, categoryRail.ClientSize.Width + SystemInformation.VerticalScrollBarWidth,
            categoryRail.ClientSize.Height + SystemInformation.HorizontalScrollBarHeight);
        categories.Bounds = new Rectangle(0, 0, categoryRail.ClientSize.Width + SystemInformation.VerticalScrollBarWidth,
            categoryRail.ClientSize.Height + SystemInformation.HorizontalScrollBarHeight);
        Controls.Add(categoryRail);
        Controls.Add(header);
        backdrop.SendToBack();
        foreach (var surface in new Control[] { content, header, toolbar, status, footer })
            surface.BackColor = Color.FromArgb(17, 19, 28);
        content.HandleCreated += (_, _) => ApplyTrailerLayerOpacity();
        trailerLayers = [content];
        updateBrowsingLayout();

        search.TextChanged += (_, _) => ResetPage();
        platform.SelectedIndexChanged += (_, _) => ResetPage();
        view.SelectedIndexChanged += (_, _) => ResetPage();
        sort.SelectedIndexChanged += (_, _) => ResetPage();
        source.SelectedIndexChanged += (_, _) => ResetPage();
        installation.DropDown += (_, _) => RefreshSteamInstallation();
        installation.SelectedIndexChanged += (_, _) =>
        {
            if (!RefreshSteamInstallation()) ResetPage();
        };
        favorites.CheckedChanged += (_, _) => ResetPage();
        Shown += async (_, _) =>
        {
            Bounds = bounds;
            updateBrowsingLayout();
            ApplyTrailerLayerOpacity();
            RefreshPlatforms();
            Select(0, true);
            if (AppConfig.IsNotFalse("cosmic_trailer_auto_download") && !AppConfig.Is("cosmic_trailer_recovery_queued"))
            {
                media.Enqueue(library.Games().Where(game => !File.Exists(library.Get(game.Path).Metadata?.LocalVideo)),
                    AppConfig.IsNotFalse("cosmic_metadata_auto"), true, start: false);
                AppConfig.Set("cosmic_trailer_recovery_queued", 1);
            }
            media.ResumeWork();
            if (AppConfig.IsNotFalse("cosmic_rescan_roms")) await RescanSavedRomsAsync();
        };
        VisibleChanged += (_, _) =>
        {
            gamepad.Enabled = Visible;
            media.Suspend(!Visible);
            if (!Visible)
            {
                RestoreBrowsing(false);
                artworkLoad?.Cancel();
                heroLoad?.Cancel();
                trailer.Stop();
                previousInput = 0;
            }
        };
        gamepad.Tick += (_, _) => ReadController();
        Deactivate += (_, _) =>
        {
            RestoreBrowsing(false);
            if (AppConfig.IsNotFalse("cosmic_trailer_stop_inactive")) trailer.Stop();
        };
        Activated += (_, _) =>
        {
            if (fullscreenBrowsing) RestoreBrowsing(true);
            else if (!launching && !editingTrailerSettings && !trailersPaused && Current is { } current)
                trailer.Select(library.Get(current.Path).Metadata?.LocalVideo);
        };
        FormClosed += (_, args) =>
        {
            if (closing) return;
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
            cinematicIdle.Dispose();
            cinematicAnimation.Dispose();
            trailer.Dispose();
            heroLoad?.Cancel();
            heroLoad?.Dispose();
            heroLoad = null;
            heroArt.Image?.Dispose();
            heroLogo.Image?.Dispose();
            foreach (var item in visibleGames) item.Cover.Image?.Dispose();
            foreach (var badge in categories.Controls.OfType<Button>()) badge.Image?.Dispose();
            if (returnOnClose && args.CloseReason == CloseReason.UserClosing) returnToHud();
        };
    }

    private static RButton Button(string text, Action action, int color = 0, bool primary = false)
    {
        var button = LibraryButton(text, color, primary);
        button.Click += (_, _) => action();
        return button;
    }

    private static RButton LibraryButton(string text, int color, bool primary = false)
    {
        Color accent = LibraryButtonColors[color];
        return new CosmicLibraryButton(accent, primary)
        {
            Text = text, AccessibleName = text, AutoSize = true, BorderRadius = 14,
            MinimumSize = new Size(primary ? 145 : 108, primary ? 54 : 47),
            Margin = new Padding(5, 2, 5, 2), Padding = new Padding(10, 0, 10, 0),
            BorderColor = accent, Font = primary ? LibraryPrimaryFont : LibraryCommandFont
        };
    }

    private static readonly Font LibraryCommandFont = new("Segoe UI", 10.5f, FontStyle.Regular);
    private static readonly Font LibraryPrimaryFont = new("Segoe UI", 12f, FontStyle.Bold);

    private sealed class CosmicLibraryButton(Color accent, bool primary) : RButton
    {
        protected override void OnPaint(PaintEventArgs e)
        {
            Color outline = Enabled && (primary || Focused) ? accent : RButton.Shift(accent, Color.FromArgb(45, 48, 65), .22f);
            Color surface = primary && Enabled ? Color.FromArgb(14, 57, 64) : Color.FromArgb(26, 29, 42);
            if (BackColor != surface) BackColor = surface;
            if (ForeColor != Color.White) ForeColor = Color.White;
            if (FlatAppearance.BorderColor != outline) FlatAppearance.BorderColor = outline;
            base.OnPaint(e);
        }
    }

    private static readonly Color[] LibraryButtonColors =
    [
        CosmicAccents[0], CosmicAccents[1], CosmicAccents[2], CosmicAccents[3], CosmicAccents[4],
        Color.FromArgb(101, 198, 255), Color.FromArgb(255, 183, 112), Color.FromArgb(245, 125, 153)
    ];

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
        RefreshCategoryRail();
        ResetPage();
    }

    private void ResetPage()
    {
        if (building) return;
        page = 0;
        var games = library.Games().Where(game =>
            game.Name.Contains(search.Text.Trim(), StringComparison.OrdinalIgnoreCase) &&
            (platform.SelectedIndex <= 0 || library.Get(game.Path).Platform == (string?)platform.SelectedItem) &&
            (!(favorites.Checked || consoleView == ConsoleView.Favorites) || library.Get(game.Path).Favorite) &&
            (consoleView != ConsoleView.Recent || library.Get(game.Path).LastPlayed.HasValue) &&
            (collection.Length == 0 || (library.Get(game.Path).Collections ?? []).Contains(collection, StringComparer.OrdinalIgnoreCase)) &&
            (source.SelectedIndex == 0 || source.SelectedIndex == GameSource(game)) &&
            (installation.SelectedIndex == 0 || installation.SelectedIndex == InstallationStatus(game)));
        matching = sort.SelectedIndex == 1 || consoleView == ConsoleView.Recent
            ? games.OrderByDescending(game => library.Get(game.Path).LastPlayed).ThenBy(game => game.Name).ToArray()
            : games.OrderBy(game => game.Name).ToArray();
        Render();
    }

    private bool RefreshSteamInstallation()
    {
        try
        {
            var current = LibraryImport.ScanSteam(CancellationToken.None)
                .Select(game => game.Game.SteamAppId!.Value).ToHashSet();
            if (installedSteamGames.SetEquals(current)) return false;
            installedSteamGames = current;
            if (installation.SelectedIndex != 0) ResetPage();
            return installation.SelectedIndex != 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Logger.WriteLine("Steam installation scan failed: " + ex.Message);
            return false;
        }
    }

    private static int GameSource(LibraryGame game)
    {
        if (game.SteamIdentity.HasValue) return 1;
        if (game.Actions?.Any(action => action.Kind == LibraryActionKind.Emulator) == true) return 3;
        if (Path.IsPathFullyQualified(game.Path) ||
            game.Actions?.Any(action => action.Kind is LibraryActionKind.Executable or LibraryActionKind.Shortcut) == true) return 2;
        return 4;
    }

    private int InstallationStatus(LibraryGame game)
    {
        if (game.SteamIdentity is int id) return installedSteamGames.Contains(id) ? 1 : 2;
        var files = LibraryLauncher.Actions(game).Select(action => action.Kind switch
        {
            LibraryActionKind.Emulator => action.Rom,
            LibraryActionKind.Executable or LibraryActionKind.Shortcut => action.Target,
            _ => null
        }).Where(path => !string.IsNullOrEmpty(path)).ToArray();
        if (files.Length != 0) return files.Any(File.Exists) ? 1 : 2;
        if (Path.IsPathFullyQualified(game.Path)) return File.Exists(game.Path) ? 1 : 2;
        return 3;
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
        cards.WrapContents = !fullscreenBrowsing && view.SelectedIndex == 1;
        cards.FlowDirection = FlowDirection.LeftToRight;
        foreach (var game in matching.Skip(page * PageSize).Take(PageSize))
        {
            int index = visibleGames.Count;
            var tile = new LibraryCoverTile { Margin = new Padding(LibraryPixels(6)), Padding = new Padding(LibraryPixels(3)),
                BackColor = Color.FromArgb(33, 34, 50) };
            var image = new LibraryBackdrop { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, FillFrame = UseConsoleLayout };
            var button = new RButton { Dock = DockStyle.Bottom, Text = game.Name, AccessibleName = game.Name,
                AutoEllipsis = true, Height = LibraryPixels(34) };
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
        SizeLibraryTiles();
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
        gameHub.Enabled = favorite.Enabled = artwork.Enabled = game != null && !launching;
        play.Enabled = game != null && !launching && LibraryLauncher.Actions(game).Count > 0;
        if (game == null)
        {
            heroLoad?.Cancel();
            trailer.Stop();
            UpdateHeroArt(null);
            ReplaceImage(heroLogo, null);
            heroLogo.Hide();
            gameHeading.Text = "";
            details.Text = "No games match this view.";
            return;
        }
        var item = visibleGames[selected];
        if (fullscreenBrowsing && prior != selected) SizeLibraryTiles();
        item.Button.BorderColor = CosmicAccent;
        item.Button.Activated = true;
        item.Button.Parent.BackColor = CosmicAccent;
        if (focus)
        {
            item.Button.Focus();
            cards.ScrollControlIntoView(item.Button.Parent);
        }
        var state = library.Get(game.Path);
        if (fullscreenBrowsing && (focus || prior != selected))
        {
            trailer.Stop();
            RestoreBrowsing(true);
        }
        if (prior != selected || !focus)
        {
            heroLoad?.Cancel();
            heroLoad?.Dispose();
            heroLoad = new CancellationTokenSource();
            ReplaceImage(heroLogo, null);
            heroLogo.Hide();
            UpdateHeroArt(item.Cover.Image);
            _ = LoadHeroAsync(game.Path, heroLoad.Token);
            if (!fullscreenBrowsing && !launching && !trailersPaused && ContainsFocus) trailer.Select(state.Metadata?.LocalVideo);
        }
        UpdateTrailerAction();
        favorite.Text = state.Favorite ? "Remove favorite" : "Favorite";
        string last = state.LastPlayed?.ToLocalTime().ToString("g") ?? "Never";
        gameHeading.Text = game.Name;
        details.Text = fullscreenBrowsing
            ? $"{state.Platform}  ·  {TimeSpan.FromSeconds(state.PlayedSeconds):g} played"
            : $"{game.Name}\n\n{state.Platform}\nLast played: {last}\nPlaytime: {TimeSpan.FromSeconds(state.PlayedSeconds):g}";
        if (state.Metadata is { } metadata)
            details.Text += $"\n\n{metadata.Genres}\n{metadata.Released}\n{metadata.Developers}\n\n{metadata.Description}";
        status.Text = fullscreenBrowsing
            ? $"{(collection.Length == 0 ? "" : collection + " · ")}{matching.Count} games · LB/RB Switch view · A Game details · B Return · X Media · Y Options"
            : $"{matching.Count} games · A Play · B Return · X Media · Y Options · F11 View";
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
            else
            {
                ReplaceImage(heroLogo, logo);
                heroLogo.Visible = logo != null;
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) { Logger.WriteLine("Library showcase: " + ex.GetType().Name); }
    }

    private void ToggleFavorite()
    {
        if (Current is not { } game) return;
        var state = library.Get(game.Path);
        library.Save(game.Path, state with { Favorite = !state.Favorite });
        if (favorites.Checked || consoleView == ConsoleView.Favorites) ResetPage();
        else Select(selected, false);
    }

    private void AddGame()
    {
        using var picker = new OpenFileDialog { Filter = "Windows executables (*.exe)|*.exe", CheckFileExists = true, RestoreDirectory = true };
        if (LibraryDialog.ShowPicker(this, picker) != DialogResult.OK) return;
        var imported = library.Import([new LibraryGame(picker.FileName, null, null)]);
        if (imported.Count == 0)
        {
            status.Text = "That game is already in your library.";
            return;
        }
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
                .SelectMany(scan => LibraryImport.ScanRoms(scan, token)).ToArray(), token);
            if (!IsDisposed && !token.IsCancellationRequested && candidates.Length > 0)
                await ImportGamesAsync(candidates);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) { if (!IsDisposed) status.Text = "Saved scan could not complete. " + ex.Message; }
    }

    private async Task ImportGamesAsync(IEnumerable<ImportedGame> candidates)
    {
        var token = libraryLifetime.Token;
        var requested = candidates.ToArray();
        var existing = library.Games().ToArray();
        ImportedGame[] selected;
        try
        {
            status.Text = "Checking for duplicate games…";
            selected = await Task.Run(() => RomDuplicates.SkipCopies(requested, existing, token), token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
        if (IsDisposed || token.IsCancellationRequested) return;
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
                foreach (var choice in await CosmicArtwork.SearchAsync(game.MetadataIdentity, game.Name, kind, true, token))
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
            if (action.Kind == LibraryActionKind.Emulator && observed.ExitCode != 0)
                throw new InvalidOperationException($"{action.Name} exited with code {observed.ExitCode}. Check the emulator's setup and support for this game.");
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
        else if ((pressed & 0x0300) != 0 && BrowseConsoleTab((pressed & 0x0100) != 0 ? -1 : 1)) return;
        else if ((pressed & 0x4000) != 0)
        {
            var anchor = fullscreenBrowsing ? browsingMode : mediaButton;
            libraryMenu.Show(anchor, new Point(0, anchor.Height));
        }
        else if ((pressed & 0x0010) != 0)
        {
            if (fullscreenBrowsing) { ToggleBrowsingMode(); platform.Focus(); }
            else if (cards.ContainsFocus) platform.Focus();
            else Select(selected, true);
        }
        else if ((pressed & 0x8000) != 0 && Current is { } game)
            ShowGameMenu(game, visibleGames[selected].Button, Point.Empty);
        else if ((pressed & 0x1000) != 0)
        {
            if (cards.ContainsFocus)
            {
                if (fullscreenBrowsing) OpenGameHub();
                else _ = LaunchSelectedAsync();
            }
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
            if (fullscreenBrowsing && cinematicProgress != 0)
            {
                trailer.Stop();
                RestoreBrowsing(true);
            }
            if (fullscreenBrowsing && cards.ContainsFocus)
            {
                if (direction == 1) { addGame.Focus(); return; }
                if (direction == 2) { (play.Enabled ? play : browsingMode).Focus(); return; }
            }
            if (!cards.ContainsFocus)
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
        if (keys == Keys.F11) { ToggleBrowsingMode(); return true; }
        if (keys == Keys.Escape && ActiveControl is not ComboBox { DroppedDown: true }) { Close(); return true; }
        if (fullscreenBrowsing && cinematicProgress != 0 && keys is Keys.Tab or Keys.Up or Keys.Down or Keys.Left or Keys.Right)
        {
            trailer.Stop();
            RestoreBrowsing(true);
        }
        if (cards.ContainsFocus)
        {
            if (keys == Keys.Left) { MoveSelection(-1); return true; }
            if (keys == Keys.Right) { MoveSelection(1); return true; }
            if (keys == Keys.Up) { MoveSelection(-Columns); return true; }
            if (keys == Keys.Down) { MoveSelection(Columns); return true; }
            if (keys == Keys.Enter && Current != null)
            {
                if (fullscreenBrowsing) OpenGameHub();
                else _ = LaunchSelectedAsync();
                return true;
            }
        }
        return base.ProcessCmdKey(ref msg, keys);
    }
}
