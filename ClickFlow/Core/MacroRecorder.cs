using System.Diagnostics;
using System.Drawing;
using ClickFlow.UI;

namespace ClickFlow.Core;

internal sealed class MacroRecorder : IDisposable
{
    private readonly object _sync = new();
    private List<MacroEvent> _events = [];
    private readonly Stopwatch _clock = new();
    private readonly GlobalHookService _hooks = new();
    private readonly HotkeyChordState _chord = new();
    private readonly HashSet<int> _ignoredKeys = [];
    private volatile bool _recording;
    private bool _disposed;
    private bool _limitNotified;
    private long _lastMoveAt = -10000;
    private int _lastMoveX;
    private int _lastMoveY;

    public int MaxEvents { get; set; } = 200_000;

    public bool RecordMouseMoves { get; set; } = true;
    public HotkeyBinding[] ReservedHotkeys { get; set; } = [];

    public bool Interrupted => _recording && !_hooks.IsRunning;

    public long ElapsedMs => _clock.ElapsedMilliseconds;

    public int EventCount
    {
        get
        {
            lock (_sync)
            {
                return _events.Count;
            }
        }
    }

    public event Action? EventLimitReached;

    public bool Start(out string error)
    {
        error = string.Empty;
        if (_disposed)
        {
            error = L.T("录制器已经释放。", "The recorder has been disposed.");
            return false;
        }

        if (_recording)
        {
            return true;
        }

        lock (_sync)
        {
            _events.Clear();
        }

        _chord.Reset(readCurrent: true);
        _ignoredKeys.Clear();
        _limitNotified = false;
        _lastMoveAt = -10000;
        _lastMoveX = int.MinValue;
        _lastMoveY = int.MinValue;

        _hooks.Input -= OnInput;
        _hooks.Input += OnInput;
        if (!_hooks.Start(out var hookError))
        {
            _hooks.Input -= OnInput;
            error = hookError;
            return false;
        }

        _clock.Restart();
        _recording = true;
        return true;
    }

    public List<MacroEvent> Stop()
    {
        if (!_recording) return [];
        _recording = false;
        _clock.Stop();
        _hooks.Stop();
        _hooks.Input -= OnInput;
        lock (_sync)
        {
            // Transfer ownership to the pending document. Do not keep a second 200k-event list alive.
            var completed = _events;
            _events = [];
            return completed;
        }
    }

    internal static void TrimStopGesture(List<MacroEvent> events, Rectangle? stopButton, int stopKey)
    {
        // Only an actual UI activation can trim the corresponding final gesture.
        // A drag through the button area in another application remains untouched.
        if (events.Count == 0) return;
        if (stopKey != 0 && events[^1].Kind == MacroEventKind.KeyDown && events[^1].Data == stopKey)
        {
            events.RemoveAt(events.Count - 1);
            return;
        }
        if (stopButton is not { } bounds) return;
        var end = events.Count - 1;
        while (end >= 0 && events[end].Kind == MacroEventKind.Move) end--;
        if (end <= 0 || !Hit(events[end], MacroEventKind.Up)) return;
        var start = end - 1;
        while (start >= 0 && events[start].Kind == MacroEventKind.Move) start--;
        if (start >= 0 && Hit(events[start], MacroEventKind.Down))
            events.RemoveRange(start, events.Count - start);

        bool Hit(MacroEvent evt, MacroEventKind kind) =>
            evt.Kind == kind && evt.Button == MouseButtonKind.Left && bounds.Contains(evt.X, evt.Y);
    }

    private void OnInput(RawInputEvent input)
    {
        if (!_recording || _limitNotified) return;

        var isMouse = input.Kind is RawInputKind.MouseMove
            or RawInputKind.MouseDown or RawInputKind.MouseUp or RawInputKind.Wheel;

        if (!isMouse && IgnoreHotkey(input))
        {
            return;
        }

        var now = _clock.ElapsedMilliseconds;

        if (input.Kind == RawInputKind.MouseMove)
        {
            if (!RecordMouseMoves)
            {
                return;
            }

            if (_lastMoveX != int.MinValue)
            {
                var dx = Math.Abs((long)input.X - _lastMoveX);
                var dy = Math.Abs((long)input.Y - _lastMoveY);
                if (dx + dy == 0)
                {
                    return;
                }

                if (now - _lastMoveAt < 12 && dx + dy < 5)
                {
                    return;
                }
            }

            _lastMoveAt = now;
            _lastMoveX = input.X;
            _lastMoveY = input.Y;
        }
        else if (input.Kind is RawInputKind.MouseDown or RawInputKind.MouseUp)
        {
            _lastMoveAt = now;
            _lastMoveX = input.X;
            _lastMoveY = input.Y;
        }

        var evt = new MacroEvent
        {
            T = now,
            Kind = input.Kind switch
            {
                RawInputKind.MouseMove => MacroEventKind.Move,
                RawInputKind.MouseDown => MacroEventKind.Down,
                RawInputKind.MouseUp => MacroEventKind.Up,
                RawInputKind.Wheel => MacroEventKind.Wheel,
                RawInputKind.KeyDown => MacroEventKind.KeyDown,
                RawInputKind.KeyUp => MacroEventKind.KeyUp,
                _ => MacroEventKind.Move
            },
            X = input.X,
            Y = input.Y,
            Data = input.Data,
            Scan = input.Scan,
            Extended = input.Extended,
            Horizontal = input.Horizontal
        };

        var notifyLimit = false;
        lock (_sync)
        {
            if (!_recording) return;
            if (_events.Count < MaxEvents) _events.Add(evt);
            if (_events.Count >= MaxEvents && !_limitNotified)
            {
                _limitNotified = true;
                notifyLimit = true;
            }
        }

        if (notifyLimit)
        {
            EventLimitReached?.Invoke();
        }
    }

    private bool IgnoreHotkey(RawInputEvent input)
    {
        var key = input.VirtualKey;
        var down = input.Kind == RawInputKind.KeyDown;
        _chord.Update(key, down);
        if (_ignoredKeys.Contains(key))
        {
            if (!down) _ignoredKeys.Remove(key);
            return true;
        }
        if (!down || !ReservedHotkeys.Contains(new HotkeyBinding(key, _chord.Modifiers)))
        {
            return false;
        }

        _ignoredKeys.Add(key);
        lock (_sync)
        {
            // Only trim the unconsumed modifier presses just before the application shortcut.
            for (var index = _events.Count - 1; index >= 0; index--)
            {
                var evt = _events[index];
                if (evt.Kind != MacroEventKind.KeyDown ||
                    (HotkeyBinding.Modifier(evt.Data) & _chord.Modifiers) == HotkeyModifiers.None)
                {
                    break;
                }
                _ignoredKeys.Add(evt.Data);
                _events.RemoveAt(index);
            }
        }
        return true;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Stop();
        _hooks.Dispose();
    }
}
