using System.Diagnostics;
using System.Text;
using ClickFlow.UI;

namespace ClickFlow.Core;

internal static class WindowPlayback
{
    public static WindowBinding? CaptureForeground() => Capture(NativeMethods.GetForegroundWindow());

    public static WindowBinding[] OpenWindows() =>
        Enumerate().Select(item => item.Binding).OrderBy(binding => binding.Title, StringComparer.CurrentCultureIgnoreCase).ToArray();

    public static nint Resolve(WindowBinding binding, CancellationToken token = default)
    {
        var matches = Enumerate().Where(item => Matches(binding, item.Binding)).ToArray();
        if (matches.Length != 1)
        {
            throw new InvalidOperationException(matches.Length == 0
                ? L.T($"找不到目标窗口「{binding.Title}」。请打开窗口后重试。", $"Open the target window “{binding.Title}” and retry.")
                : L.T($"找到多个名为「{binding.Title}」的窗口。请留下一个再试。",
                    $"More than one window matches “{binding.Title}”. Leave one open and retry."));
        }

        token.ThrowIfCancellationRequested();
        var target = matches[0].Handle;
        if (NativeMethods.GetForegroundWindow() != target)
        {
            NativeMethods.SetForegroundWindow(target);
        }
        return target;
    }

    public static void ValidateBinding(WindowBinding binding, IEnumerable<MacroEvent> events)
    {
        if (events.TakeWhile(evt => evt.Kind != MacroEventKind.WaitForWindow)
            .Any(evt => evt.IsPointer && !Contains(binding.X, binding.Y, binding.Width, binding.Height, evt.X, evt.Y)))
        {
            throw new InvalidDataException(L.T(
                "等待窗口前的操作有坐标落在原窗口客户区外。请检查步骤坐标和目标窗口。",
                "Some steps before the first window wait are outside the original client area. Check the coordinates and target."));
        }
    }

    public static bool Identifies(nint window, WindowBinding binding) =>
        Capture(window) is { } current && Matches(binding, current);

    public static Point Translate(WindowBinding binding, Rectangle area, uint dpi, Point point)
    {
        if (binding.Width != area.Width || binding.Height != area.Height || binding.Dpi != dpi)
        {
            throw new InvalidOperationException(L.T(
                "目标窗口的大小或显示缩放已变。请恢复录制时的大小和缩放。",
                "The target window's size or display scaling changed. Restore the recorded size and scaling."));
        }

        if (!Contains(binding.X, binding.Y, binding.Width, binding.Height, point.X, point.Y))
        {
            throw new InvalidOperationException(L.T("点击坐标超出原窗口客户区。", "The pointer is outside the original window's client area."));
        }

        return new Point(checked((int)((long)area.X + point.X - binding.X)),
            checked((int)((long)area.Y + point.Y - binding.Y)));
    }

    public static Point? ValidateEvent(nint target, WindowBinding binding, MacroEvent evt)
    {
        if (NativeMethods.GetForegroundWindow() != target || NativeMethods.IsIconic(target))
        {
            throw new InvalidOperationException(L.T(
                $"目标窗口「{binding.Title}」已失去焦点。", $"The target window “{binding.Title}” lost focus."));
        }

        if (!evt.IsPointer)
        {
            return null;
        }

        if (!TryClientArea(target, out var area))
        {
            throw new InvalidOperationException(L.T("无法读取目标窗口位置。", "Cannot read the target window position."));
        }

        var point = Translate(binding, area, NativeMethods.GetDpiForWindow(target), new Point(evt.X, evt.Y));
        return ValidateHit(target, point);
    }

    public static Point? ValidateForegroundPoint(nint target, MacroEvent evt) =>
        evt.IsPointer ? ValidateHit(target, new Point(evt.X, evt.Y)) : null;

    private static Point ValidateHit(nint target, Point point)
    {
        const uint rootAncestor = 2;
        var hit = NativeMethods.WindowFromPoint(new NativeMethods.POINT(point.X, point.Y));
        if (hit == 0 || NativeMethods.GetAncestor(hit, rootAncestor) != target)
        {
            throw new InvalidOperationException(L.T(
                "目标位置在屏幕外，或被其他窗口遮挡。", "The target point is off-screen or covered by another window."));
        }

        return point;
    }

