using System.Diagnostics;
using System.Drawing;
using System.Threading;

namespace ClickFlow.Core;

internal sealed class AutoClicker
{
    private long _count;
    private volatile bool _running;
    private MouseButtonKind? _downButton;

    public bool IsRunning => _running;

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
        Interlocked.Exchange(ref _count, 0);
        _running = true;
        var interval = Math.Clamp(options.IntervalMs, 10, 60_000);
        var total = Math.Max(0, options.ClickCount);
        var random = new Random();
        NativeMethods.TimeBeginPeriod(1);

        try
        {
            using var tracker = options.UseCurrentPosition && options.JitterPx > 0
                ? new GlobalHookService(mouseOnly: true)
                : null;
            var anchor = new Point(options.X, options.Y);
            var anchorLock = new object();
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
                    anchor = InputInjector.GetCursorPosition();
                }
            }

            var next = Stopwatch.StartNew();
            var nextTick = 0L;
            var timing = options.DoubleClick ? DoubleClickTiming(interval) : (PairDelay: 0, GroupInterval: interval);
            interval = timing.GroupInterval;

            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();

                Point position;
                if (options.UseCurrentPosition && tracker == null)
                {
                    position = InputInjector.GetCursorPosition();
                }
                else
                {
                    lock (anchorLock)
                    {
                        position = anchor;
                    }
                }

                if (options.JitterPx > 0)
                {
                    position.Offset(
                        random.Next(-options.JitterPx, options.JitterPx + 1),
                        random.Next(-options.JitterPx, options.JitterPx + 1));
                }

                if (!options.UseCurrentPosition || options.JitterPx > 0)
                {
                    InputInjector.MoveTo(position.X, position.Y);
                }

                Click(options.Button, cancellationToken);
                if (options.DoubleClick)
                {
                    cancellationToken.WaitHandle.WaitOne(timing.PairDelay);
                    cancellationToken.ThrowIfCancellationRequested();
                    if (InputInjector.GetCursorPosition() != position)
                    {
                        InputInjector.MoveTo(position.X, position.Y);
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
                var remaining = nextTick - next.ElapsedMilliseconds;
                while (remaining > 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (remaining > 12)
                    {
                        Thread.Sleep((int)Math.Min(remaining - 4, 8));
                    }
                    else if (remaining > 1)
                    {
                        Thread.Sleep(1);
                    }
                    else
                    {
                        Thread.SpinWait(50);
                    }

                    remaining = nextTick - next.ElapsedMilliseconds;
                }

                if (next.ElapsedMilliseconds - nextTick > interval * 4L)
                {
                    nextTick = next.ElapsedMilliseconds;
                }
            }
        }
        finally
        {
            if (_downButton is { } down)
            {
                try
                {
                    InputInjector.MouseButton(down, false);
                }
                catch
                {
                    // Best effort.
                }

                _downButton = null;
            }

            NativeMethods.TimeEndPeriod(1);
            _running = false;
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
        _downButton = button;
        InputInjector.MouseButton(button, true);
        InputInjector.MouseButton(button, false);
        _downButton = null;
    }
}
