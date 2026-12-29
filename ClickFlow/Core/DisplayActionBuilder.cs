using ClickFlow.UI;

namespace ClickFlow.Core;

public enum DisplayActionKind
{
    Click,
    Drag,
    Scroll,
    Key,
    Wait
}

public sealed record DisplayAction(
    long StartMs,
    long DurationMs,
    DisplayActionKind Kind,
    string Title,
    string Detail,
    int Count = 1,
    int X = 0,
    int Y = 0,
    bool Horizontal = false);

public sealed class MacroSummary
{
    public int ActionCount { get; init; }
    public int ClickCount { get; init; }
    public int DragCount { get; init; }
    public int KeyCount { get; init; }
    public int ScrollCount { get; init; }
    public long DurationMs { get; init; }

    public static MacroSummary FromEvents(IReadOnlyList<MacroEvent> events) =>
        DisplayActionBuilder.Summarize(events);
}

public sealed class DisplayBuildResult
{
    public List<DisplayAction> Actions { get; init; } = new();
    public MacroSummary Summary { get; init; } = new();
}

/// <summary>
/// Turns low-level down/up/move records into human-readable clicks, drags,
/// scroll gestures and key presses for the timeline.
/// </summary>
public static class DisplayActionBuilder
{
    public static DisplayBuildResult Build(
        IReadOnlyList<MacroEvent> events,
        bool includePending = true,
        bool sortActions = true) =>
        BuildCore(events, int.MaxValue, includePending, sortActions, CancellationToken.None);

    public static MacroSummary Summarize(IReadOnlyList<MacroEvent> events) =>
        BuildCore(events, 0, true, false, CancellationToken.None).Summary;

    public static DisplayBuildResult Preview(IReadOnlyList<MacroEvent> events, int count,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        return BuildCore(events, count, true, true, cancellationToken);
    }

    private static DisplayBuildResult BuildCore(IReadOnlyList<MacroEvent> events, int limit,
        bool includePending, bool sortActions, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var output = new Timeline(limit);
        var lastTime = events.Count == 0 ? 0 : events[^1].T;
        var mouse = new PendingMouse();
        var modifiersDown = new Dictionary<int, long>();
        var modifiersUsed = new HashSet<int>();
        var pendingKeys = new Dictionary<int, Slot?>();

        for (var i = 0; i < events.Count; i++)
        {
            if ((i & 255) == 0) cancellationToken.ThrowIfCancellationRequested();
            var evt = events[i];
            switch (evt.Kind)
            {
                case MacroEventKind.Move:
                    if (mouse.Active) mouse.Move(evt);
                    break;
                case MacroEventKind.Down:
                    if (mouse.Active) mouse.Complete(output, evt.T);
                    mouse.Begin(evt);
                    break;
                case MacroEventKind.Up:
                    if (mouse.Active && mouse.Button == evt.Button)
                    {
                        mouse.Move(evt, release: true);
                        mouse.Complete(output, evt.T);
                    }
                    else if (output.Begin(evt.T, DisplayActionKind.Click) is { } release)
                    {
                        var button = KeyNames.MouseName(evt.Button);
                        release.Value = new DisplayAction(evt.T, 0, DisplayActionKind.Click,
                            L.T($"{button}释放", $"{button} release"), Position(evt.X, evt.Y), 1, evt.X, evt.Y);
                    }
                    break;
                case MacroEventKind.Wheel:
                    output.Scroll(evt);
                    break;
                case MacroEventKind.KeyDown:
                {
                    var vk = evt.Data;
                    if (KeyNames.IsModifier(vk))
                    {
                        // Repeated key-down must not turn a used modifier back into a tap.
                        modifiersDown.TryAdd(vk, evt.T);
                        break;
                    }

                    if (pendingKeys.ContainsKey(vk)) break;
                    var slot = output.Begin(evt.T, DisplayActionKind.Key);
                    pendingKeys.Add(vk, slot);
                    foreach (var modifier in modifiersDown.Keys) modifiersUsed.Add(modifier);
                    if (slot != null)
                    {
                        slot.Value = new DisplayAction(evt.T, 0, DisplayActionKind.Key,
                            KeyTitle(vk, modifiersDown), KeyDetail(modifiersDown.Count != 0));
                    }
                    break;
                }
                case MacroEventKind.KeyUp:
                {
                    var vk = evt.Data;
                    if (KeyNames.IsModifier(vk))
                    {
                        var pressed = modifiersDown.Remove(vk, out var downAt);
                        if (!modifiersUsed.Remove(vk) && modifiersDown.Count == 0 &&
                            output.Begin(pressed ? downAt : evt.T, DisplayActionKind.Key) is { } tap)
                        {
                            tap.Value = new DisplayAction(pressed ? downAt : evt.T, 0, DisplayActionKind.Key,
                                KeyNames.GetName(vk), KeyDetail(false));
                        }
                    }
                    else if (pendingKeys.Remove(vk, out var pending) && pending != null)
                    {
                        var action = pending.Value;
                        var duration = Math.Max(0, evt.T - action.StartMs);
                        pending.Value = action with
                        {
                            DurationMs = duration,
                            Detail = $"{action.Detail} · {duration} ms"
                        };
                    }
                    break;
                }
                case MacroEventKind.WaitForWindow when evt.Wait is { } wait:
                    if (output.Begin(evt.T, DisplayActionKind.Wait) is { } step)
                    {
                        step.Value = new DisplayAction(evt.T, 0, DisplayActionKind.Wait, L.T("等待窗口", "Wait for window"),
                            $"{wait.TitleContains} · {wait.TimeoutMs / 1000}s");
                    }
                    break;
            }
        }

        if (includePending)
        {
            if (mouse.Active) mouse.Complete(output, lastTime);
            foreach (var pending in pendingKeys.Values)
            {
                if (pending == null) continue;
                pending.Value = pending.Value with
                {
                    DurationMs = Math.Max(0, lastTime - pending.Value.StartMs),
                    Detail = L.T("按键未松开 · 录制结束时仍按住", "Key still held when recording ended")
                };
            }
        }

        return output.Finish(lastTime, sortActions);
    }

