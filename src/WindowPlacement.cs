namespace AppRestarter
{
    /// <summary>
    /// Where the main window goes when it is not minimized or maximized.
    /// Location is null when it was never saved, which lets Windows choose.
    /// </summary>
    public sealed record WindowPlacement(Size ClientSize, Point? Location = null, bool Maximized = false)
    {
        // The part of the title bar that must be on a screen for the user to be able to drag the window.
        private const int TitleBarHeight = 30;
        private const int MinVisibleWidth = 100;
        private const int MinVisibleHeight = 15;

        /// <summary>
        /// Returns the bounds unchanged when the title bar can be reached on one of the screens.
        /// Otherwise returns bounds centered on the primary screen.
        /// </summary>
        public static Rectangle EnsureVisible(Rectangle bounds, Rectangle primaryArea, IEnumerable<Rectangle> allAreas)
        {
            var titleBar = new Rectangle(bounds.X, bounds.Y, bounds.Width, TitleBarHeight);
            bool reachable = allAreas.Any(area =>
            {
                var visible = Rectangle.Intersect(area, titleBar);
                return visible.Width >= MinVisibleWidth && visible.Height >= MinVisibleHeight;
            });

            return reachable ? bounds : CenterIn(primaryArea, bounds.Size);
        }

        /// <summary>Centers a window in the area, shrinking it if it does not fit.</summary>
        public static Rectangle CenterIn(Rectangle area, Size size)
        {
            int width = Math.Min(size.Width, area.Width);
            int height = Math.Min(size.Height, area.Height);
            return new Rectangle(
                area.X + (area.Width - width) / 2,
                area.Y + (area.Height - height) / 2,
                width, height);
        }
    }
}
