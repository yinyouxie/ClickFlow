using System.Drawing;
using System.Runtime.InteropServices;
using ClickFlow.UI;

namespace ClickFlow.Core;

/// <summary>
/// Blocks physical keyboard input and mouse buttons while a macro is playing,
/// while allowing the player's injected events. Mouse movement stays available
/// so the on-screen emergency stop can be reached. Emergency stop keys cancel
/// playback without reaching the target application.
/// </summary>
internal sealed class InputGuard : IDisposable
{
    private const int VkEscape = 0x1B;

    private readonly object _areaLock = new();
    private readonly List<Rectangle> _stopAreas = new();
    private readonly LowLevelHookPump _pump;
    private Func<bool>? _blockMovementWhen;

    private Action? _requestStop;
    private readonly HotkeyChordState _chord = new();
    private HotkeyBinding _stopBinding;
    private HotkeyBinding _playBinding;

    public InputGuard()
    {
        _pump = new LowLevelHookPump("ClickFlow.PlaybackInputGuard", MouseHookProc, KeyboardHookProc, RequestStop);
    }

    public bool IsRunning => _pump.IsRunning;

    // Query only the initiating key, modifiers and mouse buttons, never typed text.
    internal static bool HasHeldTrigger(int triggerKey) =>
        HasHeldTrigger(triggerKey, NativeMethods.GetAsyncKeyState);

    internal static bool HasHeldTrigger(int triggerKey, Func<int, short> keyState)
    {
        if (triggerKey > 0 && keyState(triggerKey) < 0) return true;
        ReadOnlySpan<int> keys = [
            (int)Keys.ControlKey, (int)Keys.ShiftKey, (int)Keys.Menu, (int)Keys.LWin, (int)Keys.RWin,
            (int)Keys.LButton, (int)Keys.RButton, (int)Keys.MButton, (int)Keys.XButton1, (int)Keys.XButton2
        ];
        foreach (var key in keys)
            if (keyState(key) < 0) return true;
        return false;
    }

    private void RequestStop()
    {
        try { _requestStop?.Invoke(); }
        catch (ObjectDisposedException) { /* Playback already exited. */ }
    }

    public bool Start(
        IEnumerable<Rectangle> stopAreas,
        Func<bool>? blockMovementWhen,
        Action requestStop,
        HotkeyBinding stopBinding,
        HotkeyBinding playBinding,
        out string error)
    {
        error = string.Empty;
        if (_pump.IsBusy)
        {
            error = L.T("输入保护尚未退出。", "The previous input guard is still active.");
            return false;
        }

        _blockMovementWhen = blockMovementWhen;
        _requestStop = requestStop;
        _stopBinding = stopBinding;
        _playBinding = playBinding;
        _chord.Reset(readCurrent: true);
        UpdateStopAreas(stopAreas);
        return _pump.Start(out error);
    }

    public void UpdateStopAreas(IEnumerable<Rectangle> areas)
    {
        lock (_areaLock)
        {
            _stopAreas.Clear();
            _stopAreas.AddRange(areas);
        }
    }

    public void Stop()
    {
        _pump.Stop();
        _requestStop = null;
        _blockMovementWhen = null;
    }

    private IntPtr MouseHookProc(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && IsRunning)
        {
            try
            {
                var info = Marshal.PtrToStructure<NativeMethods.MSLLHOOKSTRUCT>(lParam);
                if ((info.flags & NativeMethods.LLMHF_INJECTED) == 0)
                {
                    var message = wParam.ToInt32();
                    if (message is NativeMethods.WM_LBUTTONDOWN
                        or NativeMethods.WM_RBUTTONDOWN
                        or NativeMethods.WM_MBUTTONDOWN
                        or NativeMethods.WM_XBUTTONDOWN)
                    {
                        if (message == NativeMethods.WM_LBUTTONDOWN &&
                            IsInStopArea(new Point(info.pt.X, info.pt.Y)))
                        {
                            RequestStop();
                        }

                        return 1;
                    }

                    if (message is NativeMethods.WM_LBUTTONUP
                        or NativeMethods.WM_RBUTTONUP
                        or NativeMethods.WM_MBUTTONUP
                        or NativeMethods.WM_XBUTTONUP)
                    {
                        return 1;
                    }

                    if (message is NativeMethods.WM_MOUSEWHEEL or NativeMethods.WM_MOUSEHWHEEL)
                    {
                        return 1;
                    }

                    if (message == NativeMethods.WM_MOUSEMOVE &&
                        _blockMovementWhen?.Invoke() == true)
                    {
                        // During a recorded drag, physical movement must not
                        // alter the pointer path.
                        return 1;
                    }

                    // Outside drags, movement is allowed so the user can reach
                    // the emergency stop area.
                    return NativeMethods.CallNextHookEx(0, nCode, wParam, lParam);
                }
            }
            catch
            {
                _pump.Abort();
                return NativeMethods.CallNextHookEx(0, nCode, wParam, lParam);
            }
        }

        return NativeMethods.CallNextHookEx(0, nCode, wParam, lParam);
    }

    private IntPtr KeyboardHookProc(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && IsRunning)
        {
            try
            {
                var info = Marshal.PtrToStructure<NativeMethods.KBDLLHOOKSTRUCT>(lParam);
                if ((info.flags & NativeMethods.LLKHF_INJECTED) == 0)
                {
                    var message = wParam.ToInt32();
                    var down = message is NativeMethods.WM_KEYDOWN or NativeMethods.WM_SYSKEYDOWN;
                    var key = (int)info.vkCode;
                    _chord.Update(key, down);
                    var chord = new HotkeyBinding(key, _chord.Modifiers);
                    if (key == VkEscape || chord == _stopBinding || chord == _playBinding)
                    {
                        if (down)
                        {
                            RequestStop();
                        }

                        return 1;
                    }

                    if (message is NativeMethods.WM_KEYDOWN
                        or NativeMethods.WM_KEYUP
                        or NativeMethods.WM_SYSKEYDOWN
                        or NativeMethods.WM_SYSKEYUP)
                    {
                        return 1;
                    }
                }
            }
            catch
            {
                _pump.Abort();
                return NativeMethods.CallNextHookEx(0, nCode, wParam, lParam);
            }
        }

        return NativeMethods.CallNextHookEx(0, nCode, wParam, lParam);
    }

    private bool IsInStopArea(Point point)
    {
        lock (_areaLock)
        {
            foreach (var area in _stopAreas)
            {
                if (!area.IsEmpty && area.Contains(point))
                {
                    return true;
                }
            }
        }

        return false;
    }

    public void Dispose() => _pump.Dispose();
}
