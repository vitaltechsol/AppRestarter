using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace AppRestarter
{
    /// <summary>
    /// The one place that defines how the app looks. Dialogs call <see cref="Apply"/> at the end of
    /// control setup; everything else takes its colors from the palette below.
    /// </summary>
    public static class Theme
    {
        // ---------- Palette ----------

        public static readonly Color Window = Color.FromArgb(2, 6, 23);
        public static readonly Color NavBar = Color.FromArgb(3, 7, 18);
        public static readonly Color Surface = Color.FromArgb(15, 23, 42);
        public static readonly Color SurfaceAlt = Color.FromArgb(30, 41, 59);
        public static readonly Color SurfaceRaised = Color.FromArgb(31, 41, 55);   // cards, inputs, buttons
        public static readonly Color SurfaceHover = Color.FromArgb(51, 65, 85);
        public static readonly Color Border = Color.FromArgb(71, 85, 105);

        public static readonly Color Text = Color.FromArgb(229, 231, 235);
        public static readonly Color TextMuted = Color.FromArgb(148, 163, 184);
        public static readonly Color TextDisabled = Color.FromArgb(100, 116, 139);
        public static readonly Color TextFaint = Color.FromArgb(71, 85, 105);

        public static readonly Color Accent = Color.FromArgb(0, 172, 182);
        public static readonly Color AccentHover = Color.FromArgb(2, 205, 215);
        public static readonly Color OnAccent = Color.FromArgb(15, 23, 42);
        public static readonly Color GroupAction = Color.FromArgb(15, 89, 117);
        public static readonly Color Danger = Color.FromArgb(153, 27, 27);
        public static readonly Color DangerHover = Color.FromArgb(185, 28, 28);

        // ---------- Forms ----------

        /// <summary>
        /// Scales a dialog to the current font size and applies the theme to all of its controls.
        /// Call once, after every control has been added.
        /// </summary>
        public static void Apply(Form form)
        {
            FontManager.ConfigureFormForScaling(form);

            form.BackColor = Surface;
            form.ForeColor = Text;
            form.ShowIcon = false;
            form.MaximizeBox = false;
            form.MinimizeBox = false;
            UseDarkTitleBar(form);

            StyleChildren(form);

            if (form.AcceptButton is Button accept)
                StylePrimaryButton(accept);
        }

        private static void StyleChildren(Control parent)
        {
            foreach (Control control in parent.Controls)
            {
                switch (control)
                {
                    case Button button:
                        StyleButton(button);
                        button.Paint += PaintDisabledButton;
                        break;
                    case CheckBox or RadioButton:
                        StyleCheck((ButtonBase)control);
                        break;
                    case TextBox textBox:
                        textBox.BorderStyle = BorderStyle.FixedSingle;
                        StyleInput(textBox);
                        break;
                    case NumericUpDown number:
                        number.BorderStyle = BorderStyle.FixedSingle;
                        StyleInput(number);
                        number.Controls[0].Paint += PaintSpinner;
                        continue; // its children are internal to the control
                    case ListBox listBox: // also CheckedListBox
                        listBox.BorderStyle = BorderStyle.FixedSingle;
                        StyleInput(listBox);
                        UseDarkScrollBars(listBox);
                        if (listBox is not CheckedListBox) // which draws its own items
                        {
                            listBox.DrawMode = DrawMode.OwnerDrawFixed;
                            listBox.ItemHeight = listBox.Font.Height + 2;
                            listBox.DrawItem += DrawListItem;
                        }
                        break;
                    case GroupBox groupBox:
                        groupBox.Paint += PaintGroupBox;
                        break;
                }

                StyleChildren(control);
            }
        }

        private static void StyleInput(Control control)
        {
            control.BackColor = SurfaceRaised;
            control.ForeColor = Text;
        }

        private static void StyleCheck(ButtonBase control)
        {
            control.FlatStyle = FlatStyle.Flat;
            control.Paint += PaintCheck;

            // Auto-sizing only leaves room for the small standard box
            const int standardBoxWidth = 16;
            control.Padding = new Padding(0, 0, Math.Max(0, CheckTextOffset(control) - standardBoxWidth) + 2, 0);
        }

        // ---------- Buttons ----------

        public static void StyleButton(Button button) =>
            StyleButton(button, SurfaceRaised, SurfaceHover, Text, Border);

        /// <summary>The main action of a view or dialog (Save, OK, Add New...).</summary>
        public static void StylePrimaryButton(Button button) =>
            StyleButton(button, Accent, AccentHover, OnAccent, Accent);

        /// <summary>An action that removes something, or a recording in progress.</summary>
        public static void StyleDangerButton(Button button) =>
            StyleButton(button, Danger, DangerHover, Text, Danger);

        private static void StyleButton(Button button, Color back, Color hover, Color fore, Color border)
        {
            button.UseVisualStyleBackColor = false;
            button.FlatStyle = FlatStyle.Flat;
            button.BackColor = back;
            button.ForeColor = fore;
            button.FlatAppearance.BorderSize = 1;
            button.FlatAppearance.BorderColor = border;
            button.FlatAppearance.MouseOverBackColor = hover;
            button.FlatAppearance.MouseDownBackColor = back;
        }

        // ---------- Menus ----------

        public static ContextMenuStrip CreateContextMenu() => new()
        {
            Renderer = new MenuRenderer(),
            BackColor = SurfaceRaised,
            ForeColor = Text,
            Font = FontManager.GetFont()
        };

        private sealed class MenuRenderer : ToolStripProfessionalRenderer
        {
            public MenuRenderer() : base(new MenuColors()) => RoundedEdges = false;
        }

        private sealed class MenuColors : ProfessionalColorTable
        {
            public override Color ToolStripDropDownBackground => SurfaceRaised;
            public override Color ImageMarginGradientBegin => SurfaceRaised;
            public override Color ImageMarginGradientMiddle => SurfaceRaised;
            public override Color ImageMarginGradientEnd => SurfaceRaised;
            public override Color MenuBorder => Border;
            public override Color MenuItemBorder => SurfaceHover;
            public override Color MenuItemSelected => SurfaceHover;
            public override Color MenuItemSelectedGradientBegin => SurfaceHover;
            public override Color MenuItemSelectedGradientEnd => SurfaceHover;
            public override Color SeparatorDark => Border;
            public override Color SeparatorLight => SurfaceRaised;
        }

        // ---------- Custom painting for parts WinForms always draws light ----------

        // The standard disabled text color is derived from the background and unreadable on dark ones.
        private static void PaintDisabledButton(object? sender, PaintEventArgs e)
        {
            var button = (Button)sender!;
            if (button.Enabled) return;

            e.Graphics.Clear(Surface);
            using (var pen = new Pen(SurfaceRaised))
                e.Graphics.DrawRectangle(pen, 0, 0, button.Width - 1, button.Height - 1);
            TextRenderer.DrawText(e.Graphics, button.Text, button.Font, button.ClientRectangle, TextDisabled,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        private static int CheckBoxSize(Control control) => control.Font.Height - 2;

        private static int CheckTextOffset(Control control) => CheckBoxSize(control) + 4;

        // Draws the check box or radio button so that it grows with the font.
        private static void PaintCheck(object? sender, PaintEventArgs e)
        {
            var control = (ButtonBase)sender!;
            int size = CheckBoxSize(control);
            var box = new Rectangle(0, (control.Height - size) / 2, size - 1, size - 1);

            e.Graphics.Clear(control.BackColor);
            if (control is RadioButton radio)
                DrawRadioButton(e.Graphics, box, radio.Checked, radio.Enabled, radio.Focused);
            else
                DrawCheckBox(e.Graphics, box, ((CheckBox)control).Checked, control.Enabled, control.Focused);

            int textLeft = CheckTextOffset(control);
            TextRenderer.DrawText(e.Graphics, control.Text, control.Font,
                new Rectangle(textLeft, 0, control.Width - textLeft, control.Height),
                control.Enabled ? control.ForeColor : TextDisabled,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }

        private static Color CheckBorder(bool isChecked, bool enabled, bool focused) =>
            !enabled ? TextDisabled : isChecked || focused ? Accent : TextMuted;

        internal static void DrawCheckBox(Graphics graphics, Rectangle box, bool isChecked, bool enabled, bool focused)
        {
            using (var fill = new SolidBrush(!isChecked ? SurfaceRaised : enabled ? Accent : TextDisabled))
                graphics.FillRectangle(fill, box);
            using (var border = new Pen(CheckBorder(isChecked, enabled, focused)))
                graphics.DrawRectangle(border, box);
            if (!isChecked) return;

            var previous = graphics.SmoothingMode;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var tick = new Pen(OnAccent, box.Width / 7f))
            {
                graphics.DrawLines(tick, new[]
                {
                    new PointF(box.X + box.Width * 0.22f, box.Y + box.Height * 0.52f),
                    new PointF(box.X + box.Width * 0.44f, box.Y + box.Height * 0.74f),
                    new PointF(box.X + box.Width * 0.80f, box.Y + box.Height * 0.28f)
                });
            }
            graphics.SmoothingMode = previous;
        }

        private static void DrawRadioButton(Graphics graphics, Rectangle box, bool isChecked, bool enabled, bool focused)
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var fill = new SolidBrush(SurfaceRaised))
                graphics.FillEllipse(fill, box);
            using (var border = new Pen(CheckBorder(isChecked, enabled, focused)))
                graphics.DrawEllipse(border, box);
            if (!isChecked) return;

            using var dot = new SolidBrush(enabled ? Accent : TextDisabled);
            graphics.FillEllipse(dot, RectangleF.Inflate(box, -box.Width * 0.27f, -box.Height * 0.27f));
        }

        private static void DrawListItem(object? sender, DrawItemEventArgs e)
        {
            if (e.Index < 0) return;

            var list = (ListBox)sender!;
            bool selected = (e.State & DrawItemState.Selected) != 0;
            using (var brush = new SolidBrush(selected ? GroupAction : list.BackColor))
                e.Graphics.FillRectangle(brush, e.Bounds);

            TextRenderer.DrawText(e.Graphics, list.GetItemText(list.Items[e.Index]), list.Font, e.Bounds,
                list.Enabled ? list.ForeColor : TextDisabled,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis |
                TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        }

        private static void PaintGroupBox(object? sender, PaintEventArgs e)
        {
            var box = (GroupBox)sender!;
            var textSize = TextRenderer.MeasureText(box.Text, box.Font);
            int top = textSize.Height / 2;

            e.Graphics.Clear(box.BackColor);
            using (var pen = new Pen(Border))
                e.Graphics.DrawRectangle(pen, 0, top, box.Width - 1, box.Height - top - 1);

            TextRenderer.DrawText(e.Graphics, box.Text, box.Font, new Point(8, 0), TextMuted, box.BackColor);
        }

        private static void PaintSpinner(object? sender, PaintEventArgs e)
        {
            var buttons = (Control)sender!;
            int half = buttons.Height / 2;

            e.Graphics.Clear(SurfaceRaised);
            var color = buttons.Enabled ? Text : TextDisabled;
            DrawChevron(e.Graphics, new Rectangle(0, 0, buttons.Width, half), color, up: true);
            DrawChevron(e.Graphics, new Rectangle(0, half, buttons.Width, buttons.Height - half), color, up: false);
        }

        internal static void DrawChevron(Graphics graphics, Rectangle bounds, Color color, bool up)
        {
            float centerX = bounds.Left + bounds.Width / 2f;
            float centerY = bounds.Top + bounds.Height / 2f;
            float tip = up ? -1.5f : 1.5f;

            var previous = graphics.SmoothingMode;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var pen = new Pen(color, 1.4f))
            {
                graphics.DrawLines(pen, new[]
                {
                    new PointF(centerX - 3.5f, centerY - tip),
                    new PointF(centerX, centerY + tip),
                    new PointF(centerX + 3.5f, centerY - tip)
                });
            }
            graphics.SmoothingMode = previous;
        }

        // ---------- Native window parts ----------

        /// <summary>Dark title bar. Ignored by Windows versions that do not support it.</summary>
        public static void UseDarkTitleBar(Form form) => WhenHandleExists(form, handle =>
        {
            const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
            int enabled = 1;
            DwmSetWindowAttribute(handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref enabled, sizeof(int));
        });

        /// <summary>Dark scroll bars. Ignored by Windows versions that do not support it.</summary>
        public static void UseDarkScrollBars(Control control) => WhenHandleExists(control, UseDarkScrollBars);

        internal static void UseDarkScrollBars(IntPtr handle) => SetWindowTheme(handle, "DarkMode_Explorer", null);

        // Handles can be recreated, so this runs for the current handle and for every later one.
        private static void WhenHandleExists(Control control, Action<IntPtr> action)
        {
            control.HandleCreated += (_, _) => action(control.Handle);
            if (control.IsHandleCreated)
                action(control.Handle);
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        private static extern int SetWindowTheme(IntPtr hwnd, string? subAppName, string? subIdList);
    }
}
