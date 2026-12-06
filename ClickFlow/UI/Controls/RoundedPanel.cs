using System.Drawing.Drawing2D;

namespace ClickFlow.UI.Controls;

internal class RoundedPanel : Panel
{
    private float _radius = 16f;
    private Color _fillColor = Theme.Surface;
    private Color _borderColor = Theme.Border;
    private float _borderWidth = 1f;
    private bool _showBorder = true;

    public float Radius
    {
        get => _radius;
        set { _radius = value; Invalidate(); }
    }

    public Color FillColor
    {
        get => _fillColor;
        set { _fillColor = value; Invalidate(); }
    }

    public Color BorderColor
    {
        get => _borderColor;
        set { _borderColor = value; Invalidate(); }
    }

    public float BorderWidth
    {
        get => _borderWidth;
        set { _borderWidth = value; Invalidate(); }
    }

    public bool ShowBorder
    {
        get => _showBorder;
        set { _showBorder = value; Invalidate(); }
    }

    public Color? SectionAccent { get; private set; }

    public void ApplySectionAccent(Color accent)
    {
        SectionAccent = accent;
        FillColor = Theme.Blend(Theme.Surface, accent, Theme.IsLight ? 0.065 : 0.105);
        BorderColor = Theme.Blend(Theme.Border, accent, 0.27);
        foreach (Control content in Controls)
        {
            content.BackColor = FillColor;
        }
    }

    public RoundedPanel()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.UserPaint |
            ControlStyles.SupportsTransparentBackColor |
            ControlStyles.ResizeRedraw,
            true);
        BackColor = Color.Transparent;
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        base.OnPaintBackground(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new RectangleF(0, 0, Width, Height);
        var radius = Radius * DeviceDpi / 96f;
        using var path = Theme.Rounded(rect, radius);
        using var brush = new SolidBrush(FillColor);
        e.Graphics.FillPath(brush, path);

        if (ShowBorder && BorderWidth > 0)
        {
            Theme.DrawRounded(
                e.Graphics,
                new RectangleF(0, 0, Width, Height),
                radius,
                BorderColor,
                BorderWidth);
        }

        base.OnPaint(e);
    }
}
