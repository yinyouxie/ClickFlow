using System.Drawing.Drawing2D;
using System.Globalization;

namespace ClickFlow.UI.Controls;

internal class NumberStepper : Control
{
    private int _value;
    private int _min;
    private int _max = 100;
    private int _step = 1;
    private int _scale = 1;
    private string _suffix = string.Empty;
    private string _zeroText = "0";
    private bool _hoverLeft;
    private bool _hoverRight;
    private readonly TextBox _editor;
    private bool _editing;

    public int Value
    {
        get => _value;
        set
        {
            var next = Math.Clamp(value, Min, Max);
            if (_value == next)
            {
                return;
            }

            _value = next;
            if (_editing)
            {
                _editor.Text = FormatValue();
            }
            Invalidate();
            if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
            ValueChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public int Min
    {
        get => _min;
        set
        {
            _min = value;
            _max = Math.Max(_max, _min);
            if (_value < _min)
            {
                Value = _min;
            }
        }
    }

    public int Max
    {
        get => _max;
        set
        {
            _max = Math.Max(value, _min);
            if (_value > _max)
            {
                Value = _max;
            }
        }
    }

    public int Step
    {
        get => _step;
        set => _step = Math.Max(1, value);
    }

    /// <summary>100 displays 125 as 1.25.</summary>
    public int ValueScale
    {
        get => _scale;
        set
        {
            _scale = Math.Max(1, value);
            Invalidate();
        }
    }

    public string Suffix
    {
        get => _suffix;
        set
        {
            _suffix = value ?? string.Empty;
            Invalidate();
        }
    }

    public string ZeroText
    {
        get => _zeroText;
        set
        {
            _zeroText = value ?? string.Empty;
            Invalidate();
        }
    }

    public event EventHandler? ValueChanged;

    public NumberStepper()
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
        Height = 34;
        Cursor = Cursors.Hand;
        TabStop = true;
        AccessibleRole = AccessibleRole.SpinButton;
        AccessibleDescription = L.T("按 Enter 编辑数值", "Press Enter to edit the value");

        _editor = new TextBox
        {
            BorderStyle = BorderStyle.None,
            TextAlign = HorizontalAlignment.Center,
            BackColor = Theme.Field,
            ForeColor = Theme.Text,
            Font = Font,
            ShortcutsEnabled = true,
            MaxLength = 10,
            TabStop = false,
            Visible = false
        };
        _editor.KeyDown += EditorKeyDown;
        _editor.LostFocus += (_, _) => EndEdit(commit: true);
        Controls.Add(_editor);
    }

    protected override AccessibleObject CreateAccessibilityInstance() => new StepperAccessibleObject(this);

    private sealed class StepperAccessibleObject(NumberStepper owner) : ControlAccessibleObject(owner)
    {
        public override string? Value
        {
            get => owner.DisplayValue();
            set { if (owner.Enabled && value != null) owner.CommitValue(value); }
        }

        public override string DefaultAction => L.T("编辑数值", "Edit value");
        public override void DoDefaultAction()
        {
            if (owner.Visible && owner.Enabled) owner.BeginEdit();
        }
    }

    private int ButtonWidth => Math.Min(LogicalToDeviceUnits(28),
        Math.Max(0, (Width - LogicalToDeviceUnits(30)) / 2));

    private Rectangle ValueBounds
    {
        get
        {
            var inset = ButtonWidth + LogicalToDeviceUnits(2);
            return new Rectangle(inset, 0, Math.Max(0, Width - 2 * inset), Height);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var radius = LogicalToDeviceUnits(8);
        var bounds = new RectangleF(0, 0, Width, Height);
        Theme.FillRounded(e.Graphics, bounds, radius,
            Enabled ? Theme.Field : Theme.Blend(Theme.Field, Theme.Bg, 0.55));
        Theme.DrawRounded(e.Graphics, bounds, radius,
            ContainsFocus && Enabled ? Theme.Blue : Theme.Border, ContainsFocus ? LogicalToDeviceUnits(2) : 1);

        var buttonWidth = ButtonWidth;
        DrawStepButton(0, Glyph.Minus, _hoverLeft, Value > Min);
        DrawStepButton(Width - buttonWidth, Glyph.Plus, _hoverRight, Value < Max);

        if (!_editing)
        {
            TextRenderer.DrawText(e.Graphics, DisplayValue(), Font, ValueBounds,
                Enabled ? Theme.Text : Theme.Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        }

        void DrawStepButton(int left, Glyph glyph, bool hovered, bool canAdjust)
        {
            var button = new RectangleF(left, 0, buttonWidth, Height);
            if (Enabled && hovered && canAdjust)
            {
                var padding = LogicalToDeviceUnits(3);
                Theme.FillRounded(e.Graphics, RectangleF.Inflate(button, -padding, -padding),
                    LogicalToDeviceUnits(6), Theme.SurfaceHover);
            }

            var size = LogicalToDeviceUnits(12);
            var icon = new RectangleF(left + (buttonWidth - size) / 2f, (Height - size) / 2f, size, size);
            Theme.DrawGlyph(e.Graphics, glyph, icon, Enabled && canAdjust ? Theme.Muted : Theme.MutedDim, 1.5f);
        }
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        LayoutEditor();
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        LayoutEditor();
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        if (_editor != null)
        {
            _editor.Font = Font;
            LayoutEditor();
        }
    }

    private void LayoutEditor()
    {
        if (_editor == null)
        {
            return;
        }

        var bounds = ValueBounds;
        var height = _editor.PreferredHeight;
        _editor.SetBounds(bounds.X, (Height - height) / 2, Math.Max(1, bounds.Width), height);
    }

    private void BeginEdit()
    {
        if (!Enabled || _editing)
        {
            return;
        }

        _editing = true;
        _editor.AccessibleName = AccessibleName;
        _editor.BackColor = Theme.Field;
        _editor.ForeColor = Theme.Text;
        _editor.Text = FormatValue();
        LayoutEditor();
        _editor.Show();
        _editor.Focus();
        _editor.SelectAll();
        Invalidate();
    }

    private void EndEdit(bool commit)
    {
        if (!_editing)
        {
            return;
        }

        _editing = false;
        if (commit)
        {
            CommitValue(_editor.Text);
        }
        _editor.Hide();
        Invalidate();
    }

    private void EditorKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Enter or Keys.Escape)
        {
            EndEdit(commit: e.KeyCode == Keys.Enter);
            Focus();
            e.SuppressKeyPress = true;
        }
        else if (e.KeyCode is Keys.Up or Keys.Down)
        {
            Adjust(e.KeyCode == Keys.Up ? Step : -Step);
            _editor.SelectAll();
            e.SuppressKeyPress = true;
        }
    }

    private void CommitValue(string value)
    {
        var text = value.Trim();
        if (_suffix.Length > 0 && text.EndsWith(_suffix, StringComparison.OrdinalIgnoreCase))
        {
            text = text[..^_suffix.Length].Trim();
        }
        text = text.Replace(" ", string.Empty);

        if (_scale == 1)
        {
            if (int.TryParse(text.Replace(",", string.Empty), out var integer))
            {
                Value = integer;
            }
            return;
        }

        if ((double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) ||
             double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out parsed)) &&
            double.IsFinite(parsed))
        {
            Value = (int)Math.Clamp(Math.Round(parsed * _scale), Min, Max);
        }
    }

    private string DisplayValue()
    {
        if (Value == 0 && _zeroText.Length > 0 && _zeroText != "0")
        {
            return _zeroText;
        }

        var value = FormatValue();
        return _suffix.Length == 0 ? value : _suffix == "×" ? value + _suffix : value + " " + _suffix;
    }

    private string FormatValue() => _scale == 1
        ? Value.ToString(CultureInfo.InvariantCulture)
        : (Value / (double)_scale).ToString("0.##", CultureInfo.InvariantCulture);

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var left = Enabled && e.X < ButtonWidth;
        var right = Enabled && e.X >= Width - ButtonWidth;
        if (left != _hoverLeft || right != _hoverRight)
        {
            _hoverLeft = left;
            _hoverRight = right;
            Invalidate();
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        if (_hoverLeft || _hoverRight)
        {
            _hoverLeft = false;
            _hoverRight = false;
            Invalidate();
        }
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (Enabled && e.Button == MouseButtons.Left)
        {
            if (e.X >= ButtonWidth && e.X < Width - ButtonWidth)
            {
                BeginEdit();
            }
            else
            {
                Focus();
                Adjust(e.X < Width / 2 ? -Step : Step);
            }
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (Enabled && ContainsFocus && e.Delta != 0)
        {
            Adjust(e.Delta > 0 ? Step : -Step);
        }
        base.OnMouseWheel(e);
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        if (!Enabled)
        {
            EndEdit(commit: true);
        }
        Cursor = Enabled ? Cursors.Hand : Cursors.Default;
        _hoverLeft = false;
        _hoverRight = false;
        Invalidate();
        base.OnEnabledChanged(e);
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

    protected override bool IsInputKey(Keys keyData) =>
        keyData is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Enter ||
        base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Up or Keys.Right)
        {
            Adjust(Step);
            e.Handled = true;
        }
        else if (e.KeyCode is Keys.Down or Keys.Left)
        {
            Adjust(-Step);
            e.Handled = true;
        }
        else if (e.KeyCode == Keys.Enter)
        {
            BeginEdit();
            e.SuppressKeyPress = true;
        }
        base.OnKeyDown(e);
    }

    private void Adjust(int amount)
    {
        Value = (int)Math.Clamp((long)Value + amount, Min, Max);
    }
}
