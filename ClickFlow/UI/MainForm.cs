using ClickFlow.Core;
using ClickFlow.UI.Controls;

namespace ClickFlow.UI;

internal sealed partial class MainForm : Form
{
    private static readonly int[] DelayValues = { 0, 3, 5 };
    private static readonly TimeSpan ToastDuration = TimeSpan.FromSeconds(4);

    private readonly MacroRecorder _recorder = new();
    private readonly MouseKeyboardPlayer _player = new();
    private readonly AutoClicker _autoClicker = new();
    private readonly InputGuard _inputGuard = new();
    private readonly AppSettings _settings;
    private readonly List<RecordingCard> _historyCards = new();
    private readonly System.Windows.Forms.Timer _uiTimer;
    private readonly ToolTip _toolTip = new();
    private readonly string? _initialFile;
    private readonly string? _memoryWarning;

    private MacroDocument? _recording;
    private MacroDocument? _unsavedRecording;
    private RecordingEntry? _selectedEntry;
    private CancellationTokenSource? _cts;
    private Task? _operationTask;
    private RunState _state = RunState.Idle;
    private AppMode _mode = AppMode.Macro;
    private StatusHud? _hud;
    private DateTime _toastUntil = DateTime.MinValue;
    private string? _toastText;
    private string _lastPillText = string.Empty;
    private bool? _lastUiIdle;
    private string _lastHudSignature = string.Empty;
    private string _lastFooterText = string.Empty;
    private float _pulse;
    private long _playbackPercent;
    private int _playbackLoop;
    private int _playbackLoops = 1;
    private bool _suppressUi;
    private bool _minimizedForRun;
    private bool _waitingForRelease;
    private bool _loaded;
    private bool _closing;
    private bool _closeAfterSave;
    private long _settingsSaveAt;
    private readonly BufferedGraphicsContext _backdropContext = new();
    private BufferedGraphics? _backdrop;
    private Size _backdropSize;

    public MainForm(string? initialFile = null, string? memoryWarning = null)
    {
        _initialFile = initialFile;
        _memoryWarning = memoryWarning;
        _settings = LocalMemory.LoadSettings();
        _uiTimer = new System.Windows.Forms.Timer { Interval = 80 };
        _uiTimer.Tick += UiTimer_Tick;
        L.SetLanguage(_settings.Language);
        Theme.ApplyFontScale((float)_settings.UiScale);
        Theme.Apply(Theme.Resolve(_settings.ThemeId, _settings.CustomThemeArgb));
        BuildUi();
        L.Apply(this);
        WireEvents();
        ApplySettingsToUi();

        _recorder.EventLimitReached += OnEventLimitReached;

        try
        {
            using var stream = typeof(MainForm).Assembly.GetManifestResourceStream("ClickFlow.app.ico");
            if (stream != null)
            {
                Icon = new Icon(stream);
            }
        }
        catch
        {
            // The embedded executable icon still applies if this fails.
        }

        UpdateUiEnabled();
        RefreshShell();
    }

    private enum RunState
    {
        Idle,
        Loading,
        Preparing,
        Recording,
        Saving,
        Playing,
        AutoClicking
    }

    private enum AppMode
    {
        Macro = 0,
        Auto = 1
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        WindowEffects.ApplyDarkChrome(this);
        RegisterHotkeys();
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var bounds = ClientRectangle;
        if (_closing || !Theme.HasGradient || bounds.Width < 2 || bounds.Height < 2)
        {
            base.OnPaintBackground(e);
            return;
        }

        if (_backdrop == null || _backdropSize != bounds.Size)
        {
            UpdateBackdrop();
            _backdropContext.MaximumBuffer = bounds.Size;
            _backdrop = _backdropContext.Allocate(e.Graphics, bounds);
            _backdropSize = bounds.Size;
            Theme.PaintBackdrop(_backdrop.Graphics, bounds);
        }

        // The target clips the device-sized background when transparent children repaint.
        _backdrop.Render(e.Graphics);
    }

