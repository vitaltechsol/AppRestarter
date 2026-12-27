# Theme and Font Scaling Guide

All colors and control styling live in `src/Theme.cs`. The font size setting (9, 10, 12 or 14)
lives in `src/FontManager.cs`.

## Dialogs

Call `Theme.Apply(this)` once in the constructor, after every control has been added:

```csharp
public MyForm()
{
    InitializeComponent();
    // add any controls created in code here
    Theme.Apply(this);
    Theme.StyleDangerButton(btnDelete);   // only for actions that remove something
}
```

`Theme.Apply` sets the font, scales the whole layout, colors every control, and makes the form's
`AcceptButton` the primary (teal) button. Set special label colors or fonts after the call.

### Designer rules

- Lay dialogs out for **9pt Segoe UI**; scaling to the other sizes is automatic.
- Don't set fonts, colors, `AutoScaleMode` or `AutoScaleDimensions` in the designer.
- Labels and check boxes: `AutoSize = true`. Buttons and inputs: a fixed size.
- Use `ThemedComboBox` and `ThemedCheckedListBox` instead of the standard controls, which always
  draw parts of themselves in light system colors.
- Layout: 16px margins, labels on the left, `Delete` bottom left, then `Save` and `Cancel` bottom right.

## Main window

`Form1.ApplyFontSize()` sizes the top row, navigation captions and log. It runs at startup and when
the setting changes. Navigation buttons keep a fixed size.

Cards are created in code. Use `FontManager.GetFont(relativeSize)` for text, `Theme` colors, and scale
fixed sizes by `FontManager.BaseFontSize / 9.0f`. Create menus with `Theme.CreateContextMenu()`.

## Testing

Check changes at 9 and 14: no clipped text, no overlapping fields, readable disabled controls.
