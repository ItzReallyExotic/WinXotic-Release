using GHelper.UI;

namespace GHelper.Library;

internal sealed class LibraryImportForm : LibraryDialog
{
    private readonly CheckedListBox results = new() { Dock = DockStyle.Fill, CheckOnClick = true, AccessibleName = "Select games to import" };
    private readonly Label status = new() { Dock = DockStyle.Bottom, Height = 29, TextAlign = ContentAlignment.MiddleLeft };
    private readonly CancellationTokenSource lifetime = new();
    private bool busy;
    private ImportedGame[]? automaticImport;

    internal LibraryImportForm()
    {
        Text = "Import games";
        Icon = WinXoticBrand.AppIcon;
        ClientSize = new Size(680, 465);
        StartPosition = FormStartPosition.CenterParent;
        var tools = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(8) };
        tools.Controls.AddRange([Button("Scan PC folder", ScanFolderAsync), Button("Scan installed Steam games", ScanSteamAsync),
            Button("Import ROMs", ScanEmulatorAsync), Button("Open Playnite JSON export", OpenPlayniteAsync)]);
        var footer = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(8) };
        var rescan = new CheckBox { Text = "Rescan saved ROM profiles on library open", AutoSize = true,
            Checked = AppConfig.IsNotFalse("cosmic_rescan_roms") };
        rescan.CheckedChanged += (_, _) => AppConfig.Set("cosmic_rescan_roms", rescan.Checked ? 1 : 0);
        footer.Controls.Add(Button("Select all", () => { SetChecked(true); return Task.CompletedTask; }));
        footer.Controls.Add(Button("Select none", () => { SetChecked(false); return Task.CompletedTask; }));
        footer.Controls.Add(new RButton { Text = "Import selected", AutoSize = true, DialogResult = DialogResult.OK });
        footer.Controls.Add(Button("Advanced emulator setup", AdvancedEmulatorAsync));
        footer.Controls.Add(rescan);
        Controls.Add(results);
        Controls.Add(status);
        Controls.Add(footer);
        Controls.Add(tools);
        FormClosed += (_, _) => { lifetime.Cancel(); lifetime.Dispose(); };
    }

    internal ImportedGame[] Selected => automaticImport ?? results.CheckedItems.Cast<ImportedGame>().ToArray();

    private static RButton Button(string title, Func<Task> action)
    {
        var button = new RButton { Text = title, AutoSize = true, MinimumSize = new Size(80, 30) };
        button.Click += async (_, _) => await action();
        return button;
    }

    private void SetChecked(bool value)
    {
        for (int index = 0; index < results.Items.Count; index++) results.SetItemChecked(index, value);
    }

    private async Task ScanFolderAsync()
    {
        if (busy) return;
        using var folder = new FolderBrowserDialog { Description = "Select a game folder to scan recursively" };
        if (LibraryDialog.ShowPicker(this, folder) == DialogResult.OK)
            await ScanAsync(token => LibraryImport.ScanExecutables(folder.SelectedPath, token));
    }

    private Task ScanSteamAsync() => ScanAsync(LibraryImport.ScanSteam);

    private async Task OpenPlayniteAsync()
    {
        if (busy) return;
        using var file = new OpenFileDialog { Filter = "Playnite JSON export (*.json)|*.json", CheckFileExists = true };
        if (LibraryDialog.ShowPicker(this, file) == DialogResult.OK)
            await ScanAsync(token => LibraryImport.ReadPlayniteExport(file.FileName, token));
    }

    private async Task ScanEmulatorAsync()
    {
        if (busy) return;
        using var folder = new FolderBrowserDialog { Description = "Choose the folder containing your ROMs" };
        if (LibraryDialog.ShowPicker(this, folder) != DialogResult.OK) return;
        using var emulator = new OpenFileDialog { Title = "Choose the emulator executable",
            Filter = "Emulator executables (*.exe)|*.exe", CheckFileExists = true, RestoreDirectory = true };
        if (LibraryDialog.ShowPicker(this, emulator) != DialogResult.OK) return;
        busy = true;
        var token = lifetime.Token;
        try
        {
            var scan = EmulatorProfiles.Detect(emulator.FileName, folder.SelectedPath);
            status.Text = $"Scanning for {scan.Name} games…";
            var progress = new Progress<int>(count =>
            {
                if (!IsDisposed && !token.IsCancellationRequested) status.Text = $"Scanning ROM folders · {count:N0} files checked";
            });
            var matches = await Task.Run(() => LibraryImport.ScanRoms(scan, token, progress).ToArray(), token);
            if (IsDisposed || token.IsCancellationRequested) return;
            LibraryImport.SaveScan(scan);
            if (matches.Length == 0)
            {
                status.Text = $"No compatible {scan.Name} games found. Supported extensions: {scan.Extensions}.";
                return;
            }
            automaticImport = matches;
            DialogResult = DialogResult.OK;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (!IsDisposed) status.Text = ex.Message;
        }
        finally { busy = false; }
    }

    private async Task AdvancedEmulatorAsync()
    {
        if (busy) return;
        using var config = new EmulatorScanForm();
        if (config.ShowDialog(this) != DialogResult.OK || config.Result is not { } scan) return;
        LibraryImport.SaveScan(scan);
        await ScanAsync(token => LibraryImport.ScanRoms(scan, token));
    }

    private async Task ScanAsync(Func<CancellationToken, IEnumerable<ImportedGame>> scan)
    {
        if (busy) return;
        busy = true;
        var token = lifetime.Token;
        status.Text = "Scanning…";
        try
        {
            var items = await Task.Run(() => scan(token).DistinctBy(row => row.Game.Path, StringComparer.OrdinalIgnoreCase)
                .Take(3001).OrderBy(row => row.Game.Name, StringComparer.CurrentCultureIgnoreCase).ToArray(), token);
            if (IsDisposed || token.IsCancellationRequested) return;
            results.BeginUpdate();
            try
            {
                results.Items.Clear();
                foreach (var row in items.Take(3000)) results.Items.Add(row);
            }
            finally { results.EndUpdate(); }
            status.Text = items.Length > 3000 ? "Showing 3,000 matches. Scan a smaller folder for the rest." :
                $"{items.Length} matches. Check the games you want to import.";
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) { if (!IsDisposed) status.Text = ex.Message; }
        finally { busy = false; }
    }

    private sealed class EmulatorScanForm : LibraryDialog
    {
        private static readonly string[] Labels =
            ["Scan name", "Emulator executable", "Working directory", "Arguments ({rom} inserts ROM)", "ROM extensions", "Platform", "ROM directory"];
        private readonly TextBox[] fields = Labels.Select(name => new TextBox { AccessibleName = name, Dock = DockStyle.Fill }).ToArray();

        internal EmulatorScan? Result { get; private set; }

        internal EmulatorScanForm()
        {
            Text = "Emulator scan profile";
            Icon = WinXoticBrand.AppIcon;
            ClientSize = new Size(665, 332);
            StartPosition = FormStartPosition.CenterParent;
            var grid = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(8), ColumnCount = 2 };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 170));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            var saved = new RComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Saved emulator profiles" };
            foreach (var profile in LibraryImport.SavedScans()) saved.Items.Add(profile);
            grid.Controls.Add(new Label { Text = "Saved configurations", Dock = DockStyle.Fill }, 0, 0);
            grid.Controls.Add(saved, 1, 0);
            saved.SelectedIndexChanged += (_, _) =>
            {
                if (saved.SelectedItem is not EmulatorScan item) return;
                string[] values = [item.Name, item.Emulator, item.WorkingDirectory, item.Arguments, item.Extensions, item.Platform, item.RomDirectory];
                for (int index = 0; index < fields.Length; index++) fields[index].Text = values[index];
            };
            for (int index = 0; index < fields.Length; index++)
            {
                grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 29));
                grid.Controls.Add(new Label { Text = Labels[index], Dock = DockStyle.Fill }, 0, index + 1);
                grid.Controls.Add(fields[index], 1, index + 1);
            }
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 46, Padding = new Padding(5) };
            buttons.Controls.AddRange([Button("Browse emulator", () => { BrowseEmulator(); return Task.CompletedTask; }),
                Button("Choose ROM folder", () =>
                {
                    using var folder = new FolderBrowserDialog();
                    if (LibraryDialog.ShowPicker(this, folder) == DialogResult.OK) fields[6].Text = folder.SelectedPath;
                    return Task.CompletedTask;
                }), Button("Save and scan", () => { Accept(); return Task.CompletedTask; })]);
            Controls.Add(grid);
            Controls.Add(buttons);
        }

        private void BrowseEmulator()
        {
            using var file = new OpenFileDialog { Filter = "Emulator executable (*.exe)|*.exe", CheckFileExists = true };
            if (LibraryDialog.ShowPicker(this, file) != DialogResult.OK) return;
            fields[1].Text = file.FileName;
            fields[2].Text = Path.GetDirectoryName(file.FileName)!;
            switch (Path.GetFileNameWithoutExtension(file.FileName).ToLowerInvariant())
            {
                case "dolphin":
                    SetPreset("Dolphin", "-e {rom}", "iso gcm rvz wbfs", "GameCube / Wii");
                    break;
                case "pcsx2":
                case "pcsx2-qt":
                    SetPreset("PCSX2", "-nogui {rom}", "iso chd cso m3u", "PlayStation 2");
                    break;
                case "ppssppwindows64":
                case "ppssppwindows":
                    SetPreset("PPSSPP", "{rom}", "iso cso pbp", "PlayStation Portable");
                    break;
            }
        }

        private void SetPreset(string name, string args, string extensions, string platform)
        {
            if (fields[0].TextLength == 0) fields[0].Text = name;
            if (fields[3].TextLength == 0) fields[3].Text = args;
            if (fields[4].TextLength == 0) fields[4].Text = extensions;
            if (fields[5].TextLength == 0) fields[5].Text = platform;
        }

        private void Accept()
        {
            string[] values = fields.Select(field => field.Text.Trim()).ToArray();
            if (values[0].Length == 0 || !File.Exists(values[1]) ||
                !Path.GetExtension(values[1]).Equals(".exe", StringComparison.OrdinalIgnoreCase) ||
                values[4].Length == 0 || values[5].Length == 0 || !Directory.Exists(values[6]))
            {
                LibraryDialog.ShowMessage(this, "Choose a named profile, emulator executable, ROM extensions, platform and existing ROM folder.", Text);
                return;
            }
            Result = new(values[0], values[1], values[2], values[3], values[4], values[5], values[6]);
            DialogResult = DialogResult.OK;
        }
    }
}
