using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using ClickFlow.Core;

// Exercise the production workers without installing a hook or generating desktop input.
internal static class InputSafety
{
    public static void Check()
    {
        CheckStopGesture();
        foreach (var heldKey in new[] { Keys.F2, Keys.ControlKey, Keys.ShiftKey, Keys.Menu, Keys.LWin, Keys.XButton2 })
        {
            Require(InputGuard.HasHeldTrigger((int)Keys.F2, key => key == (int)heldKey ? short.MinValue : (short)0),
                $"A held trigger, modifier or mouse button must delay input ({heldKey}).");
        }
        Require(!InputGuard.HasHeldTrigger(0, key => key == (int)Keys.A ? short.MinValue : (short)1),
            "Ignore unrelated keys and the GetAsyncKeyState recently-pressed bit.");
        CancelWithHeldInputs();
        CancelBeforeButtonDown();
        CheckFailedInjection();
        CheckClicking();
        Console.WriteLine("Input safety: cancellation, cleanup, failed injection, cursor errors and click limits passed (simulated input).");
    }

    private static void CheckStopGesture()
    {
        List<MacroEvent> events =
        [
            new() { Kind = MacroEventKind.KeyDown, Data = 'A' },
            new() { Kind = MacroEventKind.Down, X = 20, Y = 12 },
            new() { Kind = MacroEventKind.Move, X = 22, Y = 14 },
            new() { Kind = MacroEventKind.Up, X = 22, Y = 14 }
        ];
        MacroRecorder.TrimStopGesture(events, null, 0);
        MacroRecorder.TrimStopGesture(events, new Rectangle(21, 10, 10, 10), 0);
        Require(events.Count == 4, "Do not trim ordinary gestures or drags ending on top of Stop.");
        MacroRecorder.TrimStopGesture(events, new Rectangle(10, 10, 30, 30), 0);
        Require(events is [{ Data: 'A' }], "The UI stop gesture must not replay as a click.");
        events.Add(new() { Kind = MacroEventKind.KeyDown, Data = 0x1B });
        MacroRecorder.TrimStopGesture(events, null, 0x1B);
        Require(events.Count == 1, "The local Escape stop must not be recorded as a held key.");
    }

    private static void CancelWithHeldInputs()
    {
        using var stop = new CancellationTokenSource();
        using var held = new ManualResetEventSlim();
        var sink = new Probe { OnEvent = e => { if (e == "Left+") held.Set(); } };
        var player = new MouseKeyboardPlayer(sink);
        var doc = new MacroDocument
        {
            Events =
            [
                new() { Kind = MacroEventKind.KeyDown, Data = 'A', Scan = 30 },
                new() { Kind = MacroEventKind.Down, X = 50, Y = 60 },
                new() { Kind = MacroEventKind.Wheel, Data = 120, T = 60_000 }
            ]
        };
        var task = player.PlayAsync(doc, new PlaybackOptions(), null, stop.Token);
        Require(held.Wait(5000) && player.IsPlaying, "Playback must reach the held button.");
        Expect<InvalidOperationException>(() => player.PlayAsync(doc, new(), null, default).GetAwaiter().GetResult());
        Require(player.IsPointerDown, "The running player must keep exclusive ownership of held inputs.");
        var clock = Stopwatch.StartNew();
        stop.Cancel();
        Expect<OperationCanceledException>(() => task.WaitAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult());
        Require(!player.IsPlaying && !player.IsPointerDown &&
            sink.Events is ["65/30+", "move 50,60", "Left+", "Left-", "65/30-", "move 7,8"],
            "Cancellation must release every held input, skip the next event and restore the cursor.");
        Console.WriteLine($"Cancelled a 60 s playback wait and released inputs in {clock.ElapsedMilliseconds} ms.");
    }

    private static void CancelBeforeButtonDown()
    {
        using var stop = new CancellationTokenSource();
        var sink = new Probe { OnEvent = _ => stop.Cancel() };
        var player = new MouseKeyboardPlayer(sink);
        var doc = new MacroDocument { Events = [new() { Kind = MacroEventKind.Down, X = 40, Y = 50 }] };
        Expect<OperationCanceledException>(() => player.PlayAsync(doc,
            new() { RestoreCursor = false }, null, stop.Token).GetAwaiter().GetResult());
        Require(sink.Events is ["move 40,50"], "Stopping between move and down must not start a click.");
    }

