using GHelper.UI;

namespace GHelper.Library;

internal sealed partial class CosmicLibraryForm
{
    private enum ConsoleView { Games, Recent, Favorites }
    private ConsoleView consoleView;
    private readonly List<RButton> consoleTabs = [];
    private Button gameHub = null!;
    private string collection = "";
    private bool usingCategoryPlatform;
    private readonly Panel categoryRail = new() { Dock = DockStyle.Top, Height = 52, Visible = false };
    private readonly LibraryScrollSurfaces.Carousel categories = new() { AutoScroll = true, WrapContents = false, Padding = new Padding(16, 0, 12, 0) };
    private bool UseConsoleLayout => fullscreenBrowsing && !trailerLoversTheme;

    private FlowLayoutPanel BuildConsoleTabs()
    {
        var tabs = new FlowLayoutPanel { Dock = DockStyle.Left, AutoSize = true, WrapContents = false };
        foreach (var view in Enum.GetValues<ConsoleView>())
        {
            var tab = Button(view.ToString(), () => SetConsoleView(view), (int)view);
            consoleTabs.Add(tab);
            tabs.Controls.Add(tab);
        }
        consoleTabs[0].Activated = true;
        tabs.Controls.Add(Button("Collections", BrowseCollections, 3));
        return tabs;
    }

    private void SetConsoleView(ConsoleView view)
    {
        if (consoleView == view && collection.Length == 0 && !usingCategoryPlatform) return;
        if (usingCategoryPlatform)
        {
            usingCategoryPlatform = false;
            platform.SelectedIndex = 0;
        }
        collection = "";
        consoleView = view;
        foreach (var tab in consoleTabs)
        {
            tab.Activated = tab.AccessibleName == view.ToString();
        }
        ResetPage();
        if (Current != null && fullscreenBrowsing) Select(selected, true);
    }

