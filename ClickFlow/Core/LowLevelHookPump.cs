using System.ComponentModel;
using System.Runtime.InteropServices;
using ClickFlow.UI;

namespace ClickFlow.Core;

/// <summary>
/// Owns the native hooks and their message queue for one operation at a time.
/// Start/stop come from the operation owner. Only the worker installs and removes hooks.
/// </summary>
internal sealed class LowLevelHookPump(
    string name, NativeMethods.LowLevelProc mouse, NativeMethods.LowLevelProc? keyboard,
    Action? interrupted = null) : IDisposable
{
    private readonly object _queue = new();
    private Thread? _thread;
    private uint _queueId;
    private volatile bool _enabled;
    private volatile bool _stopping;
    private bool _disposed;

    public bool IsRunning => _enabled && !_stopping;
    public bool IsBusy => _thread is { IsAlive: true };

    public bool Start(out string error)
    {
        error = string.Empty;
        if (_disposed || IsBusy)
        {
            error = L.T("输入监听尚未退出，请稍后重试。", "The previous input monitor has not exited. Retry shortly.");
            return false;
        }

        _stopping = false;
        var ready = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        _thread = new Thread(() => Run(ready))
        {
            Name = name,
            IsBackground = true,
            Priority = ThreadPriority.AboveNormal
        };
        _thread.Start();
        if (!ready.Task.Wait(3000))
        {
            error = L.T("启动输入监听超时。", "Input monitoring timed out during startup.");
        }
        else if (ready.Task.Result == null && IsRunning)
        {
            return true;
        }
        else
        {
            error = ready.Task.Result ?? L.T("输入监听意外结束。", "Input monitoring stopped unexpectedly.");
        }
        Stop();
        return false;
    }

    public void Stop()
    {
        _stopping = true;
        RequestQuit();
        // Keep the worker and its delegates alive if shutdown takes too long.
        // Start refuses a replacement until the original worker actually exits.
        if (_thread is { IsAlive: true } thread && thread != Thread.CurrentThread) thread.Join(1500);
    }

    public void Abort()
    {
        // A callback failure must not silently leave playback running without a guard.
        _enabled = false;
        RequestQuit();
    }

    private void RequestQuit()
    {
        lock (_queue)
        {
            if (_queueId != 0)
                NativeMethods.PostThreadMessage(_queueId, NativeMethods.WM_QUIT, 0, 0);
        }
    }

    private void Run(TaskCompletionSource<string?> ready)
    {
        nint mouseHook = 0, keyboardHook = 0;
        var started = false;
        try
        {
            // PostThreadMessage requires an existing queue, even on a new thread.
            NativeMethods.PeekMessage(out _, 0, 0x0400, 0x0400, 0);
            lock (_queue) _queueId = NativeMethods.GetCurrentThreadId();
            if (_stopping) return;
            var module = NativeMethods.GetModuleHandle(null);
            mouseHook = NativeMethods.SetWindowsHookEx(NativeMethods.WH_MOUSE_LL, mouse, module, 0);
            if (mouseHook == 0)
                throw new Win32Exception(Marshal.GetLastWin32Error(), L.T("无法安装鼠标监听。", "Cannot install the mouse hook."));
            if (keyboard != null)
            {
                keyboardHook = NativeMethods.SetWindowsHookEx(NativeMethods.WH_KEYBOARD_LL, keyboard, module, 0);
                if (keyboardHook == 0)
                    throw new Win32Exception(Marshal.GetLastWin32Error(), L.T("无法安装键盘监听。", "Cannot install the keyboard hook."));
            }

            _enabled = started = true;
            ready.TrySetResult(null);
            while (IsRunning)
            {
                var result = NativeMethods.GetMessage(out var msg, 0, 0, 0);
                if (result < 0) throw new Win32Exception(Marshal.GetLastWin32Error());
                if (result == 0) break;
                NativeMethods.TranslateMessage(ref msg);
                NativeMethods.DispatchMessage(ref msg);
            }
        }
        catch (Exception ex)
        {
            ready.TrySetResult(ex.Message);
        }
        finally
        {
            _enabled = false;
            lock (_queue) _queueId = 0;
            if (keyboardHook != 0) NativeMethods.UnhookWindowsHookEx(keyboardHook);
            if (mouseHook != 0) NativeMethods.UnhookWindowsHookEx(mouseHook);
            ready.TrySetResult(L.T("输入监听已停止。", "Input monitoring stopped."));
            if (started && !_stopping) interrupted?.Invoke();
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Stop();
    }
}
