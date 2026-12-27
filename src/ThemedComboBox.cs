using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace AppRestarter
{
    /// <summary>
    /// A drop-down list drawn in theme colors. The standard ComboBox always draws its box and arrow
    /// in the light system style. Only supports <see cref="ComboBoxStyle.DropDownList"/>.
    /// </summary>
    public class ThemedComboBox : ComboBox
    {
        private const int ArrowWidth = 20;

        public ThemedComboBox()
        {
            DropDownStyle = ComboBoxStyle.DropDownList;
            DrawMode = DrawMode.OwnerDrawFixed;
            BackColor = Theme.SurfaceRaised;
            ForeColor = Theme.Text;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            UpdateItemHeight();
        }

        // Owner-drawn combo boxes do not follow the font by themselves. +2 matches the TextBox height.
        private void UpdateItemHeight() => ItemHeight = Font.Height + 2;

        protected override void OnFontChanged(EventArgs e)
        {
            base.OnFontChanged(e);
            UpdateItemHeight();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);

            var info = new COMBOBOXINFO { cbSize = Marshal.SizeOf<COMBOBOXINFO>() };
            if (GetComboBoxInfo(Handle, ref info))
                Theme.UseDarkScrollBars(info.hwndList);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor);

            using (var pen = new Pen(Focused || DroppedDown ? Theme.Accent : Theme.Border))
                e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);

            var color = Enabled ? ForeColor : Theme.TextDisabled;
            if (SelectedIndex >= 0)
                DrawItemText(e.Graphics, SelectedIndex, new Rectangle(2, 0, Width - ArrowWidth - 2, Height), color);

            Theme.DrawChevron(e.Graphics, new Rectangle(Width - ArrowWidth, 0, ArrowWidth, Height), color, up: false);
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0) return;

            bool selected = (e.State & DrawItemState.Selected) != 0;
            using (var brush = new SolidBrush(selected ? Theme.SurfaceHover : BackColor))
                e.Graphics.FillRectangle(brush, e.Bounds);

            DrawItemText(e.Graphics, e.Index, e.Bounds, ForeColor);
        }

        private void DrawItemText(Graphics graphics, int index, Rectangle bounds, Color color) =>
            TextRenderer.DrawText(graphics, GetItemText(Items[index]), Font, bounds, color,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis |
                TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);

        protected override void OnSelectedIndexChanged(EventArgs e) { base.OnSelectedIndexChanged(e); Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        protected override void OnDropDownClosed(EventArgs e) { base.OnDropDownClosed(e); Invalidate(); }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential)]
        private struct COMBOBOXINFO
        {
            public int cbSize;
            public RECT rcItem;
            public RECT rcButton;
            public int stateButton;
            public IntPtr hwndCombo;
            public IntPtr hwndItem;
            public IntPtr hwndList;
        }

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetComboBoxInfo(IntPtr hwnd, ref COMBOBOXINFO info);
    }
}
