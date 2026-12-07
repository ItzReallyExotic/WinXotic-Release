using GHelper.UI;

namespace GHelper.Library;

internal class LibraryDialog : RForm
{
    private readonly System.Windows.Forms.Timer controller = new() { Interval = 65 };
    private ushort lastInput;

    internal LibraryDialog()
    {
        ShowInTaskbar = false;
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
            if ((pressed & 0x2000) != 0) Back();
            else if ((pressed & 0x1000) != 0 && ActiveControl is IButtonControl button) button.PerformClick();
            else if ((pressed & 0x000F) != 0)
                SelectNextControl(ActiveControl, (pressed & 0x0005) == 0, true, true, true);
        };
    }

    protected override void OnShown(EventArgs e)
    {
        var area = Screen.FromControl(Owner ?? this).WorkingArea;
        Size = new Size(Math.Min(Width, area.Width), Math.Min(Height, area.Height));
        Location = new Point(area.Left + (area.Width - Width) / 2, area.Top + (area.Height - Height) / 2);
        lastInput = LibraryGamepad.Read();
        controller.Start();
        base.OnShown(e);
    }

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
