using System.Runtime.InteropServices;

namespace GHelper.Library;

internal static class LibraryScrollSurfaces
{
    internal sealed class Carousel : FlowLayoutPanel
    {
        internal Action? Scrolled { get; set; }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            Scrolled?.Invoke();
            var position = AutoScrollPosition;
            int distance = e.Delta * SystemInformation.MouseWheelScrollLines / 3;
            AutoScrollPosition = WrapContents
                ? new Point(-position.X, Math.Max(0, -position.Y - distance))
                : new Point(Math.Max(0, -position.X - distance), -position.Y);
            if (e is HandledMouseEventArgs handled) handled.Handled = true;
        }
    }

    internal sealed class Description : TextBox
    {
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            SendMessage(Handle, 0x00B6, 0, -e.Delta * 3 / 120);
            if (e is HandledMouseEventArgs handled) handled.Handled = true;
        }
    }

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern nint SendMessage(nint window, uint message, nint wParam, nint lParam);
}
