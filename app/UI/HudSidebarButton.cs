using System.Runtime.InteropServices;

namespace GHelper.UI;

internal sealed class HudSidebarButton : RButton
{
    private const int MouseRelease = 0x0202;
    private const int PointerUpdate = 0x0245;
    private const int PointerDown = 0x0246;
    private const int PointerUp = 0x0247;
    private const int PointerCaptureChanged = 0x024C;
    private const int TouchPointer = 2;

    private Point? press;
    private uint touchId;
    private bool dragging;
    private bool suppressClick;
    internal Func<bool>? CanReorder { get; set; }
    internal Action<Point>? BeginReorder { get; set; }
    internal Action<Point>? PreviewReorder { get; set; }
    internal Action<Point?>? EndReorder { get; set; }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && touchId == 0)
        {
            suppressClick = false;
            press = PointToScreen(e.Location);
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && touchId == 0) UpdateReorder(PointToScreen(e.Location));
        base.OnMouseMove(e);
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (!Capture && touchId == 0) FinishReorder(null);
    }

    protected override void OnClick(EventArgs e)
    {
        if (!dragging && !suppressClick) base.OnClick(e);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData != Keys.Escape || !dragging) return base.ProcessCmdKey(ref msg, keyData);
        suppressClick = true;
        FinishReorder(null);
        return true;
    }

    protected override void WndProc(ref Message message)
    {
        if (message.Msg == MouseRelease && (dragging || suppressClick) && touchId == 0)
        {
            var point = PointToScreen(MessagePoint(message));
            suppressClick = true;
            // ButtonBase raises Click while processing the native release. Keep it guarded through that call.
            try
            {
                FinishReorder(point);
                base.WndProc(ref message);
            }
            finally { suppressClick = false; }
            return;
        }

        uint pointer = (uint)(message.WParam.ToInt64() & 0xffff);
        if (message.Msg == PointerDown && GetPointerType(pointer, out int type) && type == TouchPointer)
        {
            if (touchId == 0 && !Capture)
            {
                touchId = pointer;
                press = MessagePoint(message);
            }
            message.Result = 0;
            return;
        }
        if (touchId != 0 && pointer == touchId && message.Msg is PointerUpdate or PointerUp or PointerCaptureChanged)
        {
            bool canceled = (message.WParam.ToInt64() & (0x8000L << 16)) != 0;
            if (message.Msg == PointerUpdate && !canceled)
                UpdateReorder(MessagePoint(message));
            else
            {
                var point = MessagePoint(message);
                bool release = message.Msg == PointerUp && !canceled;
                bool tap = release && press != null && !dragging && !suppressClick &&
                    ClientRectangle.Contains(PointToClient(point));
                FinishReorder(release ? point : null);
                if (message.Msg != PointerUpdate)
                {
                    touchId = 0;
                    suppressClick = false;
                }
                if (tap) PerformClick();
            }
            message.Result = 0;
            return;
        }
        base.WndProc(ref message);
    }

    private void UpdateReorder(Point point)
    {
        if (press is not { } start || suppressClick) return;
        if (!dragging)
        {
            var threshold = SystemInformation.DragSize;
            if (CanReorder?.Invoke() != true || Math.Abs(point.Y - start.Y) < Math.Max(3, threshold.Height / 2)) return;
            dragging = true;
            BeginReorder?.Invoke(start);
        }
        PreviewReorder?.Invoke(point);
    }

    private void FinishReorder(Point? point)
    {
        press = null;
        if (!dragging) return;
        dragging = false;
        EndReorder?.Invoke(point);
    }

    private static Point MessagePoint(Message message)
    {
        long packed = message.LParam.ToInt64();
        return new Point((short)packed, (short)(packed >> 16));
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetPointerType(uint pointerId, out int pointerType);
}
