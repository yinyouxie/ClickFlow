using System.Drawing.Drawing2D;
using ClickFlow.UI.Controls;

namespace ClickFlow.UI;

internal enum Glyph
{
    None,
    Record,
    Play,
    Stop,
    Save,
    Open,
    Clear,
    Plus,
    Minus,
    Mouse,
    Keyboard,
    Drag,
    Scroll,
    Help,
    Warning,
    Crosshair,
    Check,
    Close,
    ChevronUp,
    ChevronDown,
    Palette,
    Settings,
    Import,
    Search,
    Edit,
    Pin,
    More,
    History,
    Sliders
}

internal sealed record ThemePalette(
    string Id,
    string Name,
    Color Bg,
    Color Surface,
    Color SurfaceRaised,
    Color SurfaceHover,
    Color Field,
    Color Border,
    Color BorderSoft,
    Color? GradientEnd = null,
    Color? GradientMiddle = null)
{
    public bool HasGradient => GradientEnd is { } end &&
        (end.ToArgb() != Bg.ToArgb() || GradientMiddle is { } middle && middle.ToArgb() != Bg.ToArgb());

    public bool IsLight =>
        (0.299 * Bg.R + 0.587 * Bg.G + 0.114 * Bg.B) / 255.0 > 0.58;
}

internal static class Theme
{
    public static Color Bg { get; private set; } = Hex("#0A0D12");
    public static Color Surface { get; private set; } = Hex("#12161D");
    public static Color SurfaceRaised { get; private set; } = Hex("#171C25");
    public static Color SurfaceHover { get; private set; } = Hex("#1D2430");
    public static Color Field { get; private set; } = Hex("#0E1218");
    public static Color Border { get; private set; } = Hex("#242C39");
    public static Color BorderSoft { get; private set; } = Hex("#1B222D");

    public static IReadOnlyList<ThemePalette> Presets { get; } = new[]
    {
        new ThemePalette("deep-space", "深空黑", Hex("#0A0D12"), Hex("#12161D"), Hex("#171C25"), Hex("#1D2430"), Hex("#0E1218"), Hex("#242C39"), Hex("#1B222D")),
        new ThemePalette("graphite", "石墨灰", Hex("#15171C"), Hex("#1C1F25"), Hex("#242830"), Hex("#2C313B"), Hex("#111318"), Hex("#343A45"), Hex("#252A33")),
        new ThemePalette("midnight", "午夜蓝", Hex("#0A1220"), Hex("#111C2E"), Hex("#18253A"), Hex("#1F2F49"), Hex("#080F1A"), Hex("#263A57"), Hex("#18283D")),
        new ThemePalette("forest", "墨绿", Hex("#08130F"), Hex("#0F1D17"), Hex("#162821"), Hex("#1D342A"), Hex("#06100C"), Hex("#244536"), Hex("#172C23")),
        new ThemePalette("wine", "酒红", Hex("#160C11"), Hex("#201219"), Hex("#2A1821"), Hex("#35202B"), Hex("#10080C"), Hex("#432A36"), Hex("#2C1B24")),
        new ThemePalette("amber", "暖褐", Hex("#141009"), Hex("#1E1810"), Hex("#292116"), Hex("#352A1C"), Hex("#0F0C07"), Hex("#453824"), Hex("#2B2216")),
        new ThemePalette("violet", "紫夜", Hex("#100D18"), Hex("#181324"), Hex("#211A30"), Hex("#2A223D"), Hex("#0B0912"), Hex("#382C4D"), Hex("#241C33")),
        new ThemePalette("ocean", "深海", Hex("#07151B"), Hex("#0D2028"), Hex("#142A34"), Hex("#1B3643"), Hex("#050F13"), Hex("#254251"), Hex("#142A33")),
        new ThemePalette("white", "纯白", Hex("#FFFFFF"), Hex("#FFFFFF"), Hex("#F7F8FA"), Hex("#EEF2F7"), Hex("#F7F9FC"), Hex("#D8DEE7"), Hex("#E7EBF0")),
        new ThemePalette("ivory", "暖白", Hex("#FAF7F2"), Hex("#FFFDFC"), Hex("#F5EFE7"), Hex("#EDE5DA"), Hex("#F7F2EA"), Hex("#DDD2C4"), Hex("#ECE4D9")),
        GradientPreset("fjord", "峡湾蓝", "#0A1A31", "#103760", "#0C414B"),
        GradientPreset("mulberry", "桑葚紫", "#18122E", "#351D4C", "#54203D"),
        GradientPreset("copper-dusk", "铜棕暮色", "#241318", "#452120", "#5A3923"),
        GradientPreset("pine", "松林绿", "#0B201B", "#193D29", "#354527"),
        GradientPreset("glacier", "冰川蓝", "#F0F8FF", "#DDEBFF", "#C6DDF7"),
        GradientPreset("peach", "蜜桃霞", "#FFF3E7", "#FFE0D1", "#F8CED8"),
        GradientPreset("wisteria", "紫藤雾", "#FAEEFF", "#EFE1FC", "#DCD9F9"),
        GradientPreset("sage", "鼠尾草绿", "#F5F6E6", "#E6EEDC", "#D2E7D0"),
        GradientPreset("honey", "蜂蜜奶油", "#FFFAE5", "#F8ECC9", "#EED9BA"),
        new ThemePalette("aurora", "极光渐变", Hex("#0B1020"), Hex("#121A2E"), Hex("#18223A"), Hex("#1F2C49"), Hex("#0A0F1B"), Hex("#2A3852"), Hex("#1B263C"), Hex("#24163F")),
        new ThemePalette("dawn", "晨曦渐变", Hex("#FFF5EF"), Hex("#FFFDFC"), Hex("#F7EFF5"), Hex("#EFE6F2"), Hex("#FFF8F3"), Hex("#E1D2D8"), Hex("#F0E6EB"), Hex("#E9F2FF")),
        new ThemePalette("mint", "薄荷渐变", Hex("#ECFBF5"), Hex("#F7FFFC"), Hex("#E3F5EF"), Hex("#D8EDEA"), Hex("#F2FCF8"), Hex("#C9E2DB"), Hex("#DDF0EA"), Hex("#E7F0FF"))
    };

    public static ThemePalette CurrentPalette { get; private set; } = Resolve("deep-space", 0);

    public static Color Text { get; private set; } = Hex("#F2F5FA");
    public static Color TextSoft { get; private set; } = Hex("#C5CDDB");
    public static Color Muted { get; private set; } = Hex("#A6B1C4");
    public static Color MutedDim { get; private set; } = Hex("#8896AB");
    public static Color Accent { get; private set; } = Hex("#FF7889");
    public static Color AccentSoft { get; private set; } = Hex("#FF9A8A");
    public static Color Green { get; private set; } = Hex("#46D9A0");
    public static Color Blue { get; private set; } = Hex("#8DB7FF");
    public static Color Amber { get; private set; } = Hex("#FFC857");
    public static Color Purple { get; private set; } = Hex("#B59BFF");
    public static Color Cyan { get; private set; } = Hex("#58D6E8");

    public static bool IsLight { get; private set; }
    public static bool HasGradient => CurrentPalette.HasGradient;

    private static Color _previousText = Text;
    private static Color _previousTextSoft = TextSoft;
    private static Color _previousMuted = Muted;
    private static Color _previousMutedDim = MutedDim;
    private static Color _previousAccent = Accent;
    private static Color _previousAccentSoft = AccentSoft;
    private static Color _previousGreen = Green;
    private static Color _previousBlue = Blue;
    private static Color _previousAmber = Amber;
    private static Color _previousPurple = Purple;
    private static Color _previousCyan = Cyan;

    public static Font Body { get; private set; } = new("Microsoft YaHei UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
    public static Font BodySmall { get; private set; } = new("Microsoft YaHei UI", 8.25F, FontStyle.Regular, GraphicsUnit.Point);
    public static Font BodyBold { get; private set; } = new("Microsoft YaHei UI", 9F, FontStyle.Bold, GraphicsUnit.Point);
    public static Font Label { get; private set; } = new("Microsoft YaHei UI", 10F, FontStyle.Regular, GraphicsUnit.Point);
    public static Font LabelBold { get; private set; } = new("Microsoft YaHei UI", 10F, FontStyle.Bold, GraphicsUnit.Point);
    public static Font Heading { get; private set; } = new("Microsoft YaHei UI", 12F, FontStyle.Bold, GraphicsUnit.Point);
    public static Font Hero { get; private set; } = new("Microsoft YaHei UI", 18F, FontStyle.Bold, GraphicsUnit.Point);
    public static Font Display { get; private set; } = new("Microsoft YaHei UI", 30F, FontStyle.Bold, GraphicsUnit.Point);
    public static Font TinyMono { get; private set; } = new("Consolas", 8.25F, FontStyle.Regular, GraphicsUnit.Point);
    public static Font Mono { get; private set; } = new("Consolas", 9F, FontStyle.Regular, GraphicsUnit.Point);

    public static void ApplyFontScale(float scale)
    {
        scale = Math.Clamp(scale, 0.9f, 1.1f);
        var family = L.IsEnglish ? "Segoe UI" : "Microsoft YaHei UI";
        Body = MakeFont(family, 10F * scale, FontStyle.Regular);
        BodySmall = MakeFont(family, 9F * scale, FontStyle.Regular);
        BodyBold = MakeFont(family, 10F * scale, FontStyle.Bold);
        Label = MakeFont(family, 10F * scale, FontStyle.Regular);
        LabelBold = MakeFont(family, 11F * scale, FontStyle.Bold);
        Heading = MakeFont(family, 14F * scale, FontStyle.Bold);
        Hero = MakeFont(family, 17F * scale, FontStyle.Bold);
        Display = MakeFont(family, 30F * scale, FontStyle.Bold);
        TinyMono = MakeFont("Consolas", 9F * scale, FontStyle.Regular);
        Mono = MakeFont("Consolas", 10F * scale, FontStyle.Regular);
    }

    private static Font MakeFont(string family, float size, FontStyle style)
    {
        try
        {
            return new Font(family, size, style, GraphicsUnit.Point);
        }
        catch
        {
            var fallbackFamily = SystemFonts.MessageBoxFont?.FontFamily ?? FontFamily.GenericSansSerif;
            return new Font(fallbackFamily, size, style, GraphicsUnit.Point);
        }
    }

    public static Color Hex(string hex) => ColorTranslator.FromHtml(hex);

    public static Color Alpha(Color color, int alpha) =>
        Color.FromArgb(Math.Clamp(alpha, 0, 255), color);

    public static Color Blend(Color a, Color b, double amount)
    {
        amount = Math.Clamp(amount, 0, 1);
        return Color.FromArgb(
            (int)(a.A + (b.A - a.A) * amount),
            (int)(a.R + (b.R - a.R) * amount),
            (int)(a.G + (b.G - a.G) * amount),
            (int)(a.B + (b.B - a.B) * amount));
    }

    public static ThemePalette Resolve(string? id, int customArgb)
    {
        if (string.Equals(id, "custom", StringComparison.OrdinalIgnoreCase) &&
            customArgb != 0)
        {
            return FromBackground(L.T("自定义背景", "Custom background"), Color.FromArgb(customArgb));
        }

        return Presets.FirstOrDefault(p =>
                   string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase))
               ?? Presets[0];
    }

    public static ThemePalette FromBackground(string name, Color background)
    {
        var bg = background;
        var light = Luminance(bg) > 0.58;
        Color surface;
        Color raised;
        Color hover;
        Color field;
        Color border;
        Color borderSoft;

        if (light)
        {
            surface = Blend(bg, Color.White, 0.7);
            raised = Blend(bg, Color.White, 0.45);
            hover = Blend(bg, Color.Black, 0.06);
            field = Blend(bg, Color.White, 0.8);
            border = Blend(bg, Color.Black, 0.2);
            borderSoft = Blend(bg, Color.Black, 0.11);
        }
        else
        {
            var guard = 0;
            while (Luminance(bg) > 0.42 && guard++ < 12)
            {
                bg = Blend(bg, Color.Black, 0.18);
            }

            surface = Blend(bg, Color.White, 0.055);
            raised = Blend(bg, Color.White, 0.095);
            hover = Blend(bg, Color.White, 0.145);
            field = Blend(bg, Color.Black, 0.34);
            border = Blend(bg, Color.White, 0.16);
            borderSoft = Blend(bg, Color.White, 0.09);
        }

        return new ThemePalette(
            "custom",
            name,
            bg,
            surface,
            raised,
            hover,
            field,
            border,
            borderSoft);
    }

    private static ThemePalette GradientPreset(string id, string name, string start, string middle, string end)
    {
        var first = Hex(start);
        var mid = Hex(middle);
        return FromBackground(name, Blend(first, mid, 0.42)) with
        {
            Id = id,
            Bg = first,
            GradientMiddle = mid,
            GradientEnd = Hex(end)
        };
    }

    public static void Apply(ThemePalette palette)
    {
        _previousText = Text;
        _previousTextSoft = TextSoft;
        _previousMuted = Muted;
        _previousMutedDim = MutedDim;
        _previousAccent = Accent;
        _previousAccentSoft = AccentSoft;
        _previousGreen = Green;
        _previousBlue = Blue;
        _previousAmber = Amber;
        _previousPurple = Purple;
        _previousCyan = Cyan;

        Bg = palette.Bg;
        Surface = palette.Surface;
        SurfaceRaised = palette.SurfaceRaised;
        SurfaceHover = palette.SurfaceHover;
        Field = palette.Field;
        Border = palette.Border;
        BorderSoft = palette.BorderSoft;
        IsLight = palette.IsLight;
        CurrentPalette = palette;

        if (IsLight)
        {
            Text = Hex("#18202D");
            TextSoft = Hex("#344054");
            Muted = Hex(HasGradient ? "#4A586B" : "#536175");
            MutedDim = Hex(HasGradient ? "#556277" : "#667384");
            Accent = Hex("#BF334A");
            AccentSoft = Hex("#B83240");
            Green = Hex("#087451");
            Blue = Hex("#2357C7");
            Amber = Hex("#A16207");
            Purple = Hex("#6D28D9");
            Cyan = Hex("#0E7490");
        }
        else
        {
            Text = Hex("#F2F5FA");
            TextSoft = Hex("#C5CDDB");
            Muted = Hex(HasGradient ? "#A9B2C4" : "#A6B1C4");
            MutedDim = Hex(HasGradient ? "#A6B1C4" : "#8896AB");
            Accent = Hex("#FF7889");
            AccentSoft = Hex("#FF9A8A");
            Green = Hex("#46D9A0");
            Blue = Hex("#8DB7FF");
            Amber = Hex("#FFC857");
            Purple = Hex("#B59BFF");
            Cyan = Hex("#58D6E8");
        }
    }

    // Compare the actual foreground choices using linearized sRGB.
    public static Color Contrast(Color color)
    {
        var dark = Hex("#0B1120");
        return ContrastRatio(color, dark) >= ContrastRatio(color, Color.White) ? dark : Color.White;
    }

    internal static double ContrastRatio(Color a, Color b)
    {
        static double Linear(byte channel)
        {
            var s = channel / 255.0;
            return s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }
        static double Relative(Color color) =>
            0.2126 * Linear(color.R) + 0.7152 * Linear(color.G) + 0.0722 * Linear(color.B);
        var first = Relative(a);
        var second = Relative(b);
        return (Math.Max(first, second) + 0.05) / (Math.Min(first, second) + 0.05);
    }

    public static Color MapForeground(Color color)
    {
        if (color == _previousText) return Text;
        if (color == _previousTextSoft) return TextSoft;
        if (color == _previousMuted) return Muted;
        if (color == _previousMutedDim) return MutedDim;
        if (color == _previousAccent) return Accent;
        if (color == _previousAccentSoft) return AccentSoft;
        if (color == _previousGreen) return Green;
        if (color == _previousBlue) return Blue;
        if (color == _previousAmber) return Amber;
        if (color == _previousPurple) return Purple;
        if (color == _previousCyan) return Cyan;
        return color;
    }

    public static Bitmap? CreateBackdrop(Size size)
    {
        if (!HasGradient || size.Width < 2 || size.Height < 2)
        {
            return null;
        }

        var bitmap = new Bitmap(size.Width, size.Height);
        using var graphics = Graphics.FromImage(bitmap);
        PaintBackdrop(graphics, new Rectangle(Point.Empty, size));
        return bitmap;
    }

    internal static void PaintBackdrop(Graphics graphics, Rectangle bounds)
    {
        using var brush = CreatePaletteBrush(CurrentPalette, bounds, 135f);
        graphics.FillRectangle(brush, bounds);
    }

    internal static Brush CreatePaletteBrush(ThemePalette palette, RectangleF bounds, float angle)
    {
        if (palette.GradientEnd is not { } end || !palette.HasGradient)
        {
            return new SolidBrush(palette.Bg);
        }

        var brush = new LinearGradientBrush(bounds, palette.Bg, end, angle);
        if (palette.GradientMiddle is { } middle)
        {
            brush.InterpolationColors = new ColorBlend
            {
                Colors = [palette.Bg, middle, end],
                Positions = [0f, 0.5f, 1f]
            };
        }
        return brush;
    }

    public static void RecolorControlTree(
        Control root,
        ThemePalette oldPalette,
        ThemePalette newPalette)
    {
        switch (root)
        {
            case RoundedPanel card:
                card.FillColor = MapColor(card.FillColor, oldPalette, newPalette);
                card.BorderColor = MapForeground(MapColor(card.BorderColor, oldPalette, newPalette));
                break;
            case FlatButton button:
                button.AccentColor = MapForeground(button.AccentColor);
                break;
            case SegmentedControl segmented:
                segmented.AccentColor = MapForeground(segmented.AccentColor);
                segmented.SelectedTextColor = MapForeground(segmented.SelectedTextColor);
                break;
            case ModernCheckBox checkBox:
                checkBox.AccentColor = MapForeground(checkBox.AccentColor);
                break;
        }

        if (root.BackColor.A != 0 && root.BackColor != Color.Transparent)
        {
            root.BackColor = MapColor(root.BackColor, oldPalette, newPalette);
        }

        if (root.ForeColor.A != 0)
        {
            root.ForeColor = MapForeground(root.ForeColor);
        }

        root.Invalidate();
        foreach (Control child in root.Controls)
        {
            RecolorControlTree(child, oldPalette, newPalette);
        }
    }

    private static Color MapColor(Color color, ThemePalette oldPalette, ThemePalette newPalette)
    {
        // White shares its canvas and surface color. Opaque descendants here are panels.
        if (color == oldPalette.Surface) return newPalette.Surface;
        if (color == oldPalette.Bg) return newPalette.Bg;
        if (color == oldPalette.SurfaceRaised) return newPalette.SurfaceRaised;
        if (color == oldPalette.SurfaceHover) return newPalette.SurfaceHover;
        if (color == oldPalette.Field) return newPalette.Field;
        if (color == oldPalette.Border) return newPalette.Border;
        if (color == oldPalette.BorderSoft) return newPalette.BorderSoft;
        return color;
    }

    public static double Luminance(Color color) =>
        (0.299 * color.R + 0.587 * color.G + 0.114 * color.B) / 255.0;

    public static GraphicsPath Rounded(RectangleF bounds, float radius)
    {
        var path = new GraphicsPath();
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            return path;
        }

        radius = Math.Max(0, Math.Min(radius, Math.Min(bounds.Width, bounds.Height) / 2f));
        if (radius < 0.5f)
        {
            path.AddRectangle(bounds);
            return path;
        }

        var d = radius * 2f;
        path.AddArc(bounds.Left, bounds.Top, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Top, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.Left, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static void FillRounded(Graphics g, RectangleF bounds, float radius, Color color)
    {
        using var path = Rounded(bounds, radius);
        using var brush = new SolidBrush(color);
        g.FillPath(brush, path);
    }

    public static void FillRounded(Graphics g, RectangleF bounds, float radius, Brush brush)
    {
        using var path = Rounded(bounds, radius);
        g.FillPath(brush, path);
    }

    public static void DrawRounded(
        Graphics g,
        RectangleF bounds,
        float radius,
        Color color,
        float width = 1f)
    {
        // Default GDI+ pixel centres sit on integer coordinates. The right and
        // bottom edges of ClientRectangle are exclusive, including at 1 px.
        var strokeBounds = RectangleF.Inflate(bounds, -width / 2f, -width / 2f);
        strokeBounds.Offset(-0.5f, -0.5f);
        using var path = Rounded(strokeBounds, radius);
        using var pen = new Pen(color, width);
        g.DrawPath(pen, path);
    }

    public static string FormatDuration(long ms)
    {
        if (ms < 0)
        {
            ms = 0;
        }

        var t = TimeSpan.FromMilliseconds(ms);
        if (t.TotalHours >= 1)
        {
            return $"{(int)t.TotalHours:00}:{t.Minutes:00}:{t.Seconds:00}";
        }

        return $"{t.Minutes:00}:{t.Seconds:00}.{t.Milliseconds / 10:00}";
    }

    public static string FormatClock(long ms)
    {
        var t = TimeSpan.FromMilliseconds(Math.Max(0, ms));
        return $"{(int)t.TotalHours:00}:{t.Minutes:00}:{t.Seconds:00}";
    }

    public static void DrawGlyph(Graphics g, Glyph glyph, RectangleF r, Color color, float stroke = 1.8f)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        stroke *= Math.Max(1f, g.DpiX / 96f);
        using var pen = new Pen(color, stroke)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round
        };
        using var brush = new SolidBrush(color);

        var cx = r.Left + r.Width / 2f;
        var cy = r.Top + r.Height / 2f;
        var s = Math.Min(r.Width, r.Height);

        switch (glyph)
        {
            case Glyph.Edit:
                g.DrawPolygon(pen, new PointF[] {
                    new(cx - s * .36f, cy + s * .36f), new(cx - s * .29f, cy + s * .14f),
                    new(cx + s * .20f, cy - s * .35f), new(cx + s * .35f, cy - s * .20f),
                    new(cx - s * .14f, cy + s * .29f)});
                g.DrawLine(pen, cx + s * .06f, cy + s * .36f, cx + s * .36f, cy + s * .36f);
                break;
            case Glyph.Pin:
                g.DrawPolygon(pen, new PointF[] {
                    new(cx - s * .24f, cy - s * .33f), new(cx + s * .24f, cy - s * .33f),
                    new(cx + s * .16f, cy - s * .24f), new(cx + s * .16f, cy),
                    new(cx + s * .29f, cy + s * .14f), new(cx - s * .29f, cy + s * .14f),
                    new(cx - s * .16f, cy), new(cx - s * .16f, cy - s * .24f)});
                g.DrawLine(pen, cx, cy + s * .14f, cx, cy + s * .37f);
                break;
            case Glyph.More:
                for (var i = -1; i <= 1; i++)
                    g.FillEllipse(brush, cx + i * s * .28f - s * .08f, cy - s * .08f, s * .16f, s * .16f);
                break;
            case Glyph.History:
                g.DrawArc(pen, cx - s * .34f, cy - s * .34f, s * .68f, s * .68f, 200, 300);
                g.DrawLines(pen, [new PointF(cx - s * .36f, cy - s * .29f),
                    new PointF(cx - s * .34f, cy - s * .08f), new PointF(cx - s * .15f, cy - s * .1f)]);
                g.DrawLines(pen, [new PointF(cx, cy - s * .17f), new PointF(cx, cy), new PointF(cx + s * .15f, cy + s * .09f)]);
                break;
            case Glyph.Sliders:
                for (var i = -1; i <= 1; i++)
                {
                    var y = cy + i * s * .26f;
                    var x = cx + (i == 0 ? .14f : -.14f) * s;
                    g.DrawLine(pen, cx - s * .36f, y, x - s * .08f, y);
                    g.DrawLine(pen, x + s * .08f, y, cx + s * .36f, y);
                    g.DrawEllipse(pen, x - s * .08f, y - s * .08f, s * .16f, s * .16f);
                }
                break;
            case Glyph.Record:
            {
                var d = s * 0.62f;
                g.FillEllipse(brush, cx - d / 2f, cy - d / 2f, d, d);
                break;
            }
            case Glyph.Play:
            {
                var path = new GraphicsPath();
                var d = s * 0.72f;
                path.AddPolygon(new[]
                {
                    new PointF(cx - d * 0.30f, cy - d * 0.52f),
                    new PointF(cx + d * 0.55f, cy),
                    new PointF(cx - d * 0.30f, cy + d * 0.52f)
                });
                g.FillPath(brush, path);
                path.Dispose();
                break;
            }
            case Glyph.Stop:
            {
                var d = s * 0.50f;
                FillRounded(g, new RectangleF(cx - d / 2f, cy - d / 2f, d, d), s * 0.12f, color);
                break;
            }
            case Glyph.Save:
            {
                var w = s * 0.68f;
                var h = s * 0.68f;
                var rect = new RectangleF(cx - w / 2f, cy - h / 2f, w, h);
                DrawRounded(g, rect, 2.5f, color, stroke);
                g.FillRectangle(brush, rect.Left + w * 0.18f, rect.Top, w * 0.45f, h * 0.30f);
                g.DrawRectangle(pen, rect.Left + w * 0.20f, rect.Top + h * 0.55f, w * 0.58f, h * 0.31f);
                break;
            }
            case Glyph.Open:
            {
                var w = s * 0.72f;
                var h = s * 0.54f;
                var rect = new RectangleF(cx - w / 2f, cy - h / 2f + s * 0.06f, w, h);
                DrawRounded(g, rect, 2.8f, color, stroke);
                g.DrawLine(pen, rect.Left + w * 0.08f, rect.Top + h * 0.30f,
                    rect.Left + w * 0.48f, rect.Top + h * 0.30f);
                g.DrawLine(pen, rect.Left + w * 0.48f, rect.Top + h * 0.30f,
                    rect.Left + w * 0.60f, rect.Top + h * 0.05f);
                break;
            }
            case Glyph.Import:
                g.DrawLine(pen, cx, cy - s * 0.35f, cx, cy + s * 0.08f);
                g.DrawLines(pen, [
                    new PointF(cx - s * 0.15f, cy - s * 0.07f),
                    new PointF(cx, cy + s * 0.08f),
                    new PointF(cx + s * 0.15f, cy - s * 0.07f)]);
                g.DrawLines(pen, [
                    new PointF(cx - s * 0.32f, cy + s * 0.10f),
                    new PointF(cx - s * 0.32f, cy + s * 0.33f),
                    new PointF(cx + s * 0.32f, cy + s * 0.33f),
                    new PointF(cx + s * 0.32f, cy + s * 0.10f)]);
                break;
            case Glyph.Search:
                g.DrawEllipse(pen, cx - s * 0.31f, cy - s * 0.31f, s * 0.47f, s * 0.47f);
                g.DrawLine(pen, cx + s * 0.10f, cy + s * 0.10f, cx + s * 0.33f, cy + s * 0.33f);
                break;
            case Glyph.Clear:
            {
                var w = s * 0.50f;
                var h = s * 0.62f;
                var rect = new RectangleF(cx - w / 2f, cy - h / 2f + s * 0.08f, w, h);
                DrawRounded(g, rect, 2.5f, color, stroke);
                g.DrawLine(pen, rect.Left - s * 0.10f, rect.Top - s * 0.04f,
                    rect.Right + s * 0.10f, rect.Top - s * 0.04f);
                g.DrawLine(pen, cx - s * 0.12f, rect.Top - s * 0.12f,
                    cx + s * 0.12f, rect.Top - s * 0.12f);
                g.DrawLine(pen, cx - s * 0.08f, rect.Top + h * 0.22f,
                    cx - s * 0.08f, rect.Bottom - h * 0.16f);
                g.DrawLine(pen, cx + s * 0.08f, rect.Top + h * 0.22f,
                    cx + s * 0.08f, rect.Bottom - h * 0.16f);
                break;
            }
            case Glyph.Plus:
                g.DrawLine(pen, cx - s * 0.30f, cy, cx + s * 0.30f, cy);
                g.DrawLine(pen, cx, cy - s * 0.30f, cx, cy + s * 0.30f);
                break;
            case Glyph.Minus:
                g.DrawLine(pen, cx - s * 0.30f, cy, cx + s * 0.30f, cy);
                break;
            case Glyph.Mouse:
            {
                var w = s * 0.48f;
                var h = s * 0.72f;
                var rect = new RectangleF(cx - w / 2f, cy - h / 2f, w, h);
                DrawRounded(g, rect, w / 2f, color, stroke);
                g.DrawLine(pen, cx, rect.Top + h * 0.10f, cx, rect.Top + h * 0.38f);
                break;
            }
            case Glyph.Keyboard:
            {
                var w = s * 0.78f;
                var h = s * 0.56f;
                var rect = new RectangleF(cx - w / 2f, cy - h / 2f, w, h);
                DrawRounded(g, rect, 3f, color, stroke);
                for (var i = 0; i < 3; i++)
                {
                    var x = rect.Left + w * (0.22f + i * 0.22f);
                    g.DrawLine(pen, x, rect.Top + h * 0.35f, x, rect.Top + h * 0.35f + 0.1f);
                }
                g.DrawLine(pen, rect.Left + w * 0.22f, rect.Bottom - h * 0.23f,
                    rect.Right - w * 0.22f, rect.Bottom - h * 0.23f);
                break;
            }
            case Glyph.Drag:
            {
                g.DrawLine(pen, r.Left + s * 0.20f, r.Bottom - s * 0.24f,
                    r.Right - s * 0.24f, r.Top + s * 0.22f);
                g.DrawLine(pen, r.Right - s * 0.24f, r.Top + s * 0.22f,
                    r.Right - s * 0.44f, r.Top + s * 0.22f);
                g.DrawLine(pen, r.Right - s * 0.24f, r.Top + s * 0.22f,
                    r.Right - s * 0.24f, r.Top + s * 0.42f);
                g.FillEllipse(brush, r.Left + s * 0.12f, r.Bottom - s * 0.32f, s * 0.16f, s * 0.16f);
                break;
            }
            case Glyph.Scroll:
            {
                var w = s * 0.44f;
                var h = s * 0.68f;
                var rect = new RectangleF(cx - w / 2f, cy - h / 2f, w, h);
                DrawRounded(g, rect, w / 2f, color, stroke);
                g.DrawLine(pen, cx - s * 0.07f, cy - s * 0.05f, cx, cy - s * 0.14f);
                g.DrawLine(pen, cx, cy - s * 0.14f, cx + s * 0.07f, cy - s * 0.05f);
                g.DrawLine(pen, cx - s * 0.07f, cy + s * 0.10f, cx, cy + s * 0.19f);
                g.DrawLine(pen, cx, cy + s * 0.19f, cx + s * 0.07f, cy + s * 0.10f);
                break;
            }
            case Glyph.Crosshair:
            {
                var d = s * 0.52f;
                g.DrawEllipse(pen, cx - d / 2f, cy - d / 2f, d, d);
                g.DrawLine(pen, cx - s * 0.40f, cy, cx - d / 2f - 1.5f, cy);
                g.DrawLine(pen, cx + d / 2f + 1.5f, cy, cx + s * 0.40f, cy);
                g.DrawLine(pen, cx, cy - s * 0.40f, cx, cy - d / 2f - 1.5f);
                g.DrawLine(pen, cx, cy + d / 2f + 1.5f, cx, cy + s * 0.40f);
                g.FillEllipse(brush, cx - 1.6f, cy - 1.6f, 3.2f, 3.2f);
                break;
            }
            case Glyph.Warning:
                g.DrawPolygon(pen, new PointF[] {
                    new(cx, cy - s * .43f), new(cx - s * .45f, cy + s * .37f),
                    new(cx + s * .45f, cy + s * .37f) });
                g.DrawLine(pen, cx, cy - s * .12f, cx, cy + s * .05f);
                g.FillEllipse(brush, cx - stroke / 2, cy + s * .2f - stroke / 2, stroke, stroke);
                break;
            case Glyph.Help:
                g.DrawEllipse(pen, cx - s * .38f, cy - s * .38f, s * .76f, s * .76f);
                g.DrawBezier(pen, cx - s * .10f, cy - s * .10f,
                    cx - s * .06f, cy - s * .27f, cx + s * .24f, cy - s * .13f, cx, cy + s * .03f);
                g.FillEllipse(brush, cx - stroke / 2, cy + s * .17f - stroke / 2, stroke, stroke);
                break;
            case Glyph.Check:
                g.DrawLine(pen, r.Left + s * 0.22f, cy, r.Left + s * 0.44f, cy + s * 0.20f);
                g.DrawLine(pen, r.Left + s * 0.44f, cy + s * 0.20f, r.Right - s * 0.18f, cy - s * 0.22f);
                break;
            case Glyph.Close:
                g.DrawLine(pen, cx - s * 0.20f, cy - s * 0.20f, cx + s * 0.20f, cy + s * 0.20f);
                g.DrawLine(pen, cx + s * 0.20f, cy - s * 0.20f, cx - s * 0.20f, cy + s * 0.20f);
                break;
            case Glyph.ChevronDown:
                g.DrawLine(pen, cx - s * 0.22f, cy - s * 0.08f, cx, cy + s * 0.14f);
                g.DrawLine(pen, cx, cy + s * 0.14f, cx + s * 0.22f, cy - s * 0.08f);
                break;
            case Glyph.ChevronUp:
                g.DrawLine(pen, cx - s * 0.22f, cy + s * 0.08f, cx, cy - s * 0.14f);
                g.DrawLine(pen, cx, cy - s * 0.14f, cx + s * 0.22f, cy + s * 0.08f);
                break;
            case Glyph.Palette:
            {
                var d = s * 0.62f;
                g.DrawEllipse(pen, cx - d / 2f, cy - d / 2f, d, d);
                using var dot = new SolidBrush(color);
                g.FillEllipse(dot, cx - d * 0.24f, cy - d * 0.18f, d * 0.16f, d * 0.16f);
                g.FillEllipse(dot, cx + d * 0.06f, cy - d * 0.28f, d * 0.14f, d * 0.14f);
                g.FillEllipse(dot, cx + d * 0.10f, cy + d * 0.08f, d * 0.15f, d * 0.15f);
                break;
            }
            case Glyph.Settings:
            {
                var outer = s * 0.26f;
                var inner = s * 0.08f;
                g.DrawEllipse(pen, cx - outer, cy - outer, outer * 2, outer * 2);
                g.DrawEllipse(pen, cx - inner, cy - inner, inner * 2, inner * 2);
                for (var i = 0; i < 8; i++)
                {
                    var angle = i * Math.PI / 4;
                    var r1 = outer + s * 0.02f;
                    var r2 = s * 0.40f;
                    g.DrawLine(
                        pen,
                        cx + (float)Math.Cos(angle) * r1,
                        cy + (float)Math.Sin(angle) * r1,
                        cx + (float)Math.Cos(angle) * r2,
                        cy + (float)Math.Sin(angle) * r2);
                }

                break;
            }
        }
    }
}
