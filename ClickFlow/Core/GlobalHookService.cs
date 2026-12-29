using System.Runtime.InteropServices;

namespace ClickFlow.Core;

/// <summary>
/// Runs low-level mouse/keyboard hooks on a dedicated thread with its own message loop.
/// The callback only translates and forwards events, keeping hook latency low.
/// </summary>
internal sealed class GlobalHookService : IDisposable
{
    private readonly LowLevelHookPump _pump;
    public event Action<RawInputEvent>? Input;

    public GlobalHookService(bool mouseOnly = false)
    {
        _pump = new LowLevelHookPump("ClickFlow.InputHooks", MouseHookProc, mouseOnly ? null : KeyboardHookProc);
    }

    public bool IsRunning => _pump.IsRunning;
    public bool Start(out string error) => _pump.Start(out error);
    public void Stop() => _pump.Stop();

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
                    RawInputEvent? evt = message switch
                    {
                        NativeMethods.WM_MOUSEMOVE => new RawInputEvent(
                            RawInputKind.MouseMove, info.pt.X, info.pt.Y, 0, 0, false, false, 0),
                        NativeMethods.WM_LBUTTONDOWN => new RawInputEvent(
                            RawInputKind.MouseDown, info.pt.X, info.pt.Y, 0, 0, false, false, 0),
                        NativeMethods.WM_LBUTTONUP => new RawInputEvent(
                            RawInputKind.MouseUp, info.pt.X, info.pt.Y, 0, 0, false, false, 0),
                        NativeMethods.WM_RBUTTONDOWN => new RawInputEvent(
                            RawInputKind.MouseDown, info.pt.X, info.pt.Y, 1, 0, false, false, 0),
                        NativeMethods.WM_RBUTTONUP => new RawInputEvent(
                            RawInputKind.MouseUp, info.pt.X, info.pt.Y, 1, 0, false, false, 0),
                        NativeMethods.WM_MBUTTONDOWN => new RawInputEvent(
                            RawInputKind.MouseDown, info.pt.X, info.pt.Y, 2, 0, false, false, 0),
                        NativeMethods.WM_MBUTTONUP => new RawInputEvent(
                            RawInputKind.MouseUp, info.pt.X, info.pt.Y, 2, 0, false, false, 0),
                        NativeMethods.WM_XBUTTONDOWN => new RawInputEvent(
                            RawInputKind.MouseDown,
                            info.pt.X,
                            info.pt.Y,
                            ((info.mouseData >> 16) & 0xFFFF) == 1 ? 3 : 4,
                            0,
                            false,
                            false,
                            0),
                        NativeMethods.WM_XBUTTONUP => new RawInputEvent(
                            RawInputKind.MouseUp,
                            info.pt.X,
                            info.pt.Y,
                            ((info.mouseData >> 16) & 0xFFFF) == 1 ? 3 : 4,
                            0,
                            false,
                            false,
                            0),
                        NativeMethods.WM_MOUSEWHEEL => new RawInputEvent(
                            RawInputKind.Wheel,
                            info.pt.X,
                            info.pt.Y,
                            unchecked((short)((info.mouseData >> 16) & 0xFFFF)),
                            0,
                            false,
                            false,
                            0),
                        NativeMethods.WM_MOUSEHWHEEL => new RawInputEvent(
                            RawInputKind.Wheel,
                            info.pt.X,
                            info.pt.Y,
                            unchecked((short)((info.mouseData >> 16) & 0xFFFF)),
                            0,
                            false,
                            true,
                            0),
                        _ => null
                    };

                    if (evt.HasValue)
                    {
                        Input?.Invoke(evt.Value);
                    }
                }
            }
            catch
            {
                _pump.Abort();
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
                    if (message is NativeMethods.WM_KEYDOWN or NativeMethods.WM_SYSKEYDOWN)
                    {
                        Input?.Invoke(new RawInputEvent(
                            RawInputKind.KeyDown, 0, 0, (int)info.vkCode, (int)info.scanCode,
                            (info.flags & NativeMethods.LLKHF_EXTENDED) != 0, false, (int)info.vkCode));
                    }
                    else if (message is NativeMethods.WM_KEYUP or NativeMethods.WM_SYSKEYUP)
                    {
                        Input?.Invoke(new RawInputEvent(
                            RawInputKind.KeyUp, 0, 0, (int)info.vkCode, (int)info.scanCode,
                            (info.flags & NativeMethods.LLKHF_EXTENDED) != 0, false, (int)info.vkCode));
                    }
                }
            }
            catch
            {
                _pump.Abort();
            }
        }

        return NativeMethods.CallNextHookEx(0, nCode, wParam, lParam);
    }

    public void Dispose() => _pump.Dispose();
}
