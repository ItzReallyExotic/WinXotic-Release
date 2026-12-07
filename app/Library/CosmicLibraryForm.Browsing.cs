namespace GHelper.Library;

internal sealed partial class CosmicLibraryForm
{
    private readonly System.Windows.Forms.Timer cinematicIdle = new();
    private readonly System.Windows.Forms.Timer cinematicAnimation = new() { Interval = 33 };
    private long cinematicStarted;
    private double cinematicProgress;
    private Action? layoutForeground;
    private bool trailerLoversTheme = AppConfig.GetString("cosmic_library_theme", "") == "trailer-lovers";
    private bool UseTrailerLoversLayout => fullscreenBrowsing && trailerLoversTheme;

    private void ChooseAppearance()
    {
        using var dialog = new LibraryDialog
        {
            Text = "Library appearance", ClientSize = new Size(340, 108), Padding = new Padding(12)
        };
        var themes = new GHelper.UI.RComboBox
        {
            AccessibleName = "Fullscreen library theme", DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Top
        };
        themes.Items.AddRange(["WinXotic Default", "TrailerLovers"]);
        themes.SelectedIndex = trailerLoversTheme ? 1 : 0;
        var apply = LibraryButton("Apply", 0, primary: true);
        apply.DialogResult = DialogResult.OK;
        apply.Dock = DockStyle.Bottom;
        dialog.Controls.Add(themes);
        dialog.Controls.Add(apply);
        dialog.AcceptButton = apply;
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        ApplyAppearance(themes.SelectedIndex == 1);
    }

    private void ApplyAppearance(bool trailerLovers)
    {
        RestoreBrowsing(false);
        trailerLoversTheme = trailerLovers;
        AppConfig.Set("cosmic_library_theme", trailerLovers ? "trailer-lovers" : "default");
        fullscreenBrowsing = true;
        AppConfig.Set("cosmic_library_cinematic", 1);
        updateBrowsingLayout?.Invoke();
        Select(selected, true);
    }

    private void ConfigureCinematic()
    {
        cinematicIdle.Tick += (_, _) =>
        {
            cinematicIdle.Stop();
            if (!fullscreenBrowsing || !Visible || !ContainsFocus || launching || editingTrailerSettings || Current is not { } game) return;
            cinematicStarted = Environment.TickCount64;
            cinematicAnimation.Start();
            if (!trailersPaused) trailer.SelectCinematic(library.Get(game.Path).Metadata?.LocalVideo);
        };
        cinematicAnimation.Tick += (_, _) =>
        {
            double position = Math.Clamp((Environment.TickCount64 - cinematicStarted) / 280d, 0d, 1d);
            cinematicProgress = position * position * (3 - 2 * position);
            ApplyCinematicLayout();
            if (position == 1d) cinematicAnimation.Stop();
        };
    }

    private void RestoreBrowsing(bool arm)
    {
        cinematicIdle.Stop();
        cinematicAnimation.Stop();
        if (cinematicProgress != 0)
        {
            cinematicProgress = 0;
            ApplyCinematicLayout();
        }
        if (arm && fullscreenBrowsing && Visible && !launching && !editingTrailerSettings && Current != null)
        {
            cinematicIdle.Interval = Math.Clamp(AppConfig.Get("cosmic_cinematic_idle_ms", 4000), 3000, 15000);
            cinematicIdle.Start();
        }
    }

    private void ApplyCinematicLayout()
    {
        layoutForeground?.Invoke();
        ApplyTrailerLayerOpacity();
    }

    private int LibraryPixels(int value) => (int)Math.Round(value * DeviceDpi / 96d);

    private void ToggleBrowsingMode()
    {
        RestoreBrowsing(false);
        fullscreenBrowsing = !fullscreenBrowsing;
        AppConfig.Set("cosmic_library_cinematic", fullscreenBrowsing ? 1 : 0);
        updateBrowsingLayout?.Invoke();
        Select(selected, true);
        if (fullscreenBrowsing) RestoreBrowsing(true);
    }

    private void SizeLibraryTiles()
    {
        if (visibleGames.Count == 0) return;
        int height = Math.Clamp(cards.ClientSize.Height - LibraryPixels(38),
            LibraryPixels(fullscreenBrowsing ? 56 : 115), LibraryPixels(fullscreenBrowsing ? 194 : 285));
        cards.SuspendLayout();
        for (int index = 0; index < visibleGames.Count; index++)
        {
            var item = visibleGames[index];
            if (item.Button.Parent is not { } tile) continue;
            if (item.Cover is LibraryBackdrop cover && cover.FillFrame != UseConsoleLayout)
            {
                cover.FillFrame = UseConsoleLayout;
                cover.Invalidate();
            }
            int size = fullscreenBrowsing && index != selected ? height * (UseTrailerLoversLayout ? 88 : 84) / 100 : height;
            tile.Size = new Size(UseConsoleLayout ? size * 11 / 10 : size * (UseTrailerLoversLayout ? 7 : 6) / 9, size);
            tile.Margin = new Padding(LibraryPixels(6), LibraryPixels(5) + height - size, LibraryPixels(6), LibraryPixels(5));
            bool hideCaption = UseConsoleLayout || (fullscreenBrowsing && cinematicProgress >= .65);
            item.Button.Text = hideCaption ? "" : item.Game.Name;
            item.Button.Height = LibraryPixels(hideCaption ? 8 : fullscreenBrowsing ? 29 : 34);
        }
        cards.ResumeLayout();
    }

    private sealed class LibraryBackdrop : PictureBox
    {
        internal bool FillFrame { get; set; } = true;
        internal bool AlignLeft { get; set; }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (!FillFrame && !AlignLeft)
            {
                base.OnPaint(e);
                return;
            }
            if (Image is not { } art || ClientSize.Width == 0 || ClientSize.Height == 0) return;
            double scale = FillFrame ? Math.Max((double)Width / art.Width, (double)Height / art.Height)
                : Math.Min((double)Width / art.Width, (double)Height / art.Height);
            int width = (int)Math.Ceiling(art.Width * scale);
            int height = (int)Math.Ceiling(art.Height * scale);
            e.Graphics.DrawImage(art, new Rectangle(AlignLeft ? 8 : (Width - width) / 2, (Height - height) / 2, width, height));
        }
    }

    private sealed class LibraryCoverTile : Panel
    {
        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            int diameter = Math.Min(Math.Min(Width, Height), Math.Max(8, 22 * DeviceDpi / 96));
            if (diameter <= 0) return;
            using var outline = new System.Drawing.Drawing2D.GraphicsPath();
            outline.AddArc(0, 0, diameter, diameter, 180, 90);
            outline.AddArc(Width - diameter, 0, diameter, diameter, 270, 90);
            outline.AddArc(Width - diameter, Height - diameter, diameter, diameter, 0, 90);
            outline.AddArc(0, Height - diameter, diameter, diameter, 90, 90);
            outline.CloseFigure();
            Region = new Region(outline);
        }
    }
}
