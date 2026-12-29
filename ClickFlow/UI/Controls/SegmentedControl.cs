using System.Drawing.Drawing2D;

namespace ClickFlow.UI.Controls;

internal class SegmentedControl : Control
{
    private string[] _items = Array.Empty<string>();
    private int _selectedIndex;
    private int _hoverIndex = -1;
    private Color _accentColor = Theme.Blue;
    private Color _selectedTextColor = Theme.Text;
    private bool _showAccentBar;

    public Glyph[] Icons { get; set; } = [];

    public string[] Items
    {
        get => _items;
        set
        {
            _items = value ?? Array.Empty<string>();
            _selectedIndex = Math.Clamp(_selectedIndex, 0, Math.Max(0, _items.Length - 1));
            Invalidate();
        }
    }

    public int SelectedIndex
    {
        get => _selectedIndex;
        set
        {
            var next = _items.Length == 0 ? 0 : Math.Clamp(value, 0, _items.Length - 1);
            if (_selectedIndex == next)
            {
                return;
            }

            _selectedIndex = next;
            Invalidate();
            if (IsHandleCreated)
            {
                AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
                AccessibilityNotifyClients(AccessibleEvents.Selection, next);
            }
            SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public Color AccentColor
    {
        get => _accentColor;
        set { _accentColor = value; Invalidate(); }
    }

    public Color SelectedTextColor
    {
        get => _selectedTextColor;
        set { _selectedTextColor = value; Invalidate(); }
    }

    public bool ShowAccentBar
    {
        get => _showAccentBar;
        set { _showAccentBar = value; Invalidate(); }
    }

    public event EventHandler? SelectedIndexChanged;

    public SegmentedControl()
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
        Font = Theme.BodyBold;
        Height = 36;
        Cursor = Cursors.Hand;
        TabStop = true;
        AccessibleRole = AccessibleRole.PageTabList;
    }

    protected override AccessibleObject CreateAccessibilityInstance() => new SegmentList(this);

    private sealed class SegmentList(SegmentedControl owner) : ControlAccessibleObject(owner)
    {
        public override string? Value => owner.Items.ElementAtOrDefault(owner.SelectedIndex);
        public override int GetChildCount() => owner.Items.Length;
        public override AccessibleObject? GetChild(int index) => index >= 0 && index < owner.Items.Length
            ? new Segment(owner, index) : null;
        public override AccessibleObject? GetSelected() => GetChild(owner.SelectedIndex);
        public override AccessibleObject? GetFocused() => owner.Focused ? GetSelected() : null;
    }

    private sealed class Segment(SegmentedControl owner, int index) : AccessibleObject
    {
        public override AccessibleObject Parent => owner.AccessibilityObject;
        public override AccessibleRole Role => AccessibleRole.PageTab;
        public override string? Name { get => owner.Items.ElementAtOrDefault(index); set { } }
        public override Rectangle Bounds => owner.RectangleToScreen(owner.ItemBounds(index));
        public override AccessibleStates State => AccessibleStates.Selectable |
            (owner.Enabled ? 0 : AccessibleStates.Unavailable) |
            (owner.SelectedIndex == index ? AccessibleStates.Selected |
                (owner.Focused ? AccessibleStates.Focused : 0) : 0);
        public override string DefaultAction => L.T("选择", "Select");
        public override void DoDefaultAction()
        {
            if (owner.Enabled && owner.Visible)
            {
                owner.Focus();
                owner.SelectedIndex = index;
            }
        }
    }

    private Rectangle ItemBounds(int index)
    {
        var pad = LogicalToDeviceUnits(3);
        var width = Math.Max(0, Width - 2 * pad);
        var count = Math.Max(1, Items.Length);
        var left = width * index / count;
        return new Rectangle(left + pad, pad, width * (index + 1) / count - left, Math.Max(0, Height - pad * 2));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var radius = LogicalToDeviceUnits(7);
        if (!ShowAccentBar)
        {
            Theme.FillRounded(g, ClientRectangle, radius, Theme.Field);
            Theme.DrawRounded(g, ClientRectangle, radius, Theme.Border);
        }

        const TextFormatFlags flags = TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix |
            TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis;
        for (var i = 0; i < Items.Length; i++)
        {
            var rect = ItemBounds(i);
            var selected = i == SelectedIndex;
            var ink = !Enabled ? Theme.MutedDim : selected ? SelectedTextColor : Theme.Muted;
            if (selected && !ShowAccentBar)
            {
                Theme.FillRounded(g, rect, radius - 1, Theme.Blend(Theme.Surface, AccentColor, Enabled ? .18 : .05));
                Theme.DrawRounded(g, rect, radius - 1, Theme.Alpha(AccentColor, Enabled ? 110 : 40));
            }
            else if (_hoverIndex == i && Enabled)
            {
                Theme.FillRounded(g, rect, radius, Theme.SurfaceHover);
            }

            if (ShowAccentBar && selected)
            {
                var barWidth = Math.Min(LogicalToDeviceUnits(32), rect.Width);
                Theme.FillRounded(g, new Rectangle(rect.Left + (rect.Width - barWidth) / 2,
                    rect.Bottom - LogicalToDeviceUnits(3), barWidth, LogicalToDeviceUnits(3)),
                    LogicalToDeviceUnits(2), Enabled ? AccentColor : Theme.MutedDim);
            }

            if (selected && Focused && ShowFocusCues)
                Theme.DrawRounded(g, rect, radius, Theme.Text, LogicalToDeviceUnits(2));

            var label = Items[i];
            var text = rect;
            var icon = Icons.ElementAtOrDefault(i);
            var iconSize = LogicalToDeviceUnits(20);
            var gap = LogicalToDeviceUnits(6);
            var labelWidth = TextRenderer.MeasureText(g, label, Font, Size.Empty, flags & ~TextFormatFlags.EndEllipsis).Width;
            if (icon != Glyph.None && iconSize + 2 * gap + labelWidth <= rect.Width)
            {
                var left = rect.Left + (rect.Width - labelWidth - iconSize - gap) / 2;
                Theme.DrawGlyph(g, icon, new Rectangle(left, rect.Top + (rect.Height - iconSize) / 2,
                    iconSize, iconSize), selected && Enabled ? AccentColor : ink);
                text.X = left + iconSize + gap;
                text.Width = labelWidth + gap;
            }
            TextRenderer.DrawText(g, label, Font, text, ink, flags | TextFormatFlags.HorizontalCenter);
        }
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (!Enabled)
        {
            if (_hoverIndex != -1)
            {
                _hoverIndex = -1;
                Invalidate();
            }

            return;
        }

        var index = HitTest(e.Location);
        if (index != _hoverIndex)
        {
            _hoverIndex = index;
            Invalidate();
        }

        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hoverIndex = -1;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (Enabled && e.Button == MouseButtons.Left)
        {
            Focus();
            var index = HitTest(e.Location);
            if (index >= 0)
            {
                SelectedIndex = index;
            }
        }

        base.OnMouseDown(e);
    }

    protected override bool IsInputKey(Keys keyData)
    {
        return keyData is Keys.Left or Keys.Right or Keys.Home or Keys.End || base.IsInputKey(keyData);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Left or Keys.Home)
        {
            SelectedIndex = e.KeyCode == Keys.Home ? 0 : _selectedIndex - 1;
            e.Handled = true;
        }
        else if (e.KeyCode is Keys.Right or Keys.End)
        {
            SelectedIndex = e.KeyCode == Keys.End ? Items.Length - 1 : _selectedIndex + 1;
            e.Handled = true;
        }

        base.OnKeyDown(e);
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        Cursor = Enabled ? Cursors.Hand : Cursors.Default;
        _hoverIndex = -1;
        Invalidate();
        base.OnEnabledChanged(e);
    }

    private int HitTest(Point point)
    {
        if (Items.Length == 0 || !ClientRectangle.Contains(point))
        {
            return -1;
        }

        for (var i = 0; i < Items.Length; i++)
        {
            if (ItemBounds(i).Contains(point)) return i;
        }
        return -1;
    }
}
