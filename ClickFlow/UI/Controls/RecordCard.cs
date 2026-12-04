using System.Drawing.Drawing2D;

namespace ClickFlow.UI.Controls;

internal class RecordCard : Control
{
    private bool _recording;
    private bool _hovered;
    private float _pulsePhase;
    private string _hint = L.T("F1 开始 / 停止", "F1 start / stop");
    private string _hotkeyLabel = "F1";

    public string HotkeyLabel
    {
        get => _hotkeyLabel;
        set
        {
            var next = string.IsNullOrWhiteSpace(value) ? "—" : value;
            if (_hotkeyLabel == next)
            {
                return;
            }

            _hotkeyLabel = next;
            Invalidate();
        }
    }

    public bool IsRecording
    {
        get => _recording;
        set
        {
            if (_recording == value) return;
            _recording = value;
            Invalidate();
        }
    }

    public float PulsePhase
    {
        get => _pulsePhase;
        set
        {
            if (Math.Abs(_pulsePhase - value) < 0.0005f) return;
            _pulsePhase = value;
            Invalidate();
        }
    }

    public string Hint
    {
        get => _hint;
        set
        {
            if (_hint == value) return;
            _hint = value ?? string.Empty;
            Invalidate();
        }
    }

    public RecordCard()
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
        Cursor = Cursors.Hand;
        TabStop = true;
        Height = 108;
        AccessibleRole = AccessibleRole.PushButton;
        AccessibleName = L.T("录制操作", "Recording");
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        base.OnPaintBackground(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new RectangleF(0, 0, Width, Height);

        var top = _recording
            ? Theme.Blend(Theme.Surface, Theme.Accent, 0.12)
            : _hovered
                ? Theme.SurfaceHover
                : Theme.SurfaceRaised;
        var bottom = _recording
            ? Theme.Blend(Theme.Bg, Theme.Accent, 0.08)
            : Theme.Surface;
        using (var gradient = new LinearGradientBrush(rect, top, bottom, 28f))
        {
            Theme.FillRounded(e.Graphics, rect, 16, gradient);
        }

        Theme.DrawRounded(
            e.Graphics,
            rect,
            16,
            _recording
                ? Theme.Alpha(Theme.Accent, 120)
                : _hovered
                    ? Theme.Alpha(Theme.Accent, 55)
                    : Theme.Border,
            _recording ? 1.4f : 1f);

        if (_recording)
        {
            var glowAlpha = (int)(38 * (1 - Math.Clamp(_pulsePhase, 0, 1)));
            using var glow = new Pen(Theme.Alpha(Theme.Accent, Math.Max(0, glowAlpha)), 1.2f);
            var diameter = LogicalToDeviceUnits(44) + _pulsePhase * LogicalToDeviceUnits(12);
            var center = LogicalToDeviceUnits(33);
            e.Graphics.DrawEllipse(glow, center - diameter / 2f, (Height - diameter) / 2f, diameter, diameter);
        }

        var size = LogicalToDeviceUnits(38);
        var circle = new RectangleF(LogicalToDeviceUnits(14), (Height - size) / 2f, size, size);
        using (var circleBrush = new SolidBrush(Theme.Alpha(Theme.Accent, 24)))
        {
            e.Graphics.FillEllipse(circleBrush, circle);
        }

        Theme.DrawRounded(e.Graphics, circle, size / 2f, Theme.Alpha(Theme.Accent, _recording ? 110 : 70));

        if (_recording)
        {
            Theme.FillRounded(e.Graphics, RectangleF.Inflate(circle, -size * 0.32f, -size * 0.32f),
                LogicalToDeviceUnits(4), Theme.Accent);
        }
        else
        {
            using var dot = new SolidBrush(Theme.Accent);
            e.Graphics.FillEllipse(dot, RectangleF.Inflate(circle, -size / 4f, -size / 4f));
        }

        var title = _recording
            ? L.T("停止录制", "Stop recording")
            : L.T("录制操作", "Record");
        var subtitle = _recording
            ? L.T("正在记录鼠标和键盘", "Capturing mouse and keyboard")
            : L.T("点击 · 拖动 · 滚轮 · 按键", "Click · drag · wheel · keys");

        const TextFormatFlags line = TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
            TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis |
            TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
        var textLeft = (int)circle.Right + LogicalToDeviceUnits(10);
        var right = Width - LogicalToDeviceUnits(14);
        var chipWidth = string.IsNullOrEmpty(_hotkeyLabel) ? 0 : TextRenderer.MeasureText(
            e.Graphics, _hotkeyLabel, Theme.BodySmall, Size.Empty, TextFormatFlags.NoPadding).Width +
            LogicalToDeviceUnits(16);
        var gap = LogicalToDeviceUnits(8);
        var titleWidth = TextRenderer.MeasureText(e.Graphics, title, Theme.Heading, Size.Empty,
            TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width;
        if (titleWidth + chipWidth + gap > right - textLeft)
        {
            chipWidth = 0;
        }

        var titleTop = LogicalToDeviceUnits(9);
        var titleHeight = LogicalToDeviceUnits(23);
        TextRenderer.DrawText(
            e.Graphics,
            title,
            Theme.Heading,
            new Rectangle(textLeft, titleTop, Math.Max(0, right - textLeft - (chipWidth > 0 ? chipWidth + gap : 0)),
                titleHeight),
            _recording ? Theme.AccentSoft : Theme.Text,
            line);

        TextRenderer.DrawText(
            e.Graphics,
            subtitle,
            Theme.BodySmall,
            new Rectangle(textLeft, titleTop + titleHeight, Math.Max(0, right - textLeft), LogicalToDeviceUnits(20)),
            Theme.Muted,
            line);

        if (chipWidth > 0)
        {
            var chip = new RectangleF(right - chipWidth, titleTop, chipWidth, titleHeight);
            Theme.FillRounded(e.Graphics, chip, 7, Theme.Alpha(Theme.SurfaceHover, 215));
            Theme.DrawRounded(e.Graphics, chip, 7, Theme.Alpha(Theme.Accent, 55));
            TextRenderer.DrawText(e.Graphics, _hotkeyLabel, Theme.BodySmall, chip.ToRectangle(),
                _recording ? Theme.AccentSoft : Theme.Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
        }

        TextRenderer.DrawText(
            e.Graphics,
            _hint,
            Theme.BodySmall,
            new Rectangle(textLeft, Height - LogicalToDeviceUnits(28), Math.Max(0, right - textLeft),
                LogicalToDeviceUnits(18)),
            Theme.MutedDim,
            line);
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

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            Focus();
            Invalidate();
        }

        base.OnMouseDown(e);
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
            e.Handled = true;
            OnClick(EventArgs.Empty);
        }

        base.OnKeyDown(e);
    }
}