    private static string KeyTitle(int vk, Dictionary<int, long> modifiers)
    {
        var key = KeyNames.GetName(vk);
        if (modifiers.Count == 0) return key;

        var flags = HotkeyModifiers.None;
        var win = false;
        foreach (var code in modifiers.Keys)
        {
            flags |= HotkeyBinding.Modifier(code);
            win |= code is KeyNames.VkLWin or KeyNames.VkRWin;
        }

        return ((flags & HotkeyModifiers.Control) != 0 ? "Ctrl + " : "") +
               ((flags & HotkeyModifiers.Shift) != 0 ? "Shift + " : "") +
               ((flags & HotkeyModifiers.Alt) != 0 ? "Alt + " : "") +
               (win ? "Win + " : "") + key;
    }

    private static string KeyDetail(bool combo) => combo ? L.T("组合键", "Shortcut") : L.T("键盘按键", "Key press");
    private static string Position(int x, int y) => L.T($"坐标 ({x}, {y})", $"Position ({x}, {y})");

    // A held key or wheel gesture can finish after other actions have been emitted.
    // Keep a reference to the slot, never an index that may move during insertion.
    private sealed class Slot((long Time, DisplayActionKind Kind, int Order) key)
    {
        public readonly (long Time, DisplayActionKind Kind, int Order) Key = key;
        public DisplayAction Value = null!;
    }

    private sealed class Timeline(int limit)
    {
        private readonly List<Slot> _slots = [];
        private readonly int[] _counts = new int[(int)DisplayActionKind.Wait + 1];
        private int _total;
        private MacroEvent? _lastWheel;
        private Slot? _wheelSlot;
        private int _notches;

        public Slot? Begin(long start, DisplayActionKind kind)
        {
            FinishWheel();
            _counts[(int)kind]++;
            var key = (start, kind, _total++);
            if (limit == 0) return null;

            // A drag is recognized on release, but belongs at its press time.
            // Keep the earliest N actions even across long drags and tied timestamps.
            var index = _slots.Count;
            if (limit != int.MaxValue)
            {
                while (index > 0 && _slots[index - 1].Key.CompareTo(key) > 0) index--;
                if (index == limit) return null;
                if (_slots.Count == limit) _slots.RemoveAt(limit - 1);
            }
            var slot = new Slot(key);
            _slots.Insert(index, slot);
            return slot;
        }