    private void UpdateBackdrop()
    {
        _backdrop?.Dispose();
        _backdrop = null;
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        UnregisterHotkeys();
        base.OnHandleDestroyed(e);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (_loaded)
        {
            return;
        }

        _loaded = true;
        ClampToWorkingArea();
        CreatePageHandles(_autoPage);
        RunSafe(LoadInitialHistoryAsync);

        if (_settings.CheckUpdatesOnStartup)
        {
            _ = CheckUpdatesOnStartupAsync();
        }

        WarnAboutHotkeys();
        UpdateHotkeyLabels();
        RefreshShell();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (_state is RunState.Recording or RunState.Saving)
        {
            e.Cancel = true;
            _closeAfterSave = true;
            if (_state == RunState.Recording)
            {
                RunSafe(() => StopRecordingAsync());
            }
            return;
        }

        if (_unsavedRecording != null && !MessageDialog.Show(
            this,
            L.T("录制尚未保存", "Unsaved recording"),
            L.T("退出会丢失这次录制。返回后可点击录制卡片重试，或按 Ctrl+S 另存。",
                "Exiting will lose this recording. Return to retry from the recording card or press Ctrl+S to save as."),
            L.T("放弃录制并退出", "Discard and exit"),
            L.T("返回", "Go back"),
            danger: true))
        {
            e.Cancel = true;
            return;
        }

        _closing = true;
        _uiTimer.Stop();
        _cts?.Cancel();

        _inputGuard.Stop();

        try
        {
            _operationTask?.Wait(1200);
        }
        catch
        {
            // Best effort while shutting down.
        }

        CollectSettings();
        PersistSettings();
        _hud?.HideHud();
        base.OnFormClosing(e);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        UpdateBackdrop();
        _backdropContext.Dispose();
        _inputGuard.Dispose();
        _hud?.Dispose();
        _toolTip.Dispose();
        _recorder.Dispose();
        _uiTimer.Dispose();
        base.OnFormClosed(e);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == NativeMethods.WM_HOTKEY)
        {
            var id = m.WParam.ToInt32();
            var action = (HotkeyAction)(id - FirstHotkeyId);
            var data = (long)m.LParam;
            if (!_closing && m.HWnd == _hotkeyHandle && _activeHotkeys.TryGetValue(action, out var binding) &&
                binding.Key == ((data >> 16) & 0xffff) && (uint)binding.Modifiers == (data & 0x000f))
            {
                // Deliver stop immediately, without queuing a second callback behind UI work.
                if (action == HotkeyAction.Stop && CanStop) StopEverything();
                else if (NativeMethods.IsWindowEnabled(Handle)) BeginInvoke(() => HandleHotkey(id));
            }
            return;
        }

