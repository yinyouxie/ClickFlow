using System.Drawing.Drawing2D;

namespace ClickFlow.UI.Controls;

internal enum FlatButtonStyle
{
    Tint,
    Solid,
    Ghost,
    Outline
}

internal class FlatButton : Control
{
    private FlatButtonStyle _style = FlatButtonStyle.Tint;
    private Color _accentColor = Theme.Blue;
    private Glyph _icon = Glyph.None;
    private string _hotkey = string.Empty;
    private bool _hovered;
    private bool _pressed;
    protected bool Pressed => _pressed;
    protected bool Hovered => _hovered;
    private float _radius = 7f;

    public FlatButtonStyle Style
    {
        get => _style;
        set { _style = value; Invalidate(); }
    }

    public Color AccentColor
    {
        get => _accentColor;
        set { _accentColor = value; Invalidate(); }
    }

    public Glyph Icon
    {
        get => _icon;
        set { _icon = value; Invalidate(); }
    }

    public string Hotkey
    {
        get => _hotkey;
        set { _hotkey = value; Invalidate(); }
    }

    public float Radius
    {
        get => _radius;
        set { _radius = value; Invalidate(); }
    }

    public Color? CustomTextColor { get; set; }

    public FlatButton()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.UserPaint |
            ControlStyles.SupportsTransparentBackColor |
            ControlStyles.ResizeRedraw |
            ControlStyles.Selectable,
            true);
        SetStyle(ControlStyles.StandardClick | ControlStyles.StandardDoubleClick, false);
        BackColor = Color.Transparent;
        Font = Theme.LabelBold;
        Cursor = Cursors.Hand;
        TabStop = true;
        Height = 44;
        AccessibleRole = AccessibleRole.PushButton;
    }

    protected override AccessibleObject CreateAccessibilityInstance() => new ButtonAccessibleObject(this);

    private sealed class ButtonAccessibleObject(FlatButton owner) : ControlAccessibleObject(owner)
    {
        public override string? Name
        {
            get => owner.AccessibleName ?? owner.Text;
            set => owner.AccessibleName = value;
        }
        public override string? KeyboardShortcut => string.IsNullOrEmpty(owner.Hotkey) ? base.KeyboardShortcut : owner.Hotkey;
        public override string? DefaultAction => L.T("按下", "Press");

        public override void DoDefaultAction()
        {
            if (owner.Enabled && owner.Visible)
            {
                owner.OnClick(EventArgs.Empty);
            }
        }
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
        var enabled = Enabled;
        var accent = enabled ? AccentColor : Theme.MutedDim;

        var fill = Style switch
        {
            FlatButtonStyle.Solid => !enabled ? Theme.SurfaceHover : _pressed
                ? Theme.Blend(accent, Theme.Bg, 0.15)
                : _hovered ? Theme.Blend(accent, Theme.Text, 0.08) : accent,
            FlatButtonStyle.Tint => Theme.Alpha(accent, _pressed ? 44 : _hovered ? 34 : 22),
            FlatButtonStyle.Outline => _hovered || _pressed ? Theme.SurfaceHover : Theme.Field,
            _ => _pressed
                ? Theme.Alpha(Theme.SurfaceHover, 230)
                : _hovered
                    ? Theme.Alpha(Theme.SurfaceHover, 150)
                    : Color.Transparent
        };

        if (fill.A > 0)
        {
            Theme.FillRounded(e.Graphics, rect, radius, fill);
        }

        var border = Style switch
        {
            FlatButtonStyle.Solid => Color.Transparent,
            FlatButtonStyle.Tint => Theme.Alpha(accent, _hovered ? 90 : 52),
            FlatButtonStyle.Outline => _hovered && enabled ? accent : Theme.Border,
            _ => _hovered ? Theme.Border : Color.Transparent
        };

        if (border.A > 0)
        {
            Theme.DrawRounded(e.Graphics, rect, radius, border);
        }

        if (Focused && ShowFocusCues)
        {
            Theme.DrawRounded(
                e.Graphics,
                RectangleF.Inflate(rect, -3, -3),
                Math.Max(2, radius - 2),
                Style == FlatButtonStyle.Solid ? Theme.Contrast(fill) : Theme.Text,
                LogicalToDeviceUnits(2));
        }

        var solidText = enabled ? Theme.Contrast(fill) : Theme.MutedDim;
        var textColor = CustomTextColor ??
            (Style == FlatButtonStyle.Solid ? solidText : enabled ? Theme.Text : Theme.MutedDim);
        var iconColor = Style == FlatButtonStyle.Solid ? solidText : accent;
        var offset = _pressed ? 1 : 0;

        const TextFormatFlags singleLine = TextFormatFlags.SingleLine | TextFormatFlags.NoPadding |
            TextFormatFlags.NoPrefix;

        if (IconOnly)
        {
            var size = Math.Min(LogicalToDeviceUnits(22), Math.Min(Width, Height) - 4);
            if (size <= 0)
            {
                return;
            }
            var iconRect = new RectangleF(
                (Width - size) / 2f,
                (Height - size) / 2f + offset,
                size,
                size);
            Theme.DrawGlyph(e.Graphics, Icon, iconRect, iconColor, 1.7f);
        }
        else
        {
            var pad = LogicalToDeviceUnits(9);
            var gap = LogicalToDeviceUnits(6);
            var iconSize = LogicalToDeviceUnits(16);
            var labelWidth = TextRenderer.MeasureText(e.Graphics, Text, Font, Size.Empty, singleLine).Width;
            var hotkeyWidth = string.IsNullOrEmpty(Hotkey) ? 0
                : TextRenderer.MeasureText(e.Graphics, Hotkey, Theme.TinyMono, Size.Empty, singleLine).Width +
                  LogicalToDeviceUnits(12);
            var reserved = hotkeyWidth == 0 ? 0 : hotkeyWidth + gap;
            var showIcon = Icon != Glyph.None &&
                labelWidth + iconSize + gap + reserved + 2 * pad <= Width;
            if (labelWidth + reserved + 2 * pad > Width)
            {
                hotkeyWidth = 0;
                reserved = 0;
                showIcon = Icon != Glyph.None && labelWidth + iconSize + gap + 2 * pad <= Width;
            }

            var x = showIcon && hotkeyWidth == 0
                ? Math.Max(pad, (Width - labelWidth - gap - iconSize) / 2) : pad;
            if (showIcon)
            {
                var iconRect = new RectangleF(x, (Height - iconSize) / 2f + offset, iconSize, iconSize);
                Theme.DrawGlyph(e.Graphics, Icon, iconRect, iconColor, 1.7f);
                x += iconSize + gap;
            }

            var textRight = Width - pad - reserved;
            var centered = !showIcon && hotkeyWidth == 0;
            var textRect = new Rectangle(x, 0, Math.Max(0, textRight - x), Height);
            TextRenderer.DrawText(
                e.Graphics,
                Text,
                Font,
                textRect,
                textColor,
                (centered ? TextFormatFlags.HorizontalCenter : TextFormatFlags.Left) |
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | singleLine);

            if (hotkeyWidth > 0)
            {
                var hkHeight = LogicalToDeviceUnits(20);
                var hkRect = new RectangleF(
                    Width - pad - hotkeyWidth,
                    (Height - hkHeight) / 2f,
                    hotkeyWidth,
                    hkHeight);
                Theme.FillRounded(
                    e.Graphics,
                    hkRect,
                    LogicalToDeviceUnits(6),
                    Style == FlatButtonStyle.Solid
                        ? Theme.Alpha(solidText, 35)
                        : Theme.Alpha(Theme.Field, 180));
                Theme.DrawRounded(
                    e.Graphics,
                    hkRect,
                    LogicalToDeviceUnits(6),
                    Style == FlatButtonStyle.Solid
                        ? Theme.Alpha(solidText, 70)
                        : Theme.Border);
                TextRenderer.DrawText(
                    e.Graphics,
                    Hotkey,
                    Theme.TinyMono,
                    hkRect.ToRectangle(),
                    Style == FlatButtonStyle.Solid ? solidText : Theme.Muted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | singleLine);
            }
        }
    }

    private bool IconOnly => string.IsNullOrEmpty(Text) && Icon != Glyph.None;

    protected override void OnMouseEnter(EventArgs e)
    {
        _hovered = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hovered = false;
        _pressed = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            _pressed = true;
            Focus();
            Invalidate();
        }

        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        var shouldClick = _pressed && e.Button == MouseButtons.Left &&
                          ClientRectangle.Contains(e.Location) &&
                          Enabled;
        _pressed = false;
        Invalidate();
        base.OnMouseUp(e);
        if (shouldClick)
        {
            OnClick(EventArgs.Empty);
        }
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        Cursor = Enabled ? Cursors.Hand : Cursors.Default;
        Invalidate();
        base.OnEnabledChanged(e);
    }

    protected override void OnGotFocus(EventArgs e)
    {
        Invalidate();
        base.OnGotFocus(e);
    }

    protected override void OnLostFocus(EventArgs e)
    {
        Invalidate();
        base.OnLostFocus(e);
    }

    protected override bool IsInputKey(Keys keyData)
    {
        return keyData is Keys.Space or Keys.Enter || base.IsInputKey(keyData);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Space or Keys.Enter)
        {
            e.SuppressKeyPress = true;
            OnClick(EventArgs.Empty);
        }

        base.OnKeyDown(e);
    }
}

internal static class RectangleExtensions
{
    public static Rectangle ToRectangle(this RectangleF rect) =>
        Rectangle.Round(rect);
}
