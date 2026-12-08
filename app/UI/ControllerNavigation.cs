namespace GHelper.UI;

internal static class ControllerNavigation
{
    internal static int RepeatDirection(ushort input, int pressed, ref int held, ref long next)
    {
        int direction = input & 15;
        if ((direction & 3) == 3) direction &= ~3;
        if ((direction & 12) == 12) direction &= ~12;
        if (direction == 0) { held = 0; return 0; }
        int preferred = direction & pressed;
        if (preferred == 0) preferred = direction & held;
        int buttons = preferred == 0 ? direction : preferred;
        direction = buttons & -buttons;
        long now = Environment.TickCount64;
        if (direction == held && now < next) return 0;
        next = now + (direction == held ? 105 : 290);
        held = direction;
        return direction;
    }

    internal static bool Activate(Control? focus, Form? screen = null)
    {
        switch (focus)
        {
            case BrowsePathField { ReadOnly: true } path: path.Browse(); return true;
            case IButtonControl button: button.PerformClick(); return true;
            case ComboBox combo: combo.DroppedDown = !combo.DroppedDown; return true;
            case CheckBox check: check.Checked = !check.Checked; return true;
            case RadioButton radio: radio.Checked = true; return true;
            case CheckedListBox list when list.SelectedIndex >= 0:
                list.SetItemChecked(list.SelectedIndex, !list.GetItemChecked(list.SelectedIndex)); return true;
            case ListBox { SelectedIndex: >= 0 } when screen?.AcceptButton is { } accept:
                accept.PerformClick(); return true;
            default: return false;
        }
    }

    internal static bool Adjust(Control? focus, int direction)
    {
        int delta = direction is 1 or 4 ? -1 : 1;
        bool vertical = direction is 1 or 2;
        if (focus is ComboBox { DroppedDown: true, Items.Count: > 0 } expanded && vertical)
        {
            expanded.SelectedIndex = Math.Clamp(expanded.SelectedIndex + delta, 0, expanded.Items.Count - 1);
            return true;
        }
        if (focus is ListBox { Items.Count: > 0 } list && vertical)
        {
            int index = list.SelectedIndex + delta;
            if (index >= 0 && index < list.Items.Count)
            {
                list.SelectedIndex = index;
                return true;
            }
        }
        if (focus is TrackBar slider && !vertical)
        {
            slider.Value = Math.Clamp(slider.Value + delta * slider.SmallChange, slider.Minimum, slider.Maximum);
            return true;
        }
        if (!vertical && (focus as NumericUpDown ?? focus?.Parent as NumericUpDown) is { } number)
        {
            number.Value = Math.Clamp(number.Value + delta * number.Increment, number.Minimum, number.Maximum);
            return true;
        }
        return false;
    }

    internal static bool Move(Control scope, Control? focus, int direction, Control? preferredScope = null)
    {
        var candidates = Candidates(scope).ToArray();
        if (candidates.Length == 0) return false;
        if (focus == null || !scope.Contains(focus))
            return Focus(candidates.FirstOrDefault(item => preferredScope?.Contains(item) == true) ?? candidates[0]);

        Rectangle from = focus.RectangleToScreen(focus.ClientRectangle);
        var origin = new Point(from.Left + from.Width / 2, from.Top + from.Height / 2);
        bool vertical = direction is 1 or 2;
        int sign = direction is 1 or 4 ? -1 : 1;
        Control? best = null;
        double bestScore = double.PositiveInfinity;
        foreach (Control candidate in candidates)
        {
            if (candidate == focus || candidate.Contains(focus)) continue;
            Rectangle rect = candidate.RectangleToScreen(candidate.ClientRectangle);
            var center = new Point(rect.Left + rect.Width / 2, rect.Top + rect.Height / 2);
            int along = sign * (vertical ? center.Y - origin.Y : center.X - origin.X);
            if (along <= 0) continue;
            int cross = Math.Abs(vertical ? center.X - origin.X : center.Y - origin.Y);
            int gap = vertical
                ? Math.Max(0, Math.Max(from.Left - rect.Right, rect.Left - from.Right))
                : Math.Max(0, Math.Max(from.Top - rect.Bottom, rect.Top - from.Bottom));
            double score = along + gap * 3d + cross * .45;
            if (preferredScope?.Contains(focus) == true && !preferredScope.Contains(candidate))
                score += 240;
            if (score >= bestScore) continue;
            bestScore = score;
            best = candidate;
        }
        return best != null && Focus(best);
    }

    internal static bool FocusFirst(Control scope) => Candidates(scope).FirstOrDefault() is { } first && Focus(first);

    private static IEnumerable<Control> Candidates(Control root)
    {
        foreach (Control child in root.Controls.Cast<Control>().OrderBy(control => control.TabIndex))
        {
            if (!child.Visible || !child.Enabled || child.IsDisposed || child.Width < 1 || child.Height < 1) continue;
            if (child.TabStop && child.CanSelect && child is not (Panel or UserControl or Form))
            {
                yield return child;
                continue;
            }
            foreach (var leaf in Candidates(child)) yield return leaf;
        }
    }

    private static bool Focus(Control control)
    {
        if (!control.Focus()) return false;
        for (Control? parent = control.Parent; parent != null; parent = parent.Parent)
            if (parent is ScrollableControl { AutoScroll: true } scroll) scroll.ScrollControlIntoView(control);
        return true;
    }
}
