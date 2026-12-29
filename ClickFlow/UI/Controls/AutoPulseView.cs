using System.Drawing.Drawing2D;

namespace ClickFlow.UI.Controls;

/// <summary>Shows the effective plan and the completed number of clicks (or pairs).</summary>
internal sealed class AutoPulseView : Control
{
    private long _count;
    private int _limit;
    private bool _running;
    private string _unit = "";
    private string _interval = "";
    private string _position = "";
    private string _button = "";
    private string _status = "";
    private string _progress = "";
    private string _countText = "0";

    public AutoPulseView()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor | ControlStyles.ResizeRedraw, true);
        BackColor = Color.Transparent;
        TabStop = false;
        AccessibleRole = AccessibleRole.StaticText;
    }

    public void SetPlan(int limit, int intervalMs, string position, string button, bool pairs)
    {
        _limit = limit;
        _unit = pairs ? L.T("组双击", "pairs") : L.T("次点击", "clicks");
        _interval = $"{intervalMs:N0} ms";
        _position = position;
        _button = button + (pairs ? L.T(" · 双击", " · Double") : L.T(" · 单击", " · Single"));
        UpdateText();
    }

    public void SetProgress(long count, bool running)
    {
        if (_count == count && _running == running) return;
        _count = count;
        _running = running;
        UpdateText();
    }

    private void UpdateText()
    {
        _countText = _count.ToString("N0");
        _status = _running ? L.T("正在连点", "Clicking")
            : _count == 0 ? L.T("准备就绪", "Ready")
            : _count == _limit ? L.T("已完成", "Complete") : L.T("已停止", "Stopped");
        _progress = _limit > 0 ? L.T($"共 {_limit:N0} {_unit}", $"of {_limit:N0} {_unit}")
            : L.T($"{_unit} · 不限次数", $"{_unit} · unlimited");
        AccessibleName = $"{_status} · {_countText} {_progress} · {_button} · {_position} · {_interval}";
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Width <= 0 || Height <= 0) return;
        int D(int value) => LogicalToDeviceUnits(value);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var accent = _running ? Theme.Green : Theme.Blue;
        var compact = Height < D(300);
        var planHeight = D(compact ? 64 : 86);
        var available = Height - planHeight - D(12);
        var diameter = Math.Min(D(242), Math.Min(Width - D(80), available - D(16)));
        var center = Math.Max(0, available / 2);
        var radius = Math.Max(0, diameter / 2);
        var cx = Width / 2;
        var useRing = diameter >= D(178);

        if (useRing)
        {
            var ring = new Rectangle(cx - radius, center - radius, radius * 2, radius * 2);
            using var track = new Pen(Theme.Blend(Theme.Surface, accent, .16), D(7));
            using var progress = new Pen(accent, D(7)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawEllipse(track, ring);
            if (_limit > 0 && _count > 0)
                g.DrawArc(progress, ring, -90, (float)Math.Min(360d, _count * 360d / _limit));
            else if (_running)
                g.DrawArc(progress, ring, -90, 360);
        }

        var span = useRing ? diameter - D(30) : Width - D(8);
        var valueHeight = D(compact ? 40 : 58);
        var statusHeight = D(24);
        var valueSize = TextRenderer.MeasureText(g, _countText, Theme.Display, Size.Empty, TextFormatFlags.NoPadding);
        var scale = Math.Min(span / (float)Math.Max(1, valueSize.Width), valueHeight / (float)Math.Max(1, valueSize.Height));
        using var smaller = scale < 1 ? new Font(Theme.Display.FontFamily,
            Math.Max(6f, Theme.Display.Size * scale), Theme.Display.Style, GraphicsUnit.Point) : null;

        if (available >= D(92))
        {
            Draw(_status, Theme.BodyBold, accent, cx - span / 2, center - valueHeight / 2 - statusHeight, span, statusHeight);
            Draw(_countText, smaller ?? Theme.Display, Theme.Text, cx - span / 2, center - valueHeight / 2, span, valueHeight);
            Draw(_progress, Theme.BodySmall, Theme.Muted, cx - span / 2, center + valueHeight / 2, span, statusHeight);
        }
        else
        {
            Draw($"{_countText}  {_progress}", Theme.LabelBold, Theme.Text, 0, 0, Width, Math.Max(0, available));
        }

        var top = Height - planHeight;
        using var line = new Pen(Theme.Border);
        g.DrawLine(line, 0, top, Width, top);
        var col = Width / 3;
        Metric(0, L.T("点击方式", "Action"), _button);
        Metric(1, L.T("实际间隔", "Interval"), _interval);
        Metric(2, L.T("点击位置", "Position"), _position);

        void Metric(int index, string label, string value)
        {
            var x = index * col;
            if (index != 0) g.DrawLine(line, x, top + D(15), x, Height - D(15));
            Draw(label, Theme.BodySmall, Theme.Muted, x, top + planHeight / 2 - D(22), col, D(20));
            Draw(value, Width < D(485) ? Theme.BodySmall : Theme.BodyBold, Theme.Text, x,
                top + planHeight / 2, col, D(24));
        }

        void Draw(string value, Font font, Color color, int x, int y, int width, int height)
        {
            TextRenderer.DrawText(g, value, font, new Rectangle(x, y, width, height), color,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        }
    }
}
