using System.Drawing.Drawing2D;

namespace ClickFlow.UI.Controls;

/// <summary>The primary action shares keyboard, mouse and accessibility behavior with other buttons.</summary>
internal sealed class RecordCard : FlatButton
{
    private float _phase;
    private string _hint = "";
    public bool IsRecording { get; private set; }

    public float PulsePhase
    {
        set
        {
            if (!IsRecording || _phase == value) return;
            _phase = value;
            Invalidate();
        }
    }

    public void SetAction(bool recording, bool retry, string hint)
    {
        IsRecording = recording;
        Icon = retry ? Glyph.Save : Glyph.Record;
        Text = recording ? L.T("停止录制", "Stop recording")
            : retry ? L.T("重试保存", "Retry save") : L.T("开始录制", "Start recording");
        _hint = AccessibleDescription = hint;
        Invalidate();
    }

    public RecordCard()
    {
        Font = Theme.LabelBold;
        Icon = Glyph.Record;
        AccentColor = Theme.Accent;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Width < 2 || Height < 2) return;
        int D(int value) => LogicalToDeviceUnits(value);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var accent = Enabled ? Theme.Accent : Theme.MutedDim;
        var fill = Theme.Blend(Theme.Surface, accent, Pressed ? .23 : Hovered ? .17 : .10);
        Theme.FillRounded(g, ClientRectangle, D(8), fill);
        Theme.DrawRounded(g, ClientRectangle, D(8), Focused && ShowFocusCues ? Theme.Text :
            Theme.Alpha(accent, IsRecording || Hovered ? 180 : 74), Focused && ShowFocusCues ? D(2) : 1);

        var center = D(30);
        var radius = D(16);
        if (IsRecording)
        {
            var r = radius + D(7) * _phase;
            using var ring = new Pen(Theme.Alpha(accent, (int)(180 * (1 - _phase))), D(2));
            g.DrawEllipse(ring, center - r, Height / 2f - r, 2 * r, 2 * r);
        }
        var button = new Rectangle(center - radius, Height / 2 - radius, radius * 2, radius * 2);
        using var brush = new SolidBrush(accent);
        g.FillEllipse(brush, button);
        var glyph = IsRecording ? Glyph.Stop : Icon == Glyph.Save ? Glyph.Save : Glyph.Record;
        Theme.DrawGlyph(g, glyph, Rectangle.Inflate(button, -D(4), -D(4)), Theme.Contrast(accent));

        const TextFormatFlags line = TextFormatFlags.SingleLine | TextFormatFlags.NoPadding |
            TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;
        var text = new Rectangle(D(58), Height / 2 - D(23), Math.Max(0, Width - D(70)), D(24));
        var keyWidth = TextRenderer.MeasureText(g, Hotkey, Theme.TinyMono, Size.Empty, line & ~TextFormatFlags.EndEllipsis).Width + D(14);
        if (!string.IsNullOrEmpty(Hotkey) && keyWidth + D(6) +
            TextRenderer.MeasureText(g, Text, Font, Size.Empty, line & ~TextFormatFlags.EndEllipsis).Width <= text.Width)
        {
            var key = new Rectangle(text.Right - keyWidth, text.Top + D(1), keyWidth, D(22));
            Theme.FillRounded(g, key, D(5), Theme.Surface);
            Theme.DrawRounded(g, key, D(5), Theme.Alpha(accent, 90));
            TextRenderer.DrawText(g, Hotkey, Theme.TinyMono, key, Theme.TextSoft, line | TextFormatFlags.HorizontalCenter);
            text.Width -= keyWidth + D(6);
        }
        TextRenderer.DrawText(g, Text, Font, text, Enabled ? Theme.Text : Theme.Muted, line);
        TextRenderer.DrawText(g, _hint, Theme.BodySmall,
            new Rectangle(text.X, text.Bottom + D(1), Math.Max(0, Width - D(70)), D(21)), Theme.Muted, line);
    }
}
