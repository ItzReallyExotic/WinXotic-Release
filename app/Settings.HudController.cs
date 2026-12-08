using GHelper.Library;
using GHelper.UI;

namespace GHelper;

public partial class SettingsForm
{
    private Func<Control?, int, bool>? moveRecentGameFocus;
    private void BackFromHud()
    {
        if (ScreenNavigation.CloseDropdown(this)) return;
        if (backHudPage?.Invoke() != true) HideAll();
    }

    protected override bool ProcessCmdKey(ref Message message, Keys keys)
    {
        if (keys == Keys.Escape && ScreenNavigation.CanHandleBack(this))
        {
            BackFromHud();
            return true;
        }
        if (keys is Keys.Up or Keys.Down or Keys.Left or Keys.Right && ScreenNavigation.CanHandleBack(this))
        {
            var focus = ScreenNavigation.FocusedWithin(this);
            // Leave native keyboard editing in text fields and selection controls.
            if (focus is not (TextBoxBase or ComboBox or ListBox or TrackBar or NumericUpDown) && focus?.Parent is not NumericUpDown)
            {
                int direction = keys switch { Keys.Up => 1, Keys.Down => 2, Keys.Left => 4, _ => 8 };
                if (direction is 1 or 2 && moveRecentGameFocus?.Invoke(focus, direction == 1 ? -1 : 1) == true) return true;
                if (ControllerNavigation.Move(this, focus, direction, hudViewport)) return true;
            }
        }
        return base.ProcessCmdKey(ref message, keys);
    }

    private void InitializeHudController()
    {
        var input = new System.Windows.Forms.Timer { Interval = 35 };
        ushort previous = 0;
        int heldDirection = 0;
        long nextDirection = 0;
        Activated += (_, _) =>
        {
            previous = LibraryGamepad.Read();
            input.Start();
        };

        Deactivate += (_, _) => input.Stop();
        VisibleChanged += (_, _) =>
        {
            if (!Visible) input.Stop();
        };
        Disposed += (_, _) => input.Dispose();
        input.Tick += (_, _) =>
        {
            ushort now = LibraryGamepad.Read();
            int pressed = now & ~previous;
            previous = now;
            if (!ScreenNavigation.CanHandleBack(this)) { heldDirection = 0; return; }
            var focused = ScreenNavigation.FocusedWithin(this);
            if ((pressed & LibraryGamepad.Back) != 0 && LibraryGamepad.TryBack(now)) { BackFromHud(); return; }
            if ((pressed & 0x1000) != 0) { ControllerNavigation.Activate(focused); return; }
            int direction = ControllerNavigation.RepeatDirection(now, pressed, ref heldDirection, ref nextDirection);
            if (direction == 0 || ControllerNavigation.Adjust(focused, direction)) return;
            if (direction is 1 or 2 && moveRecentGameFocus?.Invoke(focused, direction == 1 ? -1 : 1) == true) return;
            ControllerNavigation.Move(this, focused, direction, hudViewport);
        };
    }
}