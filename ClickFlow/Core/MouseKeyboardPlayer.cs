using System.ComponentModel;
using System.Drawing;
using ClickFlow.UI;

namespace ClickFlow.Core;

internal sealed class MouseKeyboardPlayer(IInputSink? input = null)
{
    private readonly IInputSink _input = input ?? InputInjector.Instance;
    // Only the playback thread mutates held inputs. The hook reads _pointerDown.
    private readonly Dictionary<int, HeldKey> _heldKeys = new();
    private readonly HashSet<MouseButtonKind> _heldButtons = new();
    private int _playing;
    private volatile bool _pointerDown;

    public bool IsPlaying => Volatile.Read(ref _playing) != 0;

    public bool IsPointerDown => _pointerDown;

    public Task PlayAsync(
        MacroDocument document,
        PlaybackOptions options,
        IProgress<PlaybackProgress>? progress,
        CancellationToken cancellationToken,
        nint initialWindow = 0)
    {
        return Task.Factory.StartNew(
            () => PlayCore(document, options, progress, cancellationToken, initialWindow),
            cancellationToken,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default);
    }

    private void PlayCore(
        MacroDocument document,
        PlaybackOptions options,
        IProgress<PlaybackProgress>? progress,
        CancellationToken cancellationToken,
        nint initialWindow)
    {
        if (document.Events.Count == 0)
        {
            return;
        }

        if (Interlocked.Exchange(ref _playing, 1) != 0)
            throw new InvalidOperationException(L.T("回放正在运行。", "Playback is already running."));
        var speed = Math.Clamp(options.Speed, 0.1, 10.0);
        var loops = Math.Clamp(options.Loops, 1, 9999);
        Point? original = null;
        var eventCount = document.Events.Count;

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (options.RestoreCursor) original = _input.GetCursorPosition();
            using var clock = new OperationTiming();
            var binding = document.TargetWindow;
            for (var loop = 1; loop <= loops; loop++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                nint targetWindow = 0;
                if (binding != null && document.Events[0].Kind != MacroEventKind.WaitForWindow)
                {
                    targetWindow = loop == 1 && initialWindow != 0 ? initialWindow : WindowPlayback.Resolve(binding, cancellationToken);
                }
                clock.Restart();
                var lastReport = -1000L;
                var waitedMs = 0L;
                nint awaitedWindow = 0;
                var useRelative = targetWindow != 0;

                for (var i = 0; i < eventCount; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var evt = document.Events[i];
                    var target = (long)Math.Round(evt.T / speed) + waitedMs;
                    clock.WaitUntil(target, cancellationToken);
                    cancellationToken.ThrowIfCancellationRequested();
                    try
                    {
                        if (evt.Kind == MacroEventKind.WaitForWindow)
                        {
                            if (_heldButtons.Count != 0 || _heldKeys.Count != 0)
                            {
                                throw new InvalidOperationException(L.T(
                                    "等待窗口前需要松开鼠标和键盘。", "Release the mouse and keys before waiting for a window."));
                            }
                            var started = clock.ElapsedMilliseconds;
                            awaitedWindow = WindowPlayback.WaitForForeground(evt.Wait!, cancellationToken);
                            useRelative = binding != null && WindowPlayback.Identifies(awaitedWindow, binding);
                            if (useRelative)
                            {
                                targetWindow = awaitedWindow;
                            }
                            waitedMs += clock.ElapsedMilliseconds - started;
                        }
                        else
                        {
                            if (awaitedWindow != 0 && NativeMethods.GetForegroundWindow() != awaitedWindow)
                            {
                                throw new InvalidOperationException(L.T("等待到的窗口已失去焦点。", "The awaited window lost focus."));
                            }
                            var point = useRelative
                                ? WindowPlayback.ValidateEvent(targetWindow, binding!, evt)
                                : awaitedWindow != 0 ? WindowPlayback.ValidateForegroundPoint(awaitedWindow, evt) : null;
                            cancellationToken.ThrowIfCancellationRequested();
                            Inject(evt, point, cancellationToken);
                        }
                    }
                    catch (Exception ex) when (ex is InvalidOperationException or TimeoutException or OverflowException or Win32Exception)
                    {
                        // Release before constructing step diagnostics, even for a very large recording.
                        ReleaseHeld();
                        var step = new MacroEditing(document).GetSteps().FindIndex(item => item.Last >= i) + 1;
                        throw new InvalidOperationException(L.T(
                            $"回放停在第 {step} 步。{ex.Message}",
                            $"Playback stopped at step {step}. {ex.Message}"), ex);
                    }

                    var now = clock.ElapsedMilliseconds;
                    if (progress != null && i != eventCount - 1 && now - lastReport >= 90)
                    {
                        lastReport = now;
                        var fraction = (loop - 1 + (i + 1.0) / eventCount) / loops;
                        progress.Report(new PlaybackProgress(
                            loop,
                            loops,
                            i + 1,
                            eventCount,
                            Math.Clamp(fraction * 100.0, 0, 100),
                            document.DurationMs));
                    }
                }

                ReleaseHeld();
                progress?.Report(new PlaybackProgress(
                    loop,
                    loops,
                    eventCount,
                    eventCount,
                    loop / (double)loops * 100.0,
                    document.DurationMs));

                if (loop < loops)
                {
                    clock.WaitUntil(clock.ElapsedMilliseconds + options.LoopGapMs, cancellationToken);
                }
            }
        }
        finally
        {
            try
            {
                ReleaseHeld();
            }
            finally
            {
                if (original is { } point)
                {
                    try
                    {
                        _input.MoveTo(point.X, point.Y);
                    }
                    catch
                    {
                        // A removed display or locked desktop may prevent restoration.
                    }
                }
                Volatile.Write(ref _playing, 0);
            }
        }
    }

    private void Inject(MacroEvent evt, Point? position, CancellationToken token)
    {
        var x = position?.X ?? evt.X;
        var y = position?.Y ?? evt.Y;
        if (evt.IsPointer && evt.Kind != MacroEventKind.Move)
        {
            var current = _input.GetCursorPosition();
            if (current.X != x || current.Y != y) _input.MoveTo(x, y);
            token.ThrowIfCancellationRequested();
        }

        switch (evt.Kind)
        {
            case MacroEventKind.Move:
                _input.MoveTo(x, y);
                break;
            case MacroEventKind.Down:
                _input.MouseButton(evt.Button, true);
                _heldButtons.Add(evt.Button);
                _pointerDown = true;
                break;
            case MacroEventKind.Up:
                _input.MouseButton(evt.Button, false);
                _heldButtons.Remove(evt.Button);
                _pointerDown = _heldButtons.Count > 0;
                break;
            case MacroEventKind.Wheel:
                _input.Wheel(evt.Data, evt.Horizontal);
                break;
            case MacroEventKind.KeyDown:
                _input.Key(evt.Data, evt.Scan, evt.Extended, true);
                _heldKeys[evt.Data] = new HeldKey(evt.Scan, evt.Extended);
                break;
            case MacroEventKind.KeyUp:
                _input.Key(evt.Data, evt.Scan, evt.Extended, false);
                _heldKeys.Remove(evt.Data);
                break;
        }
    }

    private void ReleaseHeld()
    {
        if (_heldButtons.Count == 0 && _heldKeys.Count == 0) return;
        ReleaseHeldInputs();
    }

    private void ReleaseHeldInputs()
    {
        Exception? failure = null;
        void Release(Action sendUp)
        {
            // A failed SendInput of one event inserted nothing. Only retry that
            // specific up once. A permanent failure must not skip the others.
            for (var attempt = 0; ; attempt++)
            {
                try { sendUp(); return; }
                catch (Win32Exception) when (attempt == 0) { }
                catch (Exception ex) { failure ??= ex; return; }
            }
        }

        foreach (var button in _heldButtons)
            Release(() => _input.MouseButton(button, false));

        foreach (var (key, held) in _heldKeys)
            Release(() => _input.Key(key, held.Scan, held.Extended, false));

        _heldButtons.Clear();
        _heldKeys.Clear();
        _pointerDown = false;
        if (failure != null)
        {
            throw new InvalidOperationException(L.T(
                "未能释放所有模拟按键。请检查并手动松开鼠标和键盘。",
                "Some simulated inputs could not be released. Check and release your mouse buttons and keys."), failure);
        }
    }

    private readonly record struct HeldKey(int Scan, bool Extended);
}
