using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace AppRestarter
{
    // Remembers the size and position of the main window.
    public partial class Form1
    {
        private Size _defaultClientSize;

        // The last good placement; this is what gets saved. It is only updated while the window is not
        // minimized, because a minimized window reports a position of -32000 and an empty size.
        private WindowPlacement _placement;
        private bool _trackPlacement;

        // Set when the saved position was off screen and the window was opened here instead. The saved
        // position is kept until the user moves the window, so that a monitor that was only turned off
        // (or not ready yet when Windows started) gets its window back next time.
        private Rectangle? _fallbackBounds;

        private void RestoreWindowPlacement(WindowPlacement saved)
        {
            _placement = saved;
            ClientSize = saved.ClientSize;

            if (saved.Location is Point location)
            {
                var wanted = new Rectangle(location, Size);
                var visible = WindowPlacement.EnsureVisible(wanted,
                    Screen.PrimaryScreen.WorkingArea, Screen.AllScreens.Select(s => s.WorkingArea));

                StartPosition = FormStartPosition.Manual;
                Bounds = visible;

                if (visible != wanted)
                {
                    _fallbackBounds = Bounds;
                    AddToLog("The saved window position is off screen. The window was moved to the main screen.");
                }
            }

            if (saved.Maximized)
                WindowState = FormWindowState.Maximized;
        }

        private void ResetWindowPlacement()
        {
            _fallbackBounds = null;
            WindowState = FormWindowState.Normal;
            ClientSize = _defaultClientSize;
            Bounds = WindowPlacement.CenterIn(Screen.PrimaryScreen.WorkingArea, Size);

            CapturePlacement();
            SaveApplicationsToXml();
            AddToLog("Window size and position reset.");
        }

        private void CapturePlacement()
        {
            if (!_trackPlacement || WindowState == FormWindowState.Minimized)
                return;

            if (WindowState == FormWindowState.Maximized)
                _placement = _placement with { Maximized = true };
            else if (Bounds == _fallbackBounds)
                _placement = _placement with { Maximized = false };
            else
            {
                _fallbackBounds = null;
                _placement = new WindowPlacement(ClientSize, Location);
            }
        }

        // The window moves and resizes while it is being created, so tracking starts once it is shown.
        protected override void OnShown(EventArgs e)
        {
            _trackPlacement = true;
            CapturePlacement();
            base.OnShown(e);
        }

        protected override void OnMove(EventArgs e)
        {
            base.OnMove(e);
            CapturePlacement();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            CapturePlacement();
        }
    }
}
