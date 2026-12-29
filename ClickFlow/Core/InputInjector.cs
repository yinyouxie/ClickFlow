using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;
using ClickFlow.UI;

namespace ClickFlow.Core;

internal interface IInputSink
{
    Point GetCursorPosition();
    bool IsOnScreen(Point point);
    void MoveTo(int x, int y);
    void MouseButton(MouseButtonKind button, bool down);
    void Wheel(int delta, bool horizontal);
    void Key(int virtualKey, int scanCode, bool extended, bool down);
}

internal sealed class InputInjector : IInputSink
{
    public static readonly InputInjector Instance = new();
    private static readonly int InputSize = Marshal.SizeOf<NativeMethods.INPUT>();

    public bool IsOnScreen(Point point) =>
        NativeMethods.MonitorFromPoint(new NativeMethods.POINT(point.X, point.Y), 0) != 0;

    public Point GetCursorPosition()
    {
        if (NativeMethods.GetCursorPos(out var p))
        {
            return new Point(p.X, p.Y);
        }

        throw new Win32Exception(Marshal.GetLastWin32Error(), L.T(
            "无法读取鼠标位置，操作已停止。", "Cannot read the cursor position. The operation stopped."));
    }

    public void MoveTo(int x, int y)
    {
        if (!IsOnScreen(new Point(x, y)))
        {
            throw new InvalidOperationException(L.T(
                $"目标坐标 ({x}, {y}) 不在当前显示器范围内。", $"Target ({x}, {y}) is outside the current displays."));
        }

        var vx = NativeMethods.GetSystemMetrics(NativeMethods.SM_XVIRTUALSCREEN);
        var vy = NativeMethods.GetSystemMetrics(NativeMethods.SM_YVIRTUALSCREEN);
        var vw = Math.Max(1, NativeMethods.GetSystemMetrics(NativeMethods.SM_CXVIRTUALSCREEN));
        var vh = Math.Max(1, NativeMethods.GetSystemMetrics(NativeMethods.SM_CYVIRTUALSCREEN));

        var nx = (int)Math.Clamp(Math.Round(((double)x - vx) * 65535 / Math.Max(1, vw - 1)), 0, 65535);
        var ny = (int)Math.Clamp(Math.Round(((double)y - vy) * 65535 / Math.Max(1, vh - 1)), 0, 65535);

        SendMouse(nx, ny, 0,
            NativeMethods.MOUSEEVENTF_MOVE |
            NativeMethods.MOUSEEVENTF_ABSOLUTE |
            NativeMethods.MOUSEEVENTF_VIRTUALDESK);
    }

    public void MouseButton(MouseButtonKind button, bool down)
    {
        var (flag, data) = button switch
        {
            MouseButtonKind.Left => (down
                ? NativeMethods.MOUSEEVENTF_LEFTDOWN
                : NativeMethods.MOUSEEVENTF_LEFTUP, 0u),
            MouseButtonKind.Right => (down
                ? NativeMethods.MOUSEEVENTF_RIGHTDOWN
                : NativeMethods.MOUSEEVENTF_RIGHTUP, 0u),
            MouseButtonKind.Middle => (down
                ? NativeMethods.MOUSEEVENTF_MIDDLEDOWN
                : NativeMethods.MOUSEEVENTF_MIDDLEUP, 0u),
            MouseButtonKind.X1 => (down
                ? NativeMethods.MOUSEEVENTF_XDOWN
                : NativeMethods.MOUSEEVENTF_XUP, 1u),
            MouseButtonKind.X2 => (down
                ? NativeMethods.MOUSEEVENTF_XDOWN
                : NativeMethods.MOUSEEVENTF_XUP, 2u),
            _ => throw new ArgumentOutOfRangeException(nameof(button))
        };

        SendMouse(0, 0, data, flag);
    }

    public void Wheel(int delta, bool horizontal)
    {
        SendMouse(0, 0, unchecked((uint)delta),
            horizontal ? NativeMethods.MOUSEEVENTF_HWHEEL : NativeMethods.MOUSEEVENTF_WHEEL);
    }

    public void Key(int virtualKey, int scanCode, bool extended, bool down)
    {
        var useScan = scanCode > 0;
        var flags = useScan ? NativeMethods.KEYEVENTF_SCANCODE : 0u;
        if (extended)
        {
            flags |= NativeMethods.KEYEVENTF_EXTENDEDKEY;
        }

        if (!down)
        {
            flags |= NativeMethods.KEYEVENTF_KEYUP;
        }

        var input = new NativeMethods.INPUT
        {
            type = NativeMethods.INPUT_KEYBOARD,
            u = new NativeMethods.INPUTUNION
            {
                ki = new NativeMethods.KEYBDINPUT
                {
                    wVk = useScan ? (ushort)0 : (ushort)virtualKey,
                    wScan = useScan ? (ushort)scanCode : (ushort)0,
                    dwFlags = flags,
                    time = 0,
                    dwExtraInfo = IntPtr.Zero
                }
            }
        };

        Send(in input);
    }

    private static void SendMouse(int dx, int dy, uint data, uint flags)
    {
        var input = new NativeMethods.INPUT
        {
            type = NativeMethods.INPUT_MOUSE,
            u = new NativeMethods.INPUTUNION
            {
                mi = new NativeMethods.MOUSEINPUT
                {
                    dx = dx,
                    dy = dy,
                    mouseData = data,
                    dwFlags = flags,
                    time = 0,
                    dwExtraInfo = IntPtr.Zero
                }
            }
        };

        Send(in input);
    }

    private static void Send(in NativeMethods.INPUT input)
    {
        if (NativeMethods.SendInput(1, in input, InputSize) != 1)
        {
            var error = Marshal.GetLastWin32Error();
            throw new Win32Exception(
                error,
                L.T("系统拒绝了模拟输入。请检查是否锁屏、处于安全桌面，或目标窗口权限更高。",
                    "Windows rejected the input. Check for a locked screen, secure desktop or elevated target window."));
        }
    }
}