        base.WndProc(ref m);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape && _state == RunState.Idle && _historySearch.Focused &&
            _historySearch.TextLength > 0)
        {
            _historySearch.Clear();
            return true;
        }
        if (keyData == (Keys.Control | Keys.Tab) && _state == RunState.Idle)
        {
            SwitchMode(_mode == AppMode.Macro ? AppMode.Auto : AppMode.Macro);
            _nav.Focus();
            return true;
        }
        if (keyData == (Keys.Control | Keys.F) && _state == RunState.Idle)
        {
            SwitchMode(AppMode.Macro);
            _historySearch.Focus();
            _historySearch.SelectAll();
            return true;
        }

        if (keyData == (Keys.Control | Keys.O))
        {
            ImportMacroDialog();
            return true;
        }

        if (keyData == (Keys.Control | Keys.H))
        {
            ShowHelp();
            return true;
        }

        if (keyData == (Keys.Control | Keys.S) && _state == RunState.Idle && _unsavedRecording != null)
        {
            RunSafe(SavePendingRecordingAsAsync);
            return true;
        }

        if (keyData == Keys.Escape && CanStop)
        {
            StopEverything(this, new KeyEventArgs(Keys.Escape));
            return true;
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    private void HandleHotkey(int id)
    {
        var action = (HotkeyAction)(id - FirstHotkeyId);
        if (_closing || !_activeHotkeys.ContainsKey(action) || _state == RunState.Saving) return;
        if (CanStop && (action == HotkeyAction.Stop ||
            (_state == RunState.Loading && action == HotkeyAction.Play) ||
            (_state == RunState.Preparing && action is HotkeyAction.Record or HotkeyAction.Play or HotkeyAction.AutoClick)))
        {
            StopEverything();
            return;
        }
        if (_state == RunState.Loading || !NativeMethods.IsWindowEnabled(Handle)) return;

        switch (action)
        {
            case HotkeyAction.Record:
                if (_state == RunState.Recording)
                {
                    RunSafe(() => StopRecordingAsync());
                }
                else if (_state == RunState.Idle)
                {
                    RunSafe(ToggleRecordingAsync);
                }
                else
                {
                    ShowToast(L.T("请先停止当前操作", "Stop the current action first"), 2);
                }

                break;
            case HotkeyAction.Play:
                if (_state == RunState.Playing)
                {
                    StopEverything();
                }
                else if (_state == RunState.Idle)
                {
                    RunSafe(TogglePlaybackAsync);
                }
                else
                {
                    ShowToast(L.T("请先停止当前操作", "Stop the current action first"), 2);
                }

                break;
            case HotkeyAction.Stop:
                StopEverything();
                break;
            case HotkeyAction.AutoClick:
                if (_state is RunState.AutoClicking or RunState.Preparing)
                {
                    StopEverything();
                }
                else if (_state == RunState.Idle)
                {
                    SwitchMode(AppMode.Auto);
                    RunSafe(ToggleAutoAsync);
                }
                else
                {
                    ShowToast(L.T("请先停止当前操作", "Stop the current action first"), 2);
                }

                break;
            case HotkeyAction.Capture:
                if (_state == RunState.Idle)
                {
                    try { CaptureCursorPosition(switchToAuto: true); }
                    catch (Exception ex) { HandleError(ex); }
                }
                else
                {
                    ShowToast(L.T("录制或回放时无法修改连点坐标", "Cannot change click position while recording or playing"), 2);
                }

                break;
        }
    }

    private async void RunSafe(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            HandleError(ex);
        }
    }

    private bool CanStop => HasActiveAnimation || (_state == RunState.Loading && _cts != null);

    private bool HasActiveAnimation =>
        _state is RunState.Preparing or RunState.Recording or RunState.Playing or RunState.AutoClicking;

    private void UiTimer_Tick(object? sender, EventArgs e)
    {
        if (_settingsSaveAt != 0 && Environment.TickCount64 >= _settingsSaveAt)
        {
            PersistSettings();
        }

        if (_state == RunState.Recording && _recorder.Interrupted)
        {
            RunSafe(() => StopRecordingAsync(interrupted: true));
            return;
        }

        if (HasActiveAnimation)
        {
            _pulse = (_pulse + 0.06f) % 1f;
            _statusPill.PulsePhase = _pulse;
            if (_state == RunState.Recording && _mode == AppMode.Macro)
            {
                _recordCard.PulsePhase = _pulse;
            }

            RefreshShell();
        }

        if (_toastUntil != DateTime.MinValue && DateTime.Now >= _toastUntil)
        {
            _toastUntil = DateTime.MinValue;
            _toastText = null;
            UpdateFooter();
        }

        if (!HasActiveAnimation && _settingsSaveAt == 0 && _toastUntil == DateTime.MinValue)
        {
            _uiTimer.Stop();
        }
    }

    private void SetState(RunState state)
    {
        if (_state == state)
        {
            return;
        }

        _state = state;
        if (HasActiveAnimation)
        {
            _uiTimer.Start();
        }

        UpdateUiEnabled();
        RefreshShell();
    }

    private void RefreshShell()
    {
        var text = L.T("待机", "Idle");
        var dot = Theme.Green;
        var pulse = false;
        double? hudProgress = null;
        var hudText = string.Empty;

        switch (_state)
        {
            case RunState.Loading:
                text = L.T("正在读取录制", "Loading recordings");
                dot = Theme.Amber;
                break;
            case RunState.Saving:
                text = L.T("正在保存录制", "Saving recordings");
                dot = Theme.Amber;
                break;
            case RunState.Preparing:
                text = L.T("准备中", "Preparing");
                dot = Theme.Amber;
                pulse = true;
                if (_waitingForRelease)
                {
                    text = L.T("等待松键", "Release keys");
                    hudText = L.T("请松开快捷键和鼠标按键 · 3 秒后自动取消",
                        "Release shortcut and mouse buttons · cancels after 3 s");
                    break;
                }
                hudText = StopHotkeyAvailable
                    ? L.T($"准备开始 · {StopKeyLabel} 取消", $"Ready · {StopKeyLabel} cancel")
                    : L.T("准备开始 · 点击停止可取消", "Ready · Use Stop to cancel");
                break;
            case RunState.Recording:
                text = L.T("录制中 ", "Recording ") + Theme.FormatClock(_recorder.ElapsedMs);
                dot = Theme.Accent;
                pulse = true;
                hudText = L.T(
                    $"REC 录制中  {Theme.FormatClock(_recorder.ElapsedMs)}  ·  {StopHintForRecording()}",
                    $"REC  {Theme.FormatClock(_recorder.ElapsedMs)}  ·  {StopHintForRecording()}");
                break;
            case RunState.Playing:
                text = L.T($"回放中 {_playbackPercent}%", $"Playing {_playbackPercent}%");
                dot = Theme.Green;
                pulse = true;
                hudProgress = _playbackPercent / 100.0;
                hudText = L.T(
                    $"回放 {_playbackLoop}/{_playbackLoops} · {_playbackPercent}% · {PlaybackStopKeys} 停止",
                    $"Playing {_playbackLoop}/{_playbackLoops} · {_playbackPercent}% · {PlaybackStopKeys} to stop");
                break;
            case RunState.AutoClicking:
                text = L.T($"连点中 {_autoClicker.Count:N0}", $"Clicking {_autoClicker.Count:N0}");
                dot = Theme.Green;
                pulse = true;
                hudText = L.T(
                    $"连点中  {_autoClicker.Count:N0} 次  ·  {StopHintForAuto()}",
                    $"Clicking  {_autoClicker.Count:N0}  ·  {StopHintForAuto()}");
                break;
        }

        if (_lastPillText != text)
        {
            _lastPillText = text;
            _statusPill.Text = text;
        }

        _statusPill.DotColor = dot;
        _statusPill.Pulse = pulse;

        _autoPulse.SetProgress(_autoClicker.Count, _state == RunState.AutoClicking);
        UpdateHud(hudText, dot, hudProgress);
        UpdateFooter();
    }

    private void RefreshClickPlan()
    {
        var pairs = _autoClickType.SelectedIndex == 1;
        var interval = pairs ? AutoClicker.DoubleClickTiming(_autoInterval.Value).GroupInterval : _autoInterval.Value;
        var position = _autoPositionSeg.SelectedIndex == 0
            ? L.T("跟随鼠标", "Follow cursor") : $"({_autoX.Value}, {_autoY.Value})";
        _autoPulse.SetPlan(_autoCount.Value, interval, position,
            KeyNames.MouseName((MouseButtonKind)_autoButtonSeg.SelectedIndex), pairs);
        _toolTip.SetToolTip(_autoPulse, _autoPulse.AccessibleName);
    }

    private void UpdateHud(string text, Color dot, double? progress)
    {
        if (string.IsNullOrEmpty(text))
        {
            _hud?.HideHud();
            _lastHudSignature = string.Empty;
            return;
        }

        if (_hud == null)
        {
            _hud = new StatusHud();
            _hud.LocationChanged += RefreshPlaybackStopAreas;
            _hud.SizeChanged += RefreshPlaybackStopAreas;
        }
        _hud.ShowStopAction = _state == RunState.Playing;
        var signature = text + "|" + progress;
        if (_lastHudSignature != signature)
        {
            _lastHudSignature = signature;
            _hud.SetStatus(text, dot, progress);
        }

        _hud.SetPulse(_pulse);
    }

    private void UpdateFooter()
    {
        if (DateTime.Now < _toastUntil && !string.IsNullOrEmpty(_toastText))
        {
            SetFooterText(_toastText, Theme.TextSoft);
            return;
        }

        var text = _mode == AppMode.Macro
            ? L.T(
                $"{RecordKeyLabel} 录制 · {PlayKeyLabel} 回放 · {StopKeyLabel} 随时停止",
                $"{RecordKeyLabel} record · {PlayKeyLabel} play · {StopKeyLabel} stop")
            : L.T(
                $"{AutoKeyLabel} 开始连点 · {CaptureKeyLabel} 捕获坐标 · {StopKeyLabel} 随时停止",
                $"{AutoKeyLabel} auto click · {CaptureKeyLabel} pick position · {StopKeyLabel} stop");
        var color = Theme.Muted;

        if (_state == RunState.Recording)
        {
            text = L.T("正在录制 · ", "Recording · ") + StopHintForRecording();
            color = Theme.Muted;
        }
        else if (_state == RunState.Playing)
        {
            text = L.T(
                $"正在按原始时间轴回放 · 按 {PlaybackStopKeys} 或点击上方急停",
                $"Playing on the original timeline · press {PlaybackStopKeys} or click Stop above");
            color = Theme.Muted;
        }
        else if (_state == RunState.AutoClicking)
        {
            text = L.T("正在自动连点 · ", "Auto clicking · ") + StopHintForAuto();
            color = Theme.Muted;
        }

        if (_state == RunState.Idle && _activeHotkeys.Count != HotkeyActions.Length)
        {
            text = L.T("部分快捷键不可用，请在设置中检查", "Some shortcuts are unavailable. Check Settings.");
            color = Theme.Amber;
        }

        SetFooterText(text, color);
    }

    private void SetFooterText(string text, Color color)
    {
        if (_lastFooterText == text && _footerHint.ForeColor == color)
        {
            return;
        }

        _lastFooterText = text;
        _footerHint.Text = text;
        _footerHint.ForeColor = color;
        _toolTip.SetToolTip(_footerHint, text);
    }

    private void ShowToast(string text, double seconds = 3.5)
    {
        _toastText = text;
        _toastUntil = DateTime.Now.AddSeconds(seconds);
        SetFooterText(text, Theme.TextSoft);
        if (!_closing)
        {
            _uiTimer.Start();
        }
    }

    private void UpdateUiEnabled()
    {
        var idle = _state == RunState.Idle;
        var canStop = CanStop;
        _playButton.Enabled = idle && _selectedEntry != null;
        _stopButton.Enabled = canStop;
        _recordCard.Enabled = idle || _state == RunState.Recording;
        _importButton.Enabled = idle;
        _folderButton.Enabled = idle;
        UpdateHistoryControls();
        _settingsButton.Visible = _helpButton.Visible = !canStop;
        _headerStop.Visible = canStop;
        _clearSearch.Enabled = idle;
        _settingsButton.Enabled = idle;
        _nav.Enabled = idle;

        if (_lastUiIdle != idle)
        {
            _lastUiIdle = idle;
            foreach (var card in _historyCards)
            {
                card.Enabled = idle;
            }
        }

        _speedStepper.Enabled = idle;
        _delaySeg.Enabled = idle;
        _loopStepper.Enabled = idle;
        _recordMovesCheck.Enabled = idle;
        _restoreCursorCheck.Enabled = idle;

        _autoPositionSeg.Enabled = idle;
        _autoButtonSeg.Enabled = idle;
        _autoClickType.Enabled = idle;
        _autoPresetsButton.Enabled = idle;
        _autoX.Enabled = idle;
        _autoY.Enabled = idle;
        _autoInterval.Enabled = idle;
        _autoCount.Enabled = idle;
        _autoJitter.Enabled = idle;
        _captureButton.Enabled = idle;
        _autoStartButton.Enabled = idle && CanMinimizeSafely(RunState.AutoClicking);
        _autoStopButton.Enabled = canStop;

        UpdateCoordinateControls();
        var retry = _unsavedRecording != null && idle;
        var hint = retry ? L.T("Ctrl+S 另存", "Ctrl+S to save as")
            : _state == RunState.Recording ? StopHintForRecording()
            : _settings.StartDelaySeconds <= 0 ? L.T("立即开始", "Starts immediately")
            : L.T($"{_settings.StartDelaySeconds} 秒倒计时后开始", $"Starts after {_settings.StartDelaySeconds}s");
        _recordCard.SetAction(_state == RunState.Recording, retry, hint);
    }

    private void UpdateCoordinateControls()
    {
        var fixedPosition = _autoPositionSeg.SelectedIndex == 1;
        _autoX.Enabled = _state == RunState.Idle && fixedPosition;
        _autoY.Enabled = _state == RunState.Idle && fixedPosition;
    }

    private void ApplySettingsToUi()
    {
        _suppressUi = true;

        _speedStepper.Value = Math.Clamp(
            (int)Math.Round(_settings.PlaybackSpeed * 100),
            _speedStepper.Min,
            _speedStepper.Max);
        _delaySeg.SelectedIndex = Array.IndexOf(DelayValues, _settings.StartDelaySeconds) is var delayIndex and >= 0
            ? delayIndex
            : 1;
        _loopStepper.Value = Math.Clamp(_settings.LoopCount, 1, 999);
        _recordMovesCheck.Checked = _settings.RecordMouseMoves;
        _restoreCursorCheck.Checked = _settings.RestoreCursor;
        _recorder.RecordMouseMoves = _settings.RecordMouseMoves;

        ApplyAutoSettings();

        _suppressUi = false;
        UpdateCoordinateControls();
    }

    private void ApplyAutoSettings()
    {
        _autoPositionSeg.SelectedIndex = _settings.AutoUseCurrentPosition ? 0 : 1;
        _autoX.Value = Math.Clamp(_settings.AutoX, _autoX.Min, _autoX.Max);
        _autoY.Value = Math.Clamp(_settings.AutoY, _autoY.Min, _autoY.Max);
        _autoButtonSeg.SelectedIndex = (int)_settings.AutoButton;
        _autoInterval.Value = Math.Clamp(_settings.AutoIntervalMs, _autoInterval.Min, _autoInterval.Max);
        _autoCount.Value = Math.Clamp(_settings.AutoCount, _autoCount.Min, _autoCount.Max);
        _autoJitter.Value = Math.Clamp(_settings.AutoJitterPx, _autoJitter.Min, _autoJitter.Max);
        _autoClickType.SelectedIndex = _settings.AutoDoubleClick ? 1 : 0;
        RefreshClickPlan();
    }

    private void CollectSettings()
    {
        _settings.PlaybackSpeed = _speedStepper.Value / 100.0;
        _settings.LoopCount = _loopStepper.Value;
        _settings.RecordMouseMoves = _recordMovesCheck.Checked;
        _settings.RestoreCursor = _restoreCursorCheck.Checked;
        CollectAutoSettings();
    }

    private void CollectAutoSettings()
    {
        _settings.AutoUseCurrentPosition = _autoPositionSeg.SelectedIndex == 0;
        _settings.AutoX = _autoX.Value;
        _settings.AutoY = _autoY.Value;
        _settings.AutoButton = (MouseButtonKind)Math.Clamp(_autoButtonSeg.SelectedIndex, 0, 2);
        _settings.AutoIntervalMs = _autoInterval.Value;
        _settings.AutoCount = _autoCount.Value;
        _settings.AutoJitterPx = _autoJitter.Value;
        _settings.AutoDoubleClick = _autoClickType.SelectedIndex == 1;
    }

    private void ScheduleSettingsSave()
    {
        _settingsSaveAt = Environment.TickCount64 + 400;
        if (!_closing)
        {
            _uiTimer.Start();
        }
    }

    private bool PersistSettings()
    {
        _settingsSaveAt = 0;
        try
        {
            LocalMemory.SaveSettings(_settings);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (!_closing)
            {
                ShowToast(L.T("设置保存失败：", "Could not save settings: ") + ex.Message, 8);
            }
            return false;
        }
    }

    private void ClampToWorkingArea()
    {
        var area = Screen.FromControl(this).WorkingArea;
        var bounds = Bounds;

        if (bounds.Width > area.Width)
        {
            Width = area.Width;
        }

        if (bounds.Height > area.Height)
        {
            Height = area.Height;
        }

        bounds = Bounds;
        var x = Math.Clamp(bounds.X, area.Left, Math.Max(area.Left, area.Right - bounds.Width));
        var y = Math.Clamp(bounds.Y, area.Top, Math.Max(area.Top, area.Bottom - bounds.Height));
        if (x != bounds.X || y != bounds.Y)
        {
            Location = new Point(x, y);
        }
    }

    private string StopHintForRecording()
    {
        if (RecordHotkeyAvailable) return L.T($"{RecordKeyLabel} 停止", $"{RecordKeyLabel} stop");
        if (StopHotkeyAvailable) return L.T($"{StopKeyLabel} 停止", $"{StopKeyLabel} stop");
        return L.T("使用窗口按钮停止", "Use the window button to stop");
    }

    private string StopHintForAuto()
    {
        if (StopHotkeyAvailable) return L.T($"{StopKeyLabel} 停止", $"{StopKeyLabel} stop");
        if (AutoHotkeyAvailable) return L.T($"{AutoKeyLabel} 停止", $"{AutoKeyLabel} stop");
        return L.T("使用窗口按钮停止", "Use the window button to stop");
    }

    private void OnEventLimitReached()
    {
        if (!IsHandleCreated)
        {
            return;
        }

        BeginInvoke(new Action(() =>
        {
            if (_state != RunState.Recording)
            {
                return;
            }

            RunSafe(() => StopRecordingAsync(limitReached: true));
        }));
    }

    private void HandleError(Exception ex)
    {
        var logged = LocalErrorLog.TryWrite(ex);
        RestoreAfterRun();
        if (_closing)
        {
            return;
        }

        MessageDialog.Show(
            this,
            L.T("操作没有完成", "Action did not finish"),
            ex.Message,
            L.T("知道了", "OK"),
            danger: true);
        ShowToast(logged
            ? L.T("操作失败，详情已写入本地错误日志", "Action failed. Details were saved to the local error log.")
            : L.T("操作失败，无法写入本地错误日志", "Action failed. The local error log could not be written."), 5);
    }
}
