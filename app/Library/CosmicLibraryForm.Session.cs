using System.Diagnostics;
using GHelper.UI;

namespace GHelper.Library;

internal sealed partial class CosmicLibraryForm
{
    private readonly AmbientPanel consolePrompt = new()
    {
        Dock = DockStyle.Fill, Visible = false, BackColor = Color.FromArgb(23, 27, 41)
    };
    private Control? consoleReturnFocus;
    private bool consoleFocusCaptured;
    private Action? consoleBack;
    internal static bool ReduceMotion => AppConfig.Is("cosmic_console_reduce_motion") ||
        AppConfig.Is("cosmic_console_low_power");
    private bool controllerPrompts;
    private readonly Label inputHint = new GHelper.UI.CosmicLabel()
    {
        AutoSize = true, Text = "Enter  Select     Esc  Back", ForeColor = Color.FromArgb(168, 198, 205),
        Padding = new Padding(8, 13, 8, 0)
    };

    private void SetInputHint(bool controller)
    {
        if (controllerPrompts == controller) return;
        controllerPrompts = controller;
        inputHint.Text = controller ? "A  Select     B  Back     LB / RB  Browse" : "Enter  Select     Esc  Back";
    }

    private void ShowConsolePanel(string name, string message, params Button[] actions)
    {
        if (!consoleFocusCaptured)
        {
            consoleReturnFocus = FindFocusedControl(this);
            consoleFocusCaptured = true;
        }
        consoleBack = CloseConsolePanel;
        RestoreBrowsing(false);
        ClearConsoleBackdrop();
        trailer.Stop();
        foreach (Control child in consolePrompt.Controls.Cast<Control>().ToArray()) child.Dispose();

        var stack = new TableLayoutPanel
        {
            ColumnCount = 1, RowCount = 4, BackColor = consolePrompt.BackColor,
            Padding = new Padding(LibraryPixels(22)), AccessibleName = name
        };
        stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        stack.RowStyles.Add(new RowStyle(SizeType.Absolute, LibraryPixels(96)));
        stack.RowStyles.Add(new RowStyle(SizeType.Absolute, LibraryPixels(68)));
        stack.RowStyles.Add(new RowStyle(SizeType.Percent, 45));
        stack.RowStyles.Add(new RowStyle(SizeType.Percent, 52));
        var mark = new PictureBox
        {
            Image = WinXoticBrand.AppIcon.ToBitmap(), Width = LibraryPixels(72), Height = LibraryPixels(72),
            SizeMode = PictureBoxSizeMode.Zoom, AccessibleName = "WinXotic crown"
        };
        mark.Disposed += (_, _) => mark.Image?.Dispose();
        var heading = new CosmicHeading
        {
            Text = name, ForeColor = CosmicAccent, Dock = DockStyle.Fill, AutoEllipsis = true,
            Font = CosmicTypography.Heading(26)
        };
        heading.Disposed += (_, _) => heading.Font.Dispose();
        var body = new LibraryScrollSurfaces.Description
        {
            AccessibleName = name + " information", TabStop = false, Visible = !launching,
            Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None, Dock = DockStyle.Fill,

            BackColor = consolePrompt.BackColor, ForeColor = Color.White, Font = CosmicTypography.Description,
            Text = message.ReplaceLineEndings(Environment.NewLine)
        };
        var row = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true };
        row.Controls.AddRange(actions);
        stack.Controls.Add(mark, 0, 0);
        stack.Controls.Add(heading, 0, 1);
        stack.Controls.Add(body, 0, 2);
        stack.Controls.Add(row, 0, 3);
        void PositionContent()
        {
            int inset = LibraryPixels(24);
            int width = Math.Min(consolePrompt.ClientSize.Width - inset * 2,
                Math.Max(LibraryPixels(620), consolePrompt.ClientSize.Width * 5 / 8));
            stack.Bounds = new Rectangle(inset, inset, Math.Max(0, width),
                Math.Max(0, consolePrompt.ClientSize.Height - inset * 2));
        }
        consolePrompt.Controls.Add(stack);
        stack.HandleCreated += (_, _) => ScreenNavigation.SetSurfaceOpacity(stack, 174);
        ScreenNavigation.SetSurfaceOpacity(stack, 174);
        consolePrompt.SizeChanged += Reflow;
        stack.Disposed += (_, _) => consolePrompt.SizeChanged -= Reflow;
        void Reflow(object? sender, EventArgs args) => PositionContent();
        consolePrompt.Visible = true;
        PositionContent();
        consolePrompt.BringToFront();
        actions.FirstOrDefault(button => button.Enabled)?.Focus();
    }

    private void ClearConsoleBackdrop()
    {
        var background = consolePrompt.BackgroundImage;
        consolePrompt.BackgroundImage = null;
        background?.Dispose();
    }

    private static Control? FindFocusedControl(Control container)
    {
        if (container.Focused) return container;
        foreach (Control child in container.Controls)
            if (child.ContainsFocus) return FindFocusedControl(child);
        return null;
    }

    private void CloseConsolePanel()
    {
        consoleBack = null;
        consolePrompt.Hide();
        ClearConsoleBackdrop();
        foreach (Control child in consolePrompt.Controls.Cast<Control>().ToArray()) child.Dispose();
        var focus = consoleReturnFocus;
        consoleReturnFocus = null;
        consoleFocusCaptured = false;
        if (focus?.CanFocus == true) focus.Focus();
        else if (Current != null) Select(selected, true);
        RestoreBrowsing(true);
    }

    private void OpenConsoleSettings()
    {
        if (launching) return;
        string[] preferences = ["cosmic_console_intro", "cosmic_console_reduce_motion", "cosmic_console_low_power"];
        string[] labels = ["Crown animation", "Reduced motion", "Low power"];
        var controls = preferences.Select((key, index) =>
        {
            bool Enabled() => index == 0 ? AppConfig.IsNotFalse(key) : AppConfig.Is(key);
            string Caption() => $"{labels[index]}: {(Enabled() ? "On" : "Off")}";
            var toggle = LibraryButton(Caption(), index);
            toggle.Click += (_, _) =>
            {
                AppConfig.Set(key, Enabled() ? 0 : 1);
                toggle.Text = toggle.AccessibleName = Caption();
                UpdateLiveActivity();
            };
            return (Button)toggle;
        }).ToArray();
        ShowConsolePanel("Console settings",
            "WinXotic starts in the background at sign-in. Open the library from the HUD. Low power also pauses automatic cinematic trailers.",
            [.. controls, Button("Live Backgrounds", OpenLiveBackgrounds, 2), Button("Power", OpenPowerMenu, 6),
                Button("Quick settings", OpenConsoleQuickSettings, 4), Button("Command Center", OpenHudPerformance, 0),
                Button("Back", CloseConsolePanel, 7)]);
    }

    private void OpenConsoleQuickSettings()
    {
        ShowConsolePanel("Quick settings", "Wi-Fi, Bluetooth and audio device settings open in Windows.",
            Button("Back", OpenConsoleSettings, 7), Button("Wi-Fi", () => OpenWindowsSetting("network-wifi"), 2),
            Button("Bluetooth", () => OpenWindowsSetting("bluetooth"), 5),
            Button("Audio devices", () => OpenWindowsSetting("sound"), 6),
            Button("Volume down", () => KeyboardHook.KeyPress(Keys.VolumeDown), 1),
            Button("Volume up", () => KeyboardHook.KeyPress(Keys.VolumeUp), 1),
            Button("Brightness and performance", OpenHudPerformance, 0));
        consoleBack = OpenConsoleSettings;
    }

    private void OpenHudPerformance()
    {
        var hud = TopLevelControl as SettingsForm;
        Close();
        hud?.ReturnToPerformance();
    }

    private void OpenWindowsSetting(string page)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo("ms-settings:" + page) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            ShowConsolePanel("Could not open Settings", ex.Message, Button("Back", OpenConsoleQuickSettings, 7));
            consoleBack = OpenConsoleQuickSettings;
        }
    }

    private void OpenPowerMenu()
    {
        ShowConsolePanel("Power", SystemInformation.PowerStatus.BatteryLifePercent is >= 0 and <= 1 and var charge
            ? $"Battery {charge:P0}" : "Choose a power action.",
            Button("Back", OpenConsoleSettings, 7), Button("Return to desktop", ReturnToDesktop, 1),
            Button("Sleep", () => ConfirmPower("Sleep", () =>
            {
                if (!Application.SetSuspendState(PowerState.Suspend, false, false))
                    throw new InvalidOperationException("Windows declined the sleep request.");
            }), 2),
            Button("Restart", () => ConfirmPower("Restart", () => RequestShutdown("/r")), 4),
            Button("Shut down", () => ConfirmPower("Shut down", () => RequestShutdown("/s")), 6));
        consoleBack = OpenConsoleSettings;
    }

    private void ConfirmPower(string title, Action action)
    {
        ShowConsolePanel(title, "Save your work before continuing.", Button("Cancel", OpenPowerMenu, 7),
            Button(title, () =>
            {
                try { action(); }
                catch (Exception ex)
                {
                    ShowConsolePanel("Power action failed", ex.Message, Button("Back", OpenPowerMenu, 7));
                }
            }, 6));
        consoleBack = OpenPowerMenu;
    }

    private static void RequestShutdown(string operation)
    {
        using var process = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "shutdown.exe"))
        {
            UseShellExecute = false, CreateNoWindow = true, ArgumentList = { operation, "/t", "0" }
        }) ?? throw new InvalidOperationException("Windows did not start the power command.");
    }

    private void ReturnToDesktop()
    {
        returnOnClose = false;
        Close();
    }

    private async Task ShowConsoleIntroAsync()
    {
        ShowConsolePanel("WinXotic", "Your handheld. Your rules.");
        var token = libraryLifetime.Token;
        var crown = consolePrompt.Controls[0].Controls.OfType<PictureBox>().Single();
        long started = Environment.TickCount64;
        try
        {
            while (!crown.IsDisposed && Environment.TickCount64 - started < 650)
            {
                double progress = Math.Clamp((Environment.TickCount64 - started) / 650d, 0, 1);
                crown.Size = new Size(LibraryPixels((int)(48 + 24 * Math.Sin(progress * Math.PI / 2))),
                    LibraryPixels((int)(48 + 24 * Math.Sin(progress * Math.PI / 2))));
                await Task.Delay(33, token);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
        if (!closing && !crown.IsDisposed) CloseConsolePanel();
    }

    private bool NavigateConsolePanel(ushort input, int pressed)
    {
        if (!consolePrompt.Visible) return false;
        if (launching || !ScreenNavigation.CanHandleBack(this)) return true;
        var focus = FindFocusedControl(consolePrompt);
        if ((pressed & 0x1000) != 0) ControllerNavigation.Activate(focus);
        else
        {
            int direction = ControllerNavigation.RepeatDirection(input, pressed, ref heldDirection, ref nextRepeat);
            if (direction != 0 && !ControllerNavigation.Adjust(focus, direction))
                ControllerNavigation.Move(consolePrompt, focus, direction);
        }
        return true;
    }
}