    private string[] CollectionNames() => library.Games().SelectMany(game => library.Get(game.Path).Collections ?? [])
        .Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.CurrentCultureIgnoreCase).ToArray();

    private void RefreshCategoryRail()
    {
        foreach (var button in categories.Controls.OfType<Button>().ToArray())
        {
            button.Image?.Dispose();
            button.Dispose();
        }
        var platforms = platform.Items.Cast<string>().Skip(1).ToArray();
        var collections = CollectionNames();
        for (int index = 0; index < platforms.Length + collections.Length; index++)
        {
            bool isPlatform = index < platforms.Length;
            string label = isPlatform ? platforms[index] : collections[index - platforms.Length];
            var badge = Button(label, () =>
            {
                SetConsoleView(ConsoleView.Games);
                if (isPlatform)
                {
                    usingCategoryPlatform = true;
                    platform.SelectedItem = label;
                }
                else
                {
                    platform.SelectedIndex = 0;
                    collection = label;
                }
                ResetPage();
                if (Current != null) Select(selected, true);
            }, index % LibraryButtonColors.Length);
            badge.AccessibleName = $"{(isPlatform ? "Platform" : "Collection")}: {label}";
            badge.Image = ReadConsoleLogo(label);
            if (badge.Image != null) badge.Text = "";
            categories.Controls.Add(badge);
        }
        categoryRail.Visible = fullscreenBrowsing && categories.Controls.Count > 0;
    }

    private static Image? ReadConsoleLogo(string category)
    {
        string key = category.Trim().ToLowerInvariant();
        string? file = key switch
        {
            "gba" or "game boy advance" => "Nintendo Game Boy Advance",
            "gbc" or "game boy color" => "Nintendo Game Boy Color",
            "n64" => "Nintendo 64",
            "gamecube" or "ngc" => "Nintendo GameCube",
            "wii" => "Nintendo Wii",
            "switch" => "Nintendo Switch",
            "ps2" or "playstation 2" => "Playstation 2",
            "psp" or "playstation portable" => "Sony PlayStation Portable",
            "360" or "x360" => "Xbox 360",
            _ => null
        };
        if (file == null && (category.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || category.Contains(".."))) return null;
        var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Playnite", "Themes", "Fullscreen", "TrailerLovers", "Images", (file ?? category.Trim()) + ".png");
        if (!File.Exists(path)) return null;
        try
        {
            using var image = Image.FromFile(path);
            double scale = Math.Min(88d / image.Width, 27d / image.Height);
            return new Bitmap(image, new Size(Math.Max(1, (int)(image.Width * scale)), Math.Max(1, (int)(image.Height * scale))));
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException) { return null; }
    }

    private void BrowseCollections()
    {
        using var dialog = new LibraryDialog { Text = "Collections", ClientSize = new Size(360, 118), Padding = new Padding(12) };
        var choices = new RComboBox { Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Game collection" };
        choices.Items.Add("All games");
        choices.Items.AddRange(CollectionNames());
        choices.SelectedIndex = Math.Max(0, choices.FindStringExact(collection));
        var open = Button("Open collection", () => dialog.DialogResult = DialogResult.OK);
        open.Dock = DockStyle.Bottom;
        dialog.Controls.AddRange([choices, open]);
        dialog.AcceptButton = open;
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        SetConsoleView(ConsoleView.Games);
        collection = choices.SelectedIndex == 0 ? "" : (string)choices.SelectedItem!;
        ResetPage();
        if (Current != null) Select(selected, true);
    }

    private void EditCollections()
    {
        if (Current is not { } game) return;
        var state = library.Get(game.Path);
        using var dialog = new LibraryDialog { Text = $"Collections · {game.Name}", ClientSize = new Size(380, 135), Padding = new Padding(12) };
        var name = new RComboBox { Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDown, MaxLength = 48,
            AccessibleName = "Collection name" };
        name.Items.AddRange(CollectionNames());
        var actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true };
        var add = Button("Add to collection", () => dialog.DialogResult = DialogResult.OK);
        actions.Controls.AddRange([add, Button("Remove from collection", () => dialog.DialogResult = DialogResult.No, 7)]);
        dialog.Controls.AddRange([name, actions]);
        dialog.AcceptButton = add;
        var result = dialog.ShowDialog(this);
        string value = name.Text.Trim();
        if (value.Length == 0 || result is not (DialogResult.OK or DialogResult.No)) return;
        var membership = (state.Collections ?? []).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (result == DialogResult.OK ? membership.Add(value) : membership.Remove(value))
        {
            library.Save(game.Path, state with { Collections = membership.ToArray() });
            RefreshCategoryRail();
            ResetPage();
        }
    }

    private bool BrowseConsoleTab(int direction)
    {
        if (!fullscreenBrowsing) return false;
        SetConsoleView((ConsoleView)(((int)consoleView + direction + 3) % 3));
        return true;
    }

    private void OpenGameHub()
    {
        if (Current is not { } game || launching) return;
        var state = library.Get(game.Path);
        using var dialog = new LibraryDialog
        {
            Text = game.Name, ClientSize = new Size(720, 420), Padding = new Padding(18)
        };
        var title = new Label
        {
            Text = game.Name, Dock = DockStyle.Top, Height = 58, AutoEllipsis = true,
            ForeColor = CosmicAccent, Font = new Font(Font.FontFamily, 21, FontStyle.Bold)
        };
        var description = new LibraryScrollSurfaces.Description
        {
            Text = details.Text, AccessibleName = "Game information", Multiline = true, ReadOnly = true,
            ScrollBars = ScrollBars.None, Dock = DockStyle.Fill, BackColor = Color.FromArgb(20, 22, 31),
            ForeColor = Color.FromArgb(235, 240, 245), BorderStyle = BorderStyle.None
        };
        var actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(0, 8, 0, 0) };
        var launch = Button("Play game", () => dialog.DialogResult = DialogResult.OK, 0, primary: true);
        launch.Enabled = play.Enabled;
        var video = Button("Watch trailer", () => dialog.DialogResult = DialogResult.Retry, 6);
        video.Enabled = File.Exists(state.Metadata?.LocalVideo);
        var pin = Button(state.Favorite ? "Remove favorite" : "Add favorite", () => dialog.DialogResult = DialogResult.Yes, 3);
        actions.Controls.AddRange([launch, video, pin, Button("Back", () => dialog.DialogResult = DialogResult.Cancel, 7)]);
        dialog.Controls.AddRange([description, actions, title]);
        dialog.ActiveControl = launch.Enabled ? launch : video.Enabled ? video : pin;
        RestoreBrowsing(false);
        trailer.Stop();
        var result = dialog.ShowDialog(this);
        if (closing || IsDisposed) return;
        if (result == DialogResult.OK) _ = LaunchSelectedAsync();
        else if (result == DialogResult.Retry)
        {
            trailersPaused = false;
            trailer.PlaySelected(state.Metadata?.LocalVideo);
            RestoreBrowsing(true);
        }
        else if (result == DialogResult.Yes) ToggleFavorite();
        else RestoreBrowsing(true);
    }
}
