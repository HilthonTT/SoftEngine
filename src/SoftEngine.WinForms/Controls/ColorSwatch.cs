using SoftEngine.Core.Diagnostics;
using System.ComponentModel;

namespace SoftEngine.WinForms.Controls;

/// <summary>A colour, shown as itself; clicking it asks for another.</summary>
internal sealed class ColorSwatch : Control
{
    private ColorRGB _value;

    public ColorSwatch()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Height = 22;
        Cursor = Cursors.Hand;
        BackColor = Theme.Panel;
    }

    /// <summary>A colour was chosen by the person, not set by the program.</summary>
    public event EventHandler<ColorRGB>? Picked;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public ColorRGB Value
    {
        get => _value;
        set
        {
            if (_value.R == value.R && _value.G == value.G && _value.B == value.B)
            {
                return;
            }

            _value = value;
            Invalidate();
        }
    }

    protected override void OnClick(EventArgs e)
    {
        base.OnClick(e);

        using var dialog = new ColorDialog { Color = Color.FromArgb(_value.R, _value.G, _value.B), FullOpen = true };

        if (dialog.ShowDialog(FindForm()) == DialogResult.OK)
        {
            Picked?.Invoke(this, new ColorRGB(dialog.Color.R, dialog.Color.G, dialog.Color.B));
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(BackColor);
        Theme.FillRounded(e.Graphics, Color.FromArgb(_value.R, _value.G, _value.B), new RectangleF(0, 0, Width - 1, Height - 1), 3);
    }
}
