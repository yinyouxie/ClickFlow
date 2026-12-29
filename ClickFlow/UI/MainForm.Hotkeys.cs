using System.Runtime.InteropServices;
using ClickFlow.Core;

namespace ClickFlow.UI;

internal sealed partial class MainForm
{
    private const int FirstHotkeyId = 0x5A01;
    private static readonly HotkeyAction[] HotkeyActions = Enum.GetValues<HotkeyAction>();
    private readonly Dictionary<HotkeyAction, HotkeyBinding> _activeHotkeys = [];
    private nint _hotkeyHandle;

    private string RecordKeyLabel => KeyLabel(HotkeyAction.Record);
    private string PlayKeyLabel => KeyLabel(HotkeyAction.Play);
    private string StopKeyLabel => KeyLabel(HotkeyAction.Stop);
    private string AutoKeyLabel => KeyLabel(HotkeyAction.AutoClick);
    private string CaptureKeyLabel => KeyLabel(HotkeyAction.Capture);
    private string PlaybackStopKeys => StopHotkeyAvailable ? $"{StopKeyLabel} / Esc"
        : PlayHotkeyAvailable ? $"{PlayKeyLabel} / Esc" : "Esc";
    private bool StopHotkeyAvailable => _activeHotkeys.ContainsKey(HotkeyAction.Stop);
    private bool RecordHotkeyAvailable => _activeHotkeys.ContainsKey(HotkeyAction.Record);
    private bool PlayHotkeyAvailable => _activeHotkeys.ContainsKey(HotkeyAction.Play);
    private bool AutoHotkeyAvailable => _activeHotkeys.ContainsKey(HotkeyAction.AutoClick);

    private string KeyLabel(HotkeyAction action) =>
        _activeHotkeys.TryGetValue(action, out var binding) ? binding.ToString() : "—";

    private void RegisterHotkeys()
    {
        UnregisterHotkeys();
        _hotkeyHandle = Handle;
        var diagnostics = new List<string>();
        var attempted = new HashSet<(HotkeyAction, HotkeyBinding)>();
        var actions = HotkeyActions.OrderBy(action => action != HotkeyAction.Stop).ToArray();
        foreach (var action in actions)
        {
            var configured = _settings.Hotkeys?.GetValueOrDefault(action);
            TryRegister(action, configured is { IsValid: true } preferred ? preferred : HotkeyBinding.Default(action));
        }

        foreach (var action in actions.Where(action => !_activeHotkeys.ContainsKey(action)))
        {
            var key = HotkeyBinding.Default(action);
            HotkeyBinding[] fallbacks = [key, key with { Modifiers = HotkeyModifiers.Control }];
            if (action == HotkeyAction.Stop)
            {
                fallbacks = [..fallbacks, new HotkeyBinding((int)Keys.F6)];
            }

            foreach (var candidate in fallbacks)
            {
                if (TryRegister(action, candidate)) break;
            }
        }
        FinishRegisteringHotkeys(diagnostics);

        bool TryRegister(HotkeyAction action, HotkeyBinding candidate)
        {
            if (!attempted.Add((action, candidate)) || _activeHotkeys.ContainsValue(candidate))
            {
                return false;
            }
            if (RegisterHotkey(action, candidate))
            {
                _activeHotkeys.Add(action, candidate);
                return true;
            }
            diagnostics.Add($"{action} {candidate}: {Marshal.GetLastWin32Error()}");
            return false;
        }
    }

    private bool TryChangeHotkeys(Dictionary<HotkeyAction, HotkeyBinding> choices, out string error)
    {
        if (choices.Count != HotkeyActions.Length ||
            HotkeyActions.Any(action => !choices.TryGetValue(action, out var key) || !key.IsValid) ||
            choices.Values.Distinct().Count() != choices.Count)
        {
            error = L.T("每项操作都需要不同的可用快捷键。", "Each action needs a different valid shortcut.");
            return false;
        }

        UnregisterHotkeys();
        _hotkeyHandle = Handle;
        foreach (var action in HotkeyActions)
        {
            var key = choices[action];
            if (!RegisterHotkey(action, key))
            {
                error = L.T($"快捷键 {key} 已被占用或被 Windows 保留。请选择其他按键。",
                    $"{key} is in use or reserved by Windows. Choose another shortcut.");
                UnregisterHotkeys();
                return false;
            }
            _activeHotkeys.Add(action, key);
        }

        var oldSettings = _settings.Hotkeys;
        _settings.Hotkeys = choices;
        if (!PersistSettings())
        {
            _settings.Hotkeys = oldSettings;
            UnregisterHotkeys();
            error = L.T("快捷键设置未能写入本地记忆。", "Could not save the shortcuts to local memory.");
            return false;
        }

        FinishRegisteringHotkeys([]);
        error = string.Empty;
        return true;
    }

    private bool RegisterHotkey(HotkeyAction action, HotkeyBinding binding) =>
        NativeMethods.RegisterHotKey(_hotkeyHandle, FirstHotkeyId + (int)action,
            (uint)binding.Modifiers | NativeMethods.MOD_NOREPEAT, (uint)binding.Key);

    private void FinishRegisteringHotkeys(List<string> diagnostics)
    {
        _recorder.ReservedHotkeys = _activeHotkeys.Values.ToArray();
        try
        {
            var lines = HotkeyActions.Select(action => $"{action}: {KeyLabel(action)}").Concat(diagnostics);
            var contents = string.Join(Environment.NewLine, lines) + Environment.NewLine;
            LocalMemory.WriteIfChanged(Path.Combine(LocalMemory.DataDirectory, "hotkeys.log"),
                System.Text.Encoding.UTF8.GetBytes(contents));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The shortcuts remain usable when the diagnostic file cannot be saved.
        }
        UpdateHotkeyLabels();
    }

    private void UnregisterHotkeys()
    {
        if (_hotkeyHandle == 0)
        {
            return;
        }
        foreach (var action in _activeHotkeys.Keys)
        {
            NativeMethods.UnregisterHotKey(_hotkeyHandle, FirstHotkeyId + (int)action);
        }
        _activeHotkeys.Clear();
        _hotkeyHandle = 0;
    }

    private void WarnAboutHotkeys()
    {
        var affected = HotkeyActions
            .Where(action => _activeHotkeys.GetValueOrDefault(action) !=
                (_settings.Hotkeys?.TryGetValue(action, out var requested) == true
                    ? requested : HotkeyBinding.Default(action)))
            .Select(action => $"{HotkeyDialog.ActionName(action)} {KeyLabel(action)}")
            .ToArray();
        if (affected.Length > 0)
        {
            ShowToast(L.T($"部分原快捷键不可用 · {string.Join(" · ", affected)}",
                $"Some preferred shortcuts are unavailable · {string.Join(" · ", affected)}"), 9);
        }
    }

    private void ShowHotkeySettings(Form owner)
    {
        using var dialog = new HotkeyDialog(_settings.Hotkeys, _activeHotkeys, TryChangeHotkeys);
        UnregisterHotkeys();
        try
        {
            dialog.ShowDialog(owner);
        }
        finally
        {
            if (!_closing && _hotkeyHandle == 0)
            {
                RegisterHotkeys();
            }
            RefreshShell();
        }
    }
}
