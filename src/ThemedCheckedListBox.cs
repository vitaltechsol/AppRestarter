using System.Drawing;
using System.Windows.Forms;

namespace AppRestarter
{
    /// <summary>
    /// A checked list whose boxes match the themed check boxes and grow with the font.
    /// The standard one always draws small white system boxes.
    /// </summary>
    public class ThemedCheckedListBox : CheckedListBox
    {
        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= Items.Count) return;

            bool focused = Focused && (e.State & DrawItemState.Selected) != 0;
            using (var brush = new SolidBrush(focused ? Theme.SurfaceHover : BackColor))
                e.Graphics.FillRectangle(brush, e.Bounds);

            int size = Font.Height - 3;
            var box = new Rectangle(e.Bounds.X + 3, e.Bounds.Y + (e.Bounds.Height - size) / 2, size - 1, size - 1);
            Theme.DrawCheckBox(e.Graphics, box, GetItemChecked(e.Index), Enabled, focused: false);

            var textBounds = Rectangle.FromLTRB(box.Right + 4, e.Bounds.Top, e.Bounds.Right, e.Bounds.Bottom);
            TextRenderer.DrawText(e.Graphics, GetItemText(Items[e.Index]), Font, textBounds,
                Enabled ? ForeColor : Theme.TextDisabled,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis |
                TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        }
    }
}
