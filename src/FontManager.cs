using System;
using System.Drawing;
using System.Windows.Forms;

namespace AppRestarter
{
    public static class FontManager
    {
        private static float _baseFontSize = 10.0f;
        public static float BaseFontSize
        {
            get => _baseFontSize;
            set
            {
                // Snap to allowed values: 9, 10, 12, 14
                if (value <= 9.0f) _baseFontSize = 9.0f;
                else if (value <= 10.0f) _baseFontSize = 10.0f;
                else if (value <= 13.0f) _baseFontSize = 12.0f;
                else _baseFontSize = 14.0f;
            }
        }

        public static Font GetFont(float relativeSize = 1.0f, FontStyle style = FontStyle.Regular)
        {
            float size = _baseFontSize * relativeSize;
            return new Font("Segoe UI", size, style);
        }

        // Every dialog is laid out in the designer at 9pt Segoe UI, whose average character is 7x15.
        private static readonly SizeF DesignerFontDimensions = new SizeF(7F, 15F);

        /// <summary>
        /// Sets the current font on a dialog and scales its whole layout to match.
        /// Called by <see cref="Theme.Apply"/>.
        /// </summary>
        public static void ConfigureFormForScaling(Form form)
        {
            if (form == null) return;

            // Order matters. While auto-scaling is on, a font change resets the scaling baseline without
            // resizing anything, and changing the mode clears AutoScaleDimensions.
            form.AutoScaleMode = AutoScaleMode.None;
            form.Font = GetFont();
            form.AutoScaleMode = AutoScaleMode.Font;
            form.AutoScaleDimensions = DesignerFontDimensions;
            form.PerformAutoScale();

            // On small screens, scroll instead of letting the buttons fall off the bottom.
            var available = Screen.FromPoint(Cursor.Position).WorkingArea.Size;
            if (form.Height > available.Height || form.Width > available.Width)
            {
                form.AutoScroll = true;
                form.Size = new Size(
                    Math.Min(form.Width + SystemInformation.VerticalScrollBarWidth, available.Width),
                    Math.Min(form.Height, available.Height));
            }
        }
    }
}