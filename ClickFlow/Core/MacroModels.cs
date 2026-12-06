using System.Text.Json.Serialization;
using ClickFlow.UI;

namespace ClickFlow.Core;

public enum MacroEventKind
{
    Move,
    Down,
    Up,
    Wheel,
    KeyDown,
    KeyUp,
    WaitForWindow
}

public enum MouseButtonKind
{
    Left = 0,
    Right = 1,
    Middle = 2,
    X1 = 3,
    X2 = 4
}

public sealed class MacroEvent
{
    public long T { get; set; }
    public MacroEventKind Kind { get; set; }
    public int X { get; set; }
    public int Y { get; set; }
    public int Data { get; set; }
    public int Scan { get; set; }
    public bool Extended { get; set; }
    public bool Horizontal { get; set; }
    public WindowWait? Wait { get; set; }

    [JsonIgnore]
    public MouseButtonKind Button => (MouseButtonKind)Data;

    [JsonIgnore]
    public bool IsPointer => Kind is MacroEventKind.Move or MacroEventKind.Down or
        MacroEventKind.Up or MacroEventKind.Wheel;

    internal MacroEvent Copy() => (MacroEvent)MemberwiseClone();
}

public sealed class MacroDocument
{
    public const int CurrentVersion = 2;
    public int Version { get; set; } = 1;
    public string Name { get; set; } = L.T("未命名宏", "Untitled macro");
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public string AppVersion { get; set; } = "1.2.4";
    public int ScreenWidth { get; set; }
    public int ScreenHeight { get; set; }
    public DisplayArea[]? Displays { get; set; }
    public WindowBinding? RecordedWindow { get; set; }
    public WindowBinding? TargetWindow { get; set; }
    public bool Pinned { get; set; }
    public List<MacroEvent> Events { get; set; } = new();

    [JsonIgnore]
    public bool IsEmpty => Events.Count == 0;

    [JsonIgnore]
    public long DurationMs => Events.Count == 0 ? 0 : Events[^1].T;

    public MacroDocument Clone() => WithEvents(Events.Select(evt => evt.Copy()).ToList());

    internal MacroDocument WithEvents(List<MacroEvent> events)
    {
        return new MacroDocument
        {
            Version = Version,
            Name = Name,
            CreatedUtc = CreatedUtc,
            AppVersion = AppVersion,
            ScreenWidth = ScreenWidth,
            ScreenHeight = ScreenHeight,
            Displays = Displays?.ToArray(),
            RecordedWindow = RecordedWindow,
            TargetWindow = TargetWindow,
            Pinned = Pinned,
            Events = events
        };
    }
}

public readonly record struct DisplayArea(int X, int Y, int Width, int Height);

public sealed record WindowBinding(
    string ProcessName, string ClassName, string Title, int X, int Y, int Width, int Height, uint Dpi)
{
    internal bool IsValid => !string.IsNullOrWhiteSpace(ProcessName) && ProcessName.Length <= 260 &&
        !string.IsNullOrWhiteSpace(ClassName) && ClassName.Length <= 260 &&
        !string.IsNullOrWhiteSpace(Title) && Title.Length <= 512 &&
        Width > 0 && Height > 0 && Dpi > 0;
}

public sealed record WindowWait(string TitleContains, int TimeoutMs)
{
    internal bool IsValid => !string.IsNullOrWhiteSpace(TitleContains) && TitleContains.Length <= 512 &&
        TimeoutMs is >= 1000 and <= 120_000;
}

public sealed class PlaybackOptions
{
    public double Speed { get; set; } = 1.0;
    public int Loops { get; set; } = 1;
    public int StartDelayMs { get; set; }
    public bool RestoreCursor { get; set; } = true;
    public int LoopGapMs { get; set; } = 260;
}

public sealed record PlaybackProgress(
    int Loop,
    int Loops,
    int EventIndex,
    int EventCount,
    double Percent,
    long ElapsedMs);

public sealed class AutoClickOptions
{
    public bool UseCurrentPosition { get; set; } = true;
    public int X { get; set; }
    public int Y { get; set; }
    public MouseButtonKind Button { get; set; } = MouseButtonKind.Left;
    public int IntervalMs { get; set; } = 100;
    public int ClickCount { get; set; }
    public int JitterPx { get; set; }
    public bool DoubleClick { get; set; }
}

public sealed record AutoClickPreset(string Name, AutoClickOptions Options)
{
    internal bool IsValid => !string.IsNullOrWhiteSpace(Name) && Name.Length <= 80 && Options != null &&
        Options.Button is >= MouseButtonKind.Left and <= MouseButtonKind.Middle &&
        Options.IntervalMs is >= 10 and <= 60_000 && Options.ClickCount is >= 0 and <= 999_999 &&
        Options.JitterPx is >= 0 and <= 50;
}

public readonly record struct WindowPoint(int X, int Y);

public enum RawInputKind
{
    MouseMove,
    MouseDown,
    MouseUp,
    Wheel,
    KeyDown,
    KeyUp
}

public readonly record struct RawInputEvent(
    RawInputKind Kind,
    int X,
    int Y,
    int Data,
    int Scan,
    bool Extended,
    bool Horizontal,
    int VirtualKey);
