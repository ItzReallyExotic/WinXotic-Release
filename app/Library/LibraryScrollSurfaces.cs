using System.Runtime.InteropServices;

namespace GHelper.Library;

internal static class LibraryScrollSurfaces
{
    internal sealed class Carousel : FlowLayoutPanel
    {
        private readonly System.Windows.Forms.Timer animation = new() { Interval = 15 };
        private Point start, target;
        private long started;
        private int duration;
        private bool focusing;

        internal Action? Scrolled { get; set; }
        internal Action? ScrollInput { get; set; }

        internal Carousel()
        {
            DoubleBuffered = true;
            animation.Tick += (_, _) => Animate();
        }

        private Point Offset => new(-AutoScrollPosition.X, -AutoScrollPosition.Y);

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (e is HandledMouseEventArgs handled) handled.Handled = true;
            int lines = SystemInformation.MouseWheelScrollLines;
            if (lines == 0 || e.Delta == 0) return;
            Point next = animation.Enabled ? target : Offset;
            int step = lines < 0 ? (WrapContents ? ClientSize.Height : ClientSize.Width) :
                Math.Max(1, 36 * DeviceDpi / 96) * lines;
            int distance = (int)Math.Round(step * (e.Delta / 120d));
            ScrollInput?.Invoke();
            MoveTo(WrapContents ? new Point(next.X, next.Y - distance) : new Point(next.X - distance, next.Y));
        }

        internal void FocusTile(Control button)
        {
            focusing = true;
            try { button.Focus(); }
            finally { focusing = false; }
            if (button.Parent is not { } tile || tile.Parent != this) return;
            var offset = Offset;
            var viewport = Parent?.ClientSize ?? ClientSize;
            int inset = Padding.Left;
            int x = tile.Left < inset ? tile.Left - inset :
                tile.Right > viewport.Width - Padding.Right ? tile.Right - viewport.Width + Padding.Right : 0;
            int y = 0;
            if (WrapContents)
                y = tile.Top < Padding.Top ? tile.Top - Padding.Top :
                    tile.Bottom > viewport.Height - Padding.Bottom ? tile.Bottom - viewport.Height + Padding.Bottom : 0;
            MoveTo(new Point(offset.X + x, offset.Y + y));
        }

        protected override Point ScrollToControl(Control activeControl) =>
            focusing ? AutoScrollPosition : base.ScrollToControl(activeControl);

        private void MoveTo(Point destination)
        {
            target = new Point(Math.Clamp(destination.X, 0, Limit(HorizontalScroll)),
                Math.Clamp(destination.Y, 0, Limit(VerticalScroll)));
            start = Offset;
            animation.Stop();
            if (start == target) return;
            if (CosmicLibraryForm.ReduceMotion)
            {
                ApplyPosition(target);
                return;
            }
            started = Environment.TickCount64;
            duration = Math.Clamp(100 + Math.Max(Math.Abs(target.X - start.X), Math.Abs(target.Y - start.Y)) / 3, 130, 250);
            animation.Start();
        }

        private static int Limit(ScrollProperties bar) => bar.Visible ? Math.Max(0, bar.Maximum - bar.LargeChange + 1) : 0;

        private void Animate()
        {
            double progress = Math.Min(1, (Environment.TickCount64 - started) / (double)duration);
            double eased = 1 - Math.Pow(1 - progress, 3);
            ApplyPosition(new Point(start.X + (int)Math.Round((target.X - start.X) * eased),
                start.Y + (int)Math.Round((target.Y - start.Y) * eased)));
            if (progress >= 1) animation.Stop();
        }

        private void ApplyPosition(Point position)
        {
            if (position == Offset) return;
            AutoScrollPosition = position;
            Scrolled?.Invoke();
        }

        protected override void OnScroll(ScrollEventArgs se)
        {
            animation.Stop();
            base.OnScroll(se);
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            if (!Visible) animation.Stop();
            base.OnVisibleChanged(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) animation.Dispose();
            base.Dispose(disposing);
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