        public void Scroll(MacroEvent evt)
        {
            var merge = _lastWheel is { } prev && prev.Horizontal == evt.Horizontal &&
                (prev.Data > 0) == (evt.Data > 0) && evt.T - prev.T <= 220 &&
                Math.Abs((long)evt.X - prev.X) < 40 && Math.Abs((long)evt.Y - prev.Y) < 40;
            if (!merge) _wheelSlot = Begin(evt.T, DisplayActionKind.Scroll);
            _lastWheel = evt;
            _notches = (int)Math.Min(int.MaxValue, _notches + Math.Max(1, Math.Abs((long)evt.Data) / 120));
        }

        private void FinishWheel()
        {
            if (_lastWheel is not { } evt) return;
            _lastWheel = null;
            var notches = _notches;
            _notches = 0;
            if (_wheelSlot == null) return;

            var horizontal = evt.Horizontal;
            var detail = L.T($"{evt.X}, {evt.Y} · {(horizontal ? "横向" : "竖向")}",
                $"{evt.X}, {evt.Y} · {(horizontal ? "horizontal" : "vertical")}");
            var direction = evt.Data > 0
                ? L.T(horizontal ? "向右" : "向上", horizontal ? "right" : "up")
                : L.T(horizontal ? "向左" : "向下", horizontal ? "left" : "down");
            var start = _wheelSlot.Key.Time;
            _wheelSlot.Value = new DisplayAction(start, evt.T - start, DisplayActionKind.Scroll,
                L.T($"滚轮{direction}", $"Wheel {direction}"), detail, notches, evt.X, evt.Y, horizontal);
        }

        public DisplayBuildResult Finish(long lastTime, bool sortActions)
        {
            FinishWheel();
            if (sortActions && limit == int.MaxValue) _slots.Sort((a, b) => a.Key.CompareTo(b.Key));
            return new DisplayBuildResult
            {
                Actions = _slots.ConvertAll(slot => slot.Value),
                Summary = new MacroSummary
                {
                    ActionCount = _total,
                    ClickCount = _counts[(int)DisplayActionKind.Click],
                    DragCount = _counts[(int)DisplayActionKind.Drag],
                    KeyCount = _counts[(int)DisplayActionKind.Key],
                    ScrollCount = _counts[(int)DisplayActionKind.Scroll],
                    DurationMs = lastTime
                }
            };
        }
    }

    private sealed class PendingMouse
    {
        public bool Active { get; private set; }
        public MouseButtonKind Button { get; private set; }
        private long _start;
        private int _x, _y, _lastX, _lastY, _moves;
        private double _length;

        public void Begin(MacroEvent evt)
        {
            Active = true;
            Button = evt.Button;
            _start = evt.T;
            _x = _lastX = evt.X;
            _y = _lastY = evt.Y;
            _moves = 0;
            _length = 0;
        }

        public void Move(MacroEvent evt, bool release = false)
        {
            _length += Distance(_lastX, _lastY, evt.X, evt.Y);
            _lastX = evt.X;
            _lastY = evt.Y;
            if (!release) _moves++;
        }

        public void Complete(Timeline output, long end)
        {
            Active = false;
            var distance = Math.Max(_length, Distance(_x, _y, _lastX, _lastY));
            var drag = distance >= 5 || _moves > 2;
            var kind = drag ? DisplayActionKind.Drag : DisplayActionKind.Click;
            if (output.Begin(_start, kind) is not { } slot) return;

            var name = KeyNames.MouseName(Button);
            var title = drag ? L.T($"{name}拖动", $"{name} drag") :
                Button == MouseButtonKind.Left ? L.T("左键单击", "Left click") : KeyNames.MouseVerb(Button);
            var detail = drag ? $"({_x}, {_y}) → ({_lastX}, {_lastY}) · {Math.Round(distance)}px" : Position(_lastX, _lastY);
            slot.Value = new DisplayAction(_start, Math.Max(0, end - _start), kind, title, detail, 1, _lastX, _lastY);
        }

        private static double Distance(int x1, int y1, int x2, int y2)
        {
            var dx = (double)x2 - x1;
            var dy = (double)y2 - y1;
            return Math.Sqrt(dx * dx + dy * dy);
        }
    }
}
