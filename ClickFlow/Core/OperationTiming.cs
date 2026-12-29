using System.Diagnostics;

namespace ClickFlow.Core;

/// <summary>Use a monotonic deadline and wake on cancellation, even during minute-long gaps.</summary>
internal sealed class OperationTiming : IDisposable
{
    private readonly bool _highResolution;
    private readonly Stopwatch _clock = Stopwatch.StartNew();

    public OperationTiming(bool highResolution = true)
    {
        _highResolution = highResolution && NativeMethods.TimeBeginPeriod(1) == 0;
    }

    public long ElapsedMilliseconds => _clock.ElapsedMilliseconds;
    public void Restart() => _clock.Restart();

    public void WaitUntil(long targetMs, CancellationToken token)
    {
        while (true)
        {
            token.ThrowIfCancellationRequested();
            var remaining = targetMs - _clock.ElapsedMilliseconds;
            if (remaining <= 0) return;
            token.WaitHandle.WaitOne((int)Math.Min(remaining, int.MaxValue));
        }
    }

    public void Dispose()
    {
        if (_highResolution) NativeMethods.TimeEndPeriod(1);
    }
}
