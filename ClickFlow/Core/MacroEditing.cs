using ClickFlow.UI;

namespace ClickFlow.Core;

internal readonly record struct MacroStep(int First, int Last)
{
    public int Count => Last - First + 1;
}

internal sealed class MacroEditing(MacroDocument document)
{
    public MacroDocument Document { get; } = document;
    private readonly List<MacroEvent> _events = document.Events;

    public List<MacroStep> GetSteps()
    {
        // Keep chords, drags, and overlapping button/key holds together.
        var steps = new List<MacroStep>();
        var heldKeys = new HashSet<int>();
        var heldButtons = new HashSet<int>();
        var start = 0;
        for (var index = 0; index < _events.Count; index++)
        {
            var evt = _events[index];
            switch (evt.Kind)
            {
                case MacroEventKind.Down: heldButtons.Add(evt.Data); break;
                case MacroEventKind.Up: heldButtons.Remove(evt.Data); break;
                case MacroEventKind.KeyDown: heldKeys.Add(evt.Data); break;
                case MacroEventKind.KeyUp: heldKeys.Remove(evt.Data); break;
            }

            if (index + 1 < _events.Count &&
                (heldKeys.Count > 0 || heldButtons.Count > 0 ||
                 (evt.Kind == MacroEventKind.Move && _events[index + 1].Kind == MacroEventKind.Move)))
            {
                continue;
            }

            steps.Add(new MacroStep(start, index));
            start = index + 1;
        }

        return steps;
    }

    public (string Title, string Detail) Describe(MacroStep step)
    {
        var first = _events[step.First];
        var last = _events[step.Last];
        if (first.Wait is { } wait)
        {
            return (L.T("等待窗口", "Wait for window"), $"{wait.TitleContains} · {wait.TimeoutMs / 1000}s");
        }

        if (first.Kind == MacroEventKind.Move)
        {
            return (L.T("移动鼠标", "Move pointer"), $"({last.X}, {last.Y})");
        }

        if (first.Kind == MacroEventKind.Wheel)
        {
            return (L.T("滚轮", "Scroll"), $"({first.X}, {first.Y}) · {first.Data}");
        }

        if (first.Kind is MacroEventKind.Down or MacroEventKind.Up)
        {
            var pointerEnd = LastPointer(step) ?? first;
            var moved = false;
            for (var index = step.First + 1; index <= step.Last && !moved; index++)
            {
                var evt = _events[index];
                moved = evt.IsPointer && (Math.Abs((long)evt.X - first.X) >= 5 || Math.Abs((long)evt.Y - first.Y) >= 5);
            }
            var verb = moved ? L.T("拖动", "Drag") : L.T("点击", "Click");
            var detail = moved ? $"({first.X}, {first.Y}) → ({pointerEnd.X}, {pointerEnd.Y})" : $"({first.X}, {first.Y})";
            return ($"{KeyNames.MouseName(first.Button)} · {verb}", detail);
        }

        var keys = new List<string>(4);
        for (var index = step.First; index <= step.Last && keys.Count < 6; index++)
        {
            var evt = _events[index];
            if (evt.Kind == MacroEventKind.KeyDown || index == step.First)
            {
                var key = KeyNames.GetName(evt.Data);
                if (!keys.Contains(key))
                {
                    keys.Add(key);
                }
            }
        }

        return (L.T("按键", "Keys"), string.Join(" + ", keys));
    }

    private MacroEvent? LastPointer(MacroStep step)
    {
        for (var index = step.Last; index >= step.First; index--)
        {
            if (_events[index].IsPointer)
            {
                return _events[index];
            }
        }
        return null;
    }

    public long DelayBefore(MacroStep step) =>
        _events[step.First].T - (step.First == 0 ? 0 : _events[step.First - 1].T);

    public Point? Position(MacroStep step)
    {
        for (var index = step.First; index <= step.Last; index++)
        {
            var evt = _events[index];
            if (evt.IsPointer)
            {
                return new Point(evt.X, evt.Y);
            }
        }

        return null;
    }

    public void Edit(MacroStep step, long delay, Point? position)
    {
        var difference = delay - DelayBefore(step);
        if (delay < 0 || delay > MacroStore.MaxTimestamp ||
            Document.DurationMs + difference > MacroStore.MaxTimestamp)
        {
            throw new ArgumentOutOfRangeException(nameof(delay), L.T("等待时间超出允许范围。", "The delay is out of range."));
        }

        if (position is { } replacement && Position(step) is { } original)
        {
            var dx = (long)replacement.X - original.X;
            var dy = (long)replacement.Y - original.Y;
            for (var index = step.First; index <= step.Last; index++)
            {
                var evt = _events[index];
                if (evt.IsPointer && (evt.X + dx is < int.MinValue or > int.MaxValue ||
                                     evt.Y + dy is < int.MinValue or > int.MaxValue))
                {
                    throw new ArgumentOutOfRangeException(nameof(position),
                        L.T("修改后有坐标超出允许范围。", "An adjusted coordinate is out of range."));
                }
            }

            for (var index = step.First; index <= step.Last; index++)
            {
                var evt = _events[index];
                if (evt.IsPointer)
                {
                    evt.X = (int)(evt.X + dx);
                    evt.Y = (int)(evt.Y + dy);
                }
            }
        }

        ShiftFrom(step.First, difference);
    }

    public void Remove(MacroStep range)
    {
        var duration = _events[range.Last].T - (range.First == 0 ? 0 : _events[range.First - 1].T);
        _events.RemoveRange(range.First, range.Count);
        ShiftFrom(range.First, -duration);
    }

    public void InsertWait(int index, WindowWait wait)
    {
        var timestamp = index == 0 ? 0 : _events[index - 1].T;
        _events.Insert(index, new MacroEvent { Kind = MacroEventKind.WaitForWindow, T = timestamp, Wait = wait });
        Document.Version = MacroDocument.CurrentVersion;
    }

    public void SetWait(MacroStep step, WindowWait wait)
    {
        _events[step.First].Wait = wait;
    }

    public MacroDocument Trial(MacroStep range)
    {
        var events = _events.GetRange(range.First, range.Count).Select(evt => evt.Copy()).ToList();
        var startTime = events[0].T;
        foreach (var evt in events)
        {
            evt.T -= startTime;
        }

        var previousWait = _events.FindLastIndex(range.First, range.First + 1,
            evt => evt.Kind == MacroEventKind.WaitForWindow);
        if (previousWait >= 0 && previousWait < range.First)
        {
            var wait = _events[previousWait].Copy();
            wait.T = 0;
            events.Insert(0, wait);
        }
        return Document.WithEvents(events);
    }

    private void ShiftFrom(int index, long difference)
    {
        if (difference == 0)
        {
            return;
        }

        for (; index < _events.Count; index++)
        {
            _events[index].T += difference;
        }
    }
}
