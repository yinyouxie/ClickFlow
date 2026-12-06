using System.Drawing.Drawing2D;

namespace ClickFlow.UI.Controls;

internal class AutoPulseView : Control
{
    private long _count;
    private string _countText = "0";
    private bool _running;
    private float _pulsePhase;
    private string _status = L.T("准备就绪", "Ready");
    private string _detail = L.T("按 F4 开始连点，F3 随时停止", "F4 starts; F3 stops");
    private string _position = L.T("当前位置", "Current position");
    private bool _doubleClick;

    public bool IsDoubleClickMode
    {
        get => _doubleClick;
        set
        {
            if (_doubleClick == value) return;
            _doubleClick = value;
            Invalidate();
        }
    }

    public long Count
    {
        get => _count;
        set
        {
            if (_count == value) return;
            _count = value;
            _countText = value.ToString("N0");
            Invalidate();
        }
    }

    public bool Running
    {
        get => _running;
        set
        {
            if (_running == value) return;
            _running = value;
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

    public string Status
    {
        get => _status;
        set
        {
            if (_status == value) return;
            _status = value ?? string.Empty;
            Invalidate();
        }
    }

    public string Detail
    {
        get => _detail;
        set
        {
            if (_detail == value) return;
            _detail = value ?? string.Empty;
            Invalidate();
        }
    }

    public string PositionText
    {
        get => _position;
        set
        {
            if (_position == value) return;
            _position = value ?? string.Empty;
            Invalidate();
        }
    }

    public AutoPulseView()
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

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var accent = _running ? Theme.Green : Theme.Blue;
        var pad = LogicalToDeviceUnits(12);
        var statusHeight = LogicalToDeviceUnits(24);
        var detailHeight = LogicalToDeviceUnits(20);
        var positionHeight = LogicalToDeviceUnits(24);
        var gap = LogicalToDeviceUnits(6);
        var textHeight = statusHeight + detailHeight + positionHeight + 2 * gap;
        var diameter = Math.Min(LogicalToDeviceUnits(272), Math.Min(Width - pad * 2, Height - textHeight - pad * 2));
        if (diameter <= 0)
        {
            return;
        }

        var top = Math.Max(0, (Height - diameter - textHeight) / 2);
        var centerX = Width / 2f;
        var outerRadius = diameter / 2f;
        var centerY = top + outerRadius;
        var baseRadius = outerRadius * 0.69f;

        for (var i = 2; i >= 0; i--)
        {
            var radius = outerRadius * (0.82f + i * 0.09f);
            using var pen = new Pen(Theme.Alpha(accent, i == 0 ? 22 : 10), 1f);
            e.Graphics.DrawEllipse(pen, centerX - radius, centerY - radius, radius * 2, radius * 2);
        }

        if (_running)
        {
            var phase = Math.Clamp(_pulsePhase, 0f, 1f);
            var radius = baseRadius + phase * (outerRadius - baseRadius);
            using var pen = new Pen(Theme.Alpha(accent, (int)(70 * (1 - phase))), 1.6f);
            e.Graphics.DrawEllipse(pen, centerX - radius, centerY - radius, radius * 2, radius * 2);
        }

        var circle = new RectangleF(centerX - baseRadius, centerY - baseRadius, baseRadius * 2, baseRadius * 2);
        using (var brush = new SolidBrush(Theme.Alpha(accent, _running ? 24 : 16)))
        {
            e.Graphics.FillEllipse(brush, circle);
        }

        using (var pen = new Pen(Theme.Alpha(accent, _running ? 88 : 52), 1.3f))
        {
            e.Graphics.DrawEllipse(pen, circle);
        }

        const TextFormatFlags center = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
            TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
        var countBounds = new Rectangle(
            (int)(centerX - baseRadius * 0.84f), (int)(centerY - baseRadius * 0.60f),
            Math.Max(1, (int)(baseRadius * 1.68f)), Math.Max(1, (int)(baseRadius * 0.90f)));
        var countSize = TextRenderer.MeasureText(e.Graphics, _countText, Theme.Display, Size.Empty, center);
        var fontRatio = Math.Min(countBounds.Width / (float)Math.Max(1, countSize.Width),
            countBounds.Height / (float)Math.Max(1, countSize.Height));
        using var smaller = fontRatio < 1
            ? new Font(Theme.Display.FontFamily, Math.Max(6f, Theme.Display.Size * fontRatio),
                Theme.Display.Style, GraphicsUnit.Point)
            : null;
        TextRenderer.DrawText(e.Graphics, _countText, smaller ?? Theme.Display, countBounds, Theme.Text, center);

        var unitBounds = new Rectangle((int)circle.Left, (int)(centerY + baseRadius * 0.30f),
            Math.Max(1, (int)circle.Width), detailHeight);
        var unit = _doubleClick ? L.T("组双击", "pairs") : L.T("次点击", "clicks");
        TextRenderer.DrawText(e.Graphics, unit, Theme.Body, unitBounds, Theme.Muted, center);

        var textWidth = Width - 2 * pad;
        var statusY = top + diameter + gap;
        TextRenderer.DrawText(e.Graphics, _status, Theme.Heading,
            new Rectangle(pad, statusY, textWidth, statusHeight),
            _running ? Theme.Green : Theme.Text, center | TextFormatFlags.EndEllipsis);
        TextRenderer.DrawText(e.Graphics, _detail, Theme.BodySmall,
            new Rectangle(pad, statusY + statusHeight, textWidth, detailHeight),
            Theme.Muted, center | TextFormatFlags.EndEllipsis);

        var pillWidth = Math.Min(textWidth, LogicalToDeviceUnits(250));
        var positionRect = new Rectangle((Width - pillWidth) / 2,
            statusY + statusHeight + detailHeight + gap, pillWidth, positionHeight);
        Theme.FillRounded(e.Graphics, positionRect, LogicalToDeviceUnits(8), Theme.Alpha(Theme.SurfaceHover, 105));
        Theme.DrawRounded(e.Graphics, positionRect, LogicalToDeviceUnits(8), Theme.BorderSoft);
        TextRenderer.DrawText(e.Graphics, _position, Theme.BodySmall, positionRect, Theme.Muted,
            center | TextFormatFlags.EndEllipsis);
    }
}
