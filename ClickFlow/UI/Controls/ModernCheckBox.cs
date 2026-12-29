using System.Drawing.Drawing2D;

namespace ClickFlow.UI.Controls;

internal class ModernCheckBox : Control
{
    private bool _checked;
    private bool _hovered;

    public bool Checked
    {
        get => _checked;
        set
        {
            if (_checked == value)
            {
                return;
            }

            _checked = value;
            Invalidate();
            if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.StateChange, -1);
            CheckedChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public Color AccentColor { get; set; } = Theme.Green;

    public event EventHandler? CheckedChanged;

    public ModernCheckBox()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.UserPaint |
            ControlStyles.SupportsTransparentBackColor |
            ControlStyles.ResizeRedraw |
            ControlStyles.Selectable,
            true);
        BackColor = Color.Transparent;
        Font = Theme.Body;
        Height = 24;
        Cursor = Cursors.Hand;
        TabStop = true;
        AccessibleRole = AccessibleRole.CheckButton;
    }

    protected override AccessibleObject CreateAccessibilityInstance() => new CheckAccessibleObject(this);

    private sealed class CheckAccessibleObject(ModernCheckBox owner) : ControlAccessibleObject(owner)
    {
        public override string? Name
        {
            get => owner.AccessibleName ?? owner.Text;
            set => owner.AccessibleName = value;
        }
        public override AccessibleStates State => base.State | (owner.Checked ? AccessibleStates.Checked : 0);
        public override string DefaultAction => owner.Checked ? L.T("取消选择", "Uncheck") : L.T("选择", "Check");
        public override void DoDefaultAction()
        {
            if (owner.Enabled && owner.Visible) owner.OnClick(EventArgs.Empty);
        }
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        base.OnPaintBackground(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var enabled = Enabled;
        var accent = enabled ? AccentColor : Theme.MutedDim;
        var size = LogicalToDeviceUnits(16);
        var radius = LogicalToDeviceUnits(5);
        var inset = LogicalToDeviceUnits(2);
        var box = new RectangleF(0, (Height - size) / 2f, size, size);
        if (Checked)
        {
            Theme.FillRounded(e.Graphics, box, radius, accent);
            Theme.DrawGlyph(
                e.Graphics,
                Glyph.Check,
                RectangleF.Inflate(box, -inset, -inset),
                Theme.Contrast(accent),
                1.7f);
        }
        else
        {
            Theme.FillRounded(e.Graphics, box, radius, enabled ? Theme.Field : Theme.Blend(Theme.Field, Theme.Bg, 0.5));
            Theme.DrawRounded(
                e.Graphics,
                box,
                radius,
                _hovered && enabled ? Theme.Alpha(AccentColor, 120) : Theme.Border);
        }

        if (Focused && ShowFocusCues)
        {
            Theme.DrawRounded(e.Graphics, RectangleF.Inflate(box, 0, inset), radius, accent);
        }

        var color = Enabled ? Theme.TextSoft : Theme.MutedDim;
        var textLeft = LogicalToDeviceUnits(24);
        TextRenderer.DrawText(
            e.Graphics,
            Text,
            Font,
            new Rectangle(textLeft, 0, Math.Max(0, Width - textLeft), Height),
            color,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
            TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis |
            TextFormatFlags.NoPadding);
    }

    protected override void OnClick(EventArgs e)
    {
        Checked = !Checked;
        base.OnClick(e);
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        _hovered = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hovered = false;
        Invalidate();
        base.OnMouseLeave(e);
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
        return keyData == Keys.Space || base.IsInputKey(keyData);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Space)
        {
            Checked = !Checked;
            e.SuppressKeyPress = true;
        }

        base.OnKeyDown(e);
    }
}
