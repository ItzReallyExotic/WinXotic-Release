using GHelper.UI;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace GHelper.Library;

internal class LibraryDialog : RForm
{
    private readonly System.Windows.Forms.Timer controller = new() { Interval = 65 };
    private ushort lastInput;

    internal LibraryDialog()
    {
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96, 96);
        MinimizeBox = MaximizeBox = false;
        controller.Tick += (_, _) =>
        {
            ushort input = LibraryGamepad.Read();
            int pressed = input & ~lastInput;
            lastInput = input;
            if (!ContainsFocus) return;
            var combo = ActiveControl as ComboBox;
            if ((pressed & 0x2000) != 0)
            {
                if (combo is { DroppedDown: true }) combo.DroppedDown = false;
                else Back();
            }
            else if ((pressed & 0x1000) != 0)
            {
                if (ActiveControl is IButtonControl button) button.PerformClick();
                else if (combo != null) combo.DroppedDown = !combo.DroppedDown;
            }
            else if ((pressed & 0x000F) != 0)
            {
                bool forward = (pressed & 0x0005) == 0;
                if (combo is { DroppedDown: true } && combo.Items.Count != 0)
                    combo.SelectedIndex = Math.Clamp(combo.SelectedIndex + (forward ? 1 : -1), 0, combo.Items.Count - 1);
                else SelectNextControl(ActiveControl, forward, true, true, true);
            }
        };
    }

    protected override void OnShown(EventArgs e)
    {
        var area = Screen.FromControl(Owner ?? this).WorkingArea;
        Size = new Size(Math.Min(Width, area.Width), Math.Min(Height, area.Height));
        Location = new Point(area.Left + (area.Width - Width) / 2, area.Top + (area.Height - Height) / 2);
        BringToFront();
        Activate();
        lastInput = LibraryGamepad.Read();
        controller.Start();
        base.OnShown(e);
    }

    internal void ApplyTrailerChrome()
    {
        FormBorderStyle = FormBorderStyle.None;
        BackColor = Color.FromArgb(17, 19, 28);
        var header = new Panel { Dock = DockStyle.Top, Height = 51, BackColor = Color.FromArgb(23, 26, 40), Padding = new Padding(14, 8, 9, 8) };
        var title = new Label
        {
            Text = Text, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true,
            Font = new Font(Font.FontFamily, 12f, FontStyle.Bold), ForeColor = CosmicAccents[0]
        };
        var close = new RButton
        {
            Text = "×", AccessibleName = "Close dialog", Width = 42, Dock = DockStyle.Right, DialogResult = DialogResult.Cancel
        };
        header.Controls.Add(title);
        header.Controls.Add(close);
        header.Paint += (_, args) =>
        {
            if (header.ClientSize.Width <= 0) return;
            var stripe = new Rectangle(0, header.ClientSize.Height - 2, header.ClientSize.Width, 2);
            using var gradient = new LinearGradientBrush(stripe, CosmicAccents[0], CosmicAccents[3], 0f);
            gradient.InterpolationColors = new ColorBlend
            {
                Colors = [CosmicAccents[0], CosmicAccents[1], CosmicAccents[2], CosmicAccents[3]],
                Positions = [0f, .33f, .66f, 1f]
            };
            args.Graphics.FillRectangle(gradient, stripe);
        };
        Controls.Add(header);
        ClientSize = new Size(ClientSize.Width, ClientSize.Height + header.Height);
    }

    internal static DialogResult ShowPicker(Form owner, CommonDialog picker) =>
        WithPinnedOwner(owner, () => picker.ShowDialog(owner));

    internal static DialogResult ShowMessage(Form owner, string message, string title,
        MessageBoxButtons buttons = MessageBoxButtons.OK, MessageBoxIcon icon = MessageBoxIcon.None,
        MessageBoxDefaultButton defaultButton = MessageBoxDefaultButton.Button1) =>
        WithPinnedOwner(owner, () => MessageBox.Show(owner, message, title, buttons, icon, defaultButton));

    private static DialogResult WithPinnedOwner(Form owner, Func<DialogResult> show)
    {
        if (owner.IsDisposed || owner.Disposing) return DialogResult.Cancel;
        nint ownerHandle = owner.Handle;
        bool wasTopMost = owner.TopMost;
        nint lastPopup = 0;
        ushort previousButtons = LibraryGamepad.Read();
        using var nativePopup = new System.Windows.Forms.Timer { Interval = 80 };
        nativePopup.Tick += (_, _) =>
        {
            if (owner.IsDisposed || owner.Disposing) return;
            nint popup = FindOwnedPopup(ownerHandle);
            ushort buttons = LibraryGamepad.Read();
            bool backPressed = (buttons & ~previousButtons & 0x2000) != 0;
            previousButtons = buttons;
            if (popup == 0 || popup == ownerHandle || !IsWindowVisible(popup)) return;
            PlaceNativePopup(owner, popup, popup != lastPopup);
            lastPopup = popup;
            if (backPressed && GetForegroundWindow() == popup) PostMessage(popup, 0x0010, 0, 0);
        };
        try
        {
            owner.TopMost = true;
            owner.BringToFront();
            owner.Activate();
            nativePopup.Start();
            return show();
        }
        finally
        {
            if (!owner.IsDisposed && !owner.Disposing)
            {
                owner.TopMost = wasTopMost;
                if (owner.Visible) owner.Activate();
            }
        }
    }

    private static nint FindOwnedPopup(nint owner)
    {
        nint active = GetLastActivePopup(owner);
        if (active != owner && IsWindowVisible(active)) return active;
        nint result = 0;
        EnumWindows((window, _) =>
        {
            if (!IsWindowVisible(window) || GetWindow(window, 4) != owner) return true;
            result = window;
            return false;
        }, 0);
        return result;
    }

    private static void PlaceNativePopup(Form owner, nint popup, bool newlyOpened)
    {
        if (!GetWindowRect(popup, out var rect)) return;
        var bounds = Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
        var area = Screen.FromControl(owner).WorkingArea;
        const uint noActivate = 0x0010;
        if (area.Contains(bounds))
        {
            const uint keepPositionAndSize = 0x0001 | 0x0002;
            if (newlyOpened) SetWindowPos(popup, -1, 0, 0, 0, 0, noActivate | keepPositionAndSize);
            return;
        }
        int width = Math.Min(bounds.Width, area.Width);
        int height = Math.Min(bounds.Height, area.Height);
        SetWindowPos(popup, -1, area.Left + (area.Width - width) / 2,
            area.Top + (area.Height - height) / 2, width, height, noActivate);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left, Top, Right, Bottom;
    }

    [DllImport("user32.dll")]
    private static extern nint GetLastActivePopup(nint window);

    private delegate bool WindowCallback(nint window, nint parameter);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumWindows(WindowCallback callback, nint parameter);

    [DllImport("user32.dll")]
    private static extern nint GetWindow(nint window, uint command);

    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(nint window);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(nint window, out NativeRect rect);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(nint window, nint insertAfter, int x, int y, int width, int height, uint flags);

    [DllImport("user32.dll", EntryPoint = "PostMessageW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostMessage(nint window, uint message, nint wParam, nint lParam);

    private void Back()
    {
        if (ActiveControl is ComboBox { DroppedDown: true } dropdown) dropdown.DroppedDown = false;
        else DialogResult = DialogResult.Cancel;
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData != Keys.Escape) return base.ProcessCmdKey(ref msg, keyData);
        Back();
        return true;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) controller.Dispose();
        base.Dispose(disposing);
    }
}