    public static nint WaitForForeground(WindowWait wait, CancellationToken token)
    {
        var timer = Stopwatch.StartNew();
        do
        {
            token.ThrowIfCancellationRequested();
            // Even the foreground title may be ambiguous, e.g. two unsaved documents.
            var candidates = new List<nint>(2);
            NativeMethods.EnumWindows((handle, _) =>
            {
                if (MatchesTitle(handle)) candidates.Add(handle);
                return candidates.Count < 2;
            }, 0);
            token.ThrowIfCancellationRequested();
            if (candidates is [var match])
            {
                if (NativeMethods.GetForegroundWindow() != match) NativeMethods.SetForegroundWindow(match);
                if (NativeMethods.GetForegroundWindow() == match && MatchesTitle(match))
                {
                    return match;
                }
            }
        }
        while (timer.ElapsedMilliseconds < wait.TimeoutMs && !token.WaitHandle.WaitOne(80));

        token.ThrowIfCancellationRequested();
        throw new TimeoutException(L.T(
            $"等待窗口「{wait.TitleContains}」进入前台超时。", $"Timed out waiting for “{wait.TitleContains}” to come to the foreground."));

        bool MatchesTitle(nint window) => IsCandidate(window) &&
            GetTitle(window).Contains(wait.TitleContains, StringComparison.OrdinalIgnoreCase);
    }

    private static bool Matches(WindowBinding recorded, WindowBinding current) =>
        string.Equals(recorded.ProcessName, current.ProcessName, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(recorded.ClassName, current.ClassName, StringComparison.Ordinal) &&
        string.Equals(recorded.Title, current.Title, StringComparison.OrdinalIgnoreCase);

    private static bool Contains(int left, int top, int width, int height, int x, int y) =>
        (long)x - left >= 0 && (long)x - left < width &&
        (long)y - top >= 0 && (long)y - top < height;

    private static List<(nint Handle, WindowBinding Binding)> Enumerate()
    {
        var windows = new List<(nint, WindowBinding)>();
        NativeMethods.EnumWindows((handle, _) =>
        {
            if (Capture(handle) is { } binding)
            {
                windows.Add((handle, binding));
            }
            return true;
        }, 0);
        return windows;
    }

    private static WindowBinding? Capture(nint window)
    {
        if (!IsCandidate(window) || !TryClientArea(window, out var area))
        {
            return null;
        }

        var title = GetTitle(window);
        var className = new StringBuilder(261);
        if (string.IsNullOrWhiteSpace(title) || NativeMethods.GetClassName(window, className, className.Capacity) == 0 ||
            NativeMethods.GetWindowThreadProcessId(window, out var processId) == 0)
        {
            return null;
        }

        try
        {
            using var process = Process.GetProcessById((int)processId);
            var binding = new WindowBinding(process.ProcessName, className.ToString(), title,
                area.X, area.Y, area.Width, area.Height, NativeMethods.GetDpiForWindow(window));
            return binding.IsValid ? binding : null;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }

    private static bool IsCandidate(nint window) =>
        window != 0 && NativeMethods.IsWindowVisible(window) && NativeMethods.IsWindowEnabled(window) &&
        !NativeMethods.IsIconic(window) &&
        NativeMethods.GetWindowThreadProcessId(window, out var processId) != 0 && processId != Environment.ProcessId;

    private static bool TryClientArea(nint window, out Rectangle area)
    {
        var origin = new NativeMethods.POINT(0, 0);
        if (NativeMethods.GetClientRect(window, out var bounds) &&
            NativeMethods.ClientToScreen(window, ref origin) && bounds.Right > 0 && bounds.Bottom > 0)
        {
            area = new Rectangle(origin.X, origin.Y, bounds.Right, bounds.Bottom);
            return true;
        }
        area = Rectangle.Empty;
        return false;
    }

    private static string GetTitle(nint window)
    {
        var title = new StringBuilder(513);
        NativeMethods.GetWindowText(window, title, title.Capacity);
        return title.ToString();
    }
}