    private static void CheckFailedInjection()
    {
        var sink = new Probe { FailOn = "66/0+" };
        var player = new MouseKeyboardPlayer(sink);
        var doc = new MacroDocument
        {
            Events =
            [
                new() { Kind = MacroEventKind.KeyDown, Data = 'A' },
                new() { Kind = MacroEventKind.KeyDown, Data = 'B' }
            ]
        };
        var failure = Expect<InvalidOperationException>(() => player.PlayAsync(doc,
            new() { RestoreCursor = false }, null, default).GetAwaiter().GetResult());
        Require(failure.InnerException is Win32Exception && !player.IsPlaying &&
            sink.Events is ["65/0+", "66/0+", "65/0-"], "Only successfully pressed keys need release.");
        sink.Events.Clear();
        sink.FailOn = null;
        sink.FailOnceOn = "65/0-";
        player.PlayAsync(doc, new() { RestoreCursor = false }, null, default).GetAwaiter().GetResult();
        Require(sink.Events is ["65/0+", "66/0+", "65/0-", "65/0-", "66/0-"],
            "Only a failed release may be retried, never a key-down or an already successful release.");
        sink.Events.Clear();
        sink.FailOn = "65/0-";
        Expect<InvalidOperationException>(() => player.PlayAsync(doc, new(), null, default).GetAwaiter().GetResult());
        Require(!player.IsPlaying && sink.Events.Contains("66/0-") && sink.Events[^1] == "move 7,8",
            "A failed release must not prevent later releases or cursor restoration.");

        sink.Events.Clear();
        sink.FailOn = null;
        sink.CursorError = true;
        Expect<Win32Exception>(() => player.PlayAsync(doc, new(), null, default).GetAwaiter().GetResult());
        Require(!player.IsPlaying && sink.Events.Count == 0, "A failed cursor query must never inject a (0,0) move.");
        player.PlayAsync(doc, new() { RestoreCursor = false }, null, default).GetAwaiter().GetResult();
        Require(!player.IsPlaying && sink.Events.Count == 4, "Keyboard-only playback needs no cursor if restoration is off.");
    }

    private static void CheckClicking()
    {
        using var stop = new CancellationTokenSource();
        using var first = new ManualResetEventSlim();
        var sink = new Probe { OnEvent = e => { if (e == "Left-") first.Set(); } };
        var clicker = new AutoClicker(sink);
        var task = clicker.RunAsync(new() { IntervalMs = 60_000 }, null, stop.Token);
        Require(first.Wait(5000), "The first click must run immediately.");
        stop.Cancel();
        Expect<OperationCanceledException>(() => task.WaitAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult());
        Require(!clicker.IsRunning && clicker.Count == 1 && sink.Events is ["Left+", "Left-"],
            "An indefinite click plan must stop within the current interval.");

        sink.Events.Clear();
        var plan = new AutoClickOptions { UseCurrentPosition = false, X = -1, ClickCount = 1, JitterPx = 10 };
        Expect<InvalidOperationException>(() => clicker.RunAsync(plan, null, default).GetAwaiter().GetResult());
        Require(!clicker.IsRunning && sink.Events.Count == 0, "Never clamp off-screen clicks onto a neighboring screen.");
        plan.X = 12;
        plan.Y = 16;
        plan.JitterPx = 0;
        plan.DoubleClick = true;
        clicker.RunAsync(plan, null, default).GetAwaiter().GetResult();
        Require(sink.Events is ["move 12,16", "Left+", "Left-", "Left+", "Left-"] && clicker.Count == 1,
            "A double click is one group at the same position.");

        sink.Events.Clear();
        using var pairStop = new CancellationTokenSource();
        sink.OnEvent = e => { if (e == "Left-") pairStop.Cancel(); };
        Expect<OperationCanceledException>(() => clicker.RunAsync(plan, null, pairStop.Token).GetAwaiter().GetResult());
        Require(!clicker.IsRunning && clicker.Count == 0 && sink.Events is ["move 12,16", "Left+", "Left-"],
            "Cancelling after the first click must prevent the rest of the pair.");

        sink.OnEvent = null;
        sink.Events.Clear();
        sink.FailOn = "Left-";
        Expect<Win32Exception>(() => clicker.RunAsync(plan, null, default).GetAwaiter().GetResult());
        Require(!clicker.IsRunning && sink.Events is ["move 12,16", "Left+", "Left-", "Left-"],
            "If button-up fails, retry the release on exit and reset running state.");
    }

    private static T Expect<T>(Action run) where T : Exception
    {
        try { run(); }
        catch (T ex) { return ex; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}.");
    }

    private static void Require(bool value, string description)
    {
        if (!value) throw new InvalidOperationException(description);
    }

    private sealed class Probe : IInputSink
    {
        private Point _cursor = new(7, 8);
        public bool CursorError { get; set; }
        public Action<string>? OnEvent { get; set; }
        public string? FailOn { get; set; }
        public string? FailOnceOn { get; set; }
        public List<string> Events { get; } = [];

        public Point GetCursorPosition() => CursorError ? throw new Win32Exception(5) : _cursor;
        public bool IsOnScreen(Point point) => point is { X: >= 0 and < 100, Y: >= 0 and < 100 };

        public void MoveTo(int x, int y)
        {
            _cursor = new Point(x, y);
            Require(IsOnScreen(_cursor), "A move must stay on the test screen.");
            Add($"move {x},{y}");
        }

        public void MouseButton(MouseButtonKind button, bool down) => Add($"{button}{(down ? "+" : "-")}");
        public void Wheel(int delta, bool horizontal) => Add("wheel");
        public void Key(int virtualKey, int scanCode, bool extended, bool down) =>
            Add($"{virtualKey}/{scanCode}{(down ? "+" : "-")}");

        private void Add(string action)
        {
            Events.Add(action);
            if (action == FailOnceOn)
            {
                FailOnceOn = null;
                throw new Win32Exception(5);
            }
            if (action == FailOn) throw new Win32Exception(5);
            OnEvent?.Invoke(action);
        }
    }
}
