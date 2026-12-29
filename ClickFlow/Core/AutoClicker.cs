using System.Drawing;
using ClickFlow.UI;

namespace ClickFlow.Core;

internal sealed class AutoClicker(IInputSink? input = null)
{
    private readonly IInputSink _input = input ?? InputInjector.Instance;
    private long _count;
    private int _running;
    private MouseButtonKind? _downButton;

    public bool IsRunning => Volatile.Read(ref _running) != 0;

    public long Count => Interlocked.Read(ref _count);

    public Task RunAsync(
        AutoClickOptions options,
        IProgress<long>? progress,
        CancellationToken cancellationToken)
    {
        return Task.Factory.StartNew(
            () => RunCore(options, progress, cancellationToken),
            cancellationToken,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default);
    }

    private void RunCore(
        AutoClickOptions options,
        IProgress<long>? progress,
        CancellationToken cancellationToken)
    {
        if (Interlocked.Exchange(ref _running, 1) != 0)
            throw new InvalidOperationException(L.T("连点正在运行。", "Auto click is already running."));
        Interlocked.Exchange(ref _count, 0);
        var interval = Math.Clamp(options.IntervalMs, 10, 60_000);
        var total = Math.Max(0, options.ClickCount);
        var jitter = Math.Clamp(options.JitterPx, 0, 50);

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var tracker = options.UseCurrentPosition && jitter > 0
                ? new GlobalHookService(mouseOnly: true)
                : null;
            var anchor = new Point(options.X, options.Y);
            var anchorLock = new object();
            if (!options.UseCurrentPosition && !_input.IsOnScreen(anchor))
            {
                throw new InvalidOperationException(L.T(
                    "固定坐标不在当前显示器范围内，请重新取坐标。",
                    "The fixed point is outside your displays. Pick a new position."));
            }
            if (tracker != null)
            {
                tracker.Input += input =>
                {
                    if (input.Kind == RawInputKind.MouseMove)
                    {
                        lock (anchorLock)
                        {
                            anchor = new Point(input.X, input.Y);
                        }
                    }
                };
                if (!tracker.Start(out var error))
                {
                    throw new InvalidOperationException(error);
                }

                lock (anchorLock)
                {
                    anchor = _input.GetCursorPosition();
                }
            }

            using var next = new OperationTiming(interval < 100 || options.DoubleClick);
            var nextTick = 0L;
            var timing = options.DoubleClick ? DoubleClickTiming(interval) : (PairDelay: 0, GroupInterval: interval);
            interval = timing.GroupInterval;

            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (tracker is { IsRunning: false })
                    throw new InvalidOperationException(L.T("鼠标监听中断，已停止连点。", "Mouse tracking ended. Auto click stopped."));

                Point position;
                if (options.UseCurrentPosition && tracker == null)
                {
                    position = _input.GetCursorPosition();
                }
                else
                {
                    lock (anchorLock)
                    {
                        position = anchor;
                    }
                }

                if (jitter > 0)
                {
                    var offset = new Point(position.X + Random.Shared.Next(-jitter, jitter + 1),
                        position.Y + Random.Shared.Next(-jitter, jitter + 1));
                    if (_input.IsOnScreen(offset)) position = offset;
                }

                if (!options.UseCurrentPosition || jitter > 0)
                {
                    _input.MoveTo(position.X, position.Y);
                }

                Click(options.Button, cancellationToken);
                if (options.DoubleClick)
                {
                    next.WaitUntil(next.ElapsedMilliseconds + timing.PairDelay, cancellationToken);
                    cancellationToken.ThrowIfCancellationRequested();
                    if (_input.GetCursorPosition() != position)
                    {
                        _input.MoveTo(position.X, position.Y);
                    }
                    Click(options.Button, cancellationToken);
                }

                var count = Interlocked.Increment(ref _count);
                progress?.Report(count);

                if (total > 0 && count >= total)
                {
                    break;
                }

                nextTick = options.DoubleClick
                    ? next.ElapsedMilliseconds + interval - timing.PairDelay
                    : nextTick + interval;
                // Do not replay a burst of missed clicks after a scheduler stall.
                if (nextTick < next.ElapsedMilliseconds) nextTick = next.ElapsedMilliseconds + interval;
                next.WaitUntil(nextTick, cancellationToken);
            }
        }
        finally
        {
            try
            {
                if (_downButton is { } down) _input.MouseButton(down, false);
            }
            finally
            {
                _downButton = null;
                Volatile.Write(ref _running, 0);
            }
        }
    }

    public void ResetCount()
    {
        Interlocked.Exchange(ref _count, 0);
    }

    public static (int PairDelay, int GroupInterval) DoubleClickTiming(int requestedInterval)
    {
        var doubleClickTime = NativeMethods.GetDoubleClickTime();
        var pairDelay = Math.Min(40, Math.Max(1, doubleClickTime / 3));
        return (pairDelay, Math.Max(requestedInterval, doubleClickTime + pairDelay + 1));
    }

    private void Click(MouseButtonKind button, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        _input.MouseButton(button, true);
        _downButton = button;
        _input.MouseButton(button, false);
        _downButton = null;
    }
}
