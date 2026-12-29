using ClickFlow.Core;
using ClickFlow.UI.Controls;

namespace ClickFlow.UI;

internal sealed partial class MainForm
{
    private void WireEvents()
    {
        LocationChanged += RefreshPlaybackStopAreas;
        SizeChanged += RefreshPlaybackStopAreas;
        _headerStop.LocationChanged += RefreshPlaybackStopAreas;
        _stopButton.LocationChanged += RefreshPlaybackStopAreas;
        _recordCard.Click += (sender, gesture) =>
        {
            if (_state == RunState.Recording) StopEverything(sender, gesture);
            else RunSafe(ToggleRecordingAsync);
        };
        _playButton.Click += (_, _) => RunSafe(TogglePlaybackAsync);
        _stopButton.Click += StopEverything;
        _nav.SelectedIndexChanged += (_, _) => OnNavigationChanged();
        _helpButton.Click += (_, _) => ShowHelp();
        _settingsButton.Click += (_, _) => ShowSettings();
        _importButton.Click += (_, _) => ImportMacroDialog();
        _folderButton.Click += (_, _) => RecordingLibrary.OpenFolder();
        _historyFlow.Resize += (_, _) => ResizeHistoryCards();
        _historySearch.TextChanged += (_, _) => FilterHistory();
        _historyEdit.Click += (_, _) =>
        {
            if (_selectedEntry is { } entry)
            {
                RunSafe(() => EditRecordingAsync(entry));
            }
        };
        _historyMore.Click += (_, _) => ShowHistoryMenu();
        _historyPrevious.Click += (_, _) => NavigateHistory(-1);
        _historyNext.Click += (_, _) => NavigateHistory(1);

        _speedStepper.ValueChanged += (_, _) =>
        {
            if (_suppressUi)
            {
                return;
            }

            _settings.PlaybackSpeed = _speedStepper.Value / 100.0;
            ScheduleSettingsSave();
            ShowToast(L.T(
                $"回放速度：{_settings.PlaybackSpeed:0.##}×",
                $"Playback speed: {_settings.PlaybackSpeed:0.##}×"), 1.6);
        };
        _delaySeg.SelectedIndexChanged += (_, _) =>
        {
            if (_suppressUi)
            {
                return;
            }

            _settings.StartDelaySeconds = DelayValues[Math.Clamp(_delaySeg.SelectedIndex, 0, DelayValues.Length - 1)];
            ScheduleSettingsSave();
            UpdateUiEnabled();
        };
        _loopStepper.ValueChanged += (_, _) =>
        {
            if (!_suppressUi)
            {
                _settings.LoopCount = _loopStepper.Value;
                ScheduleSettingsSave();
            }
        };
        _recordMovesCheck.CheckedChanged += (_, _) =>
        {
            if (_suppressUi)
            {
                return;
            }

            _settings.RecordMouseMoves = _recordMovesCheck.Checked;
            _recorder.RecordMouseMoves = _recordMovesCheck.Checked;
            ScheduleSettingsSave();
        };
        _restoreCursorCheck.CheckedChanged += (_, _) =>
        {
            if (!_suppressUi)
            {
                _settings.RestoreCursor = _restoreCursorCheck.Checked;
                ScheduleSettingsSave();
            }
        };

        _autoPositionSeg.SelectedIndexChanged += (_, _) =>
        {
            if (_suppressUi)
            {
                return;
            }

            _settings.AutoUseCurrentPosition = _autoPositionSeg.SelectedIndex == 0;
            AutoSettingChanged();
            UpdateCoordinateControls();
        };
        _autoButtonSeg.SelectedIndexChanged += (_, _) =>
        {
            if (!_suppressUi)
            {
                _settings.AutoButton = (MouseButtonKind)Math.Clamp(_autoButtonSeg.SelectedIndex, 0, 2);
                AutoSettingChanged();
            }
        };
        _autoX.ValueChanged += (_, _) => AutoSettingChanged();
        _autoY.ValueChanged += (_, _) => AutoSettingChanged();
        _autoInterval.ValueChanged += (_, _) => AutoSettingChanged();
        _autoCount.ValueChanged += (_, _) => AutoSettingChanged();
        _autoJitter.ValueChanged += (_, _) => AutoSettingChanged();
        _autoClickType.SelectedIndexChanged += (_, _) =>
        {
            AutoSettingChanged();
        };
        _autoPresetsButton.Click += (_, _) => ManageAutoPresets();
        _captureButton.Click += (_, _) => RunSafe(PickPositionAsync);
        _autoStartButton.Click += (_, _) => RunSafe(ToggleAutoAsync);
        _autoStopButton.Click += StopEverything;

        DragEnter += OnFileDragEnter;
        DragDrop += OnFileDragDrop;

        _toolTip.SetToolTip(_helpButton, L.T("使用帮助 (Ctrl+H)", "Help (Ctrl+H)"));
        _toolTip.SetToolTip(_settingsButton, L.T("设置", "Settings"));
        _toolTip.SetToolTip(_importButton, L.T("把外部 .cfmacro 导入录制历史 (Ctrl+O)", "Import an external .cfmacro (Ctrl+O)"));
        _toolTip.SetToolTip(_folderButton, L.T("打开录制文件所在文件夹", "Open the recordings folder"));
        _toolTip.SetToolTip(_speedStepper, L.T("每次 ±0.25×；也可以点击数字直接输入", "Steps by 0.25×; click the number to type"));
        _toolTip.SetToolTip(_loopStepper, L.T("点击数字直接输入循环次数，范围 1–999", "Click the number to type loops (1–999)"));
    }

    private void UpdateHotkeyLabels()
    {
        if (_recordCard == null)
        {
            return;
        }

        _recordCard.Hotkey = RecordHotkeyAvailable ? RecordKeyLabel : string.Empty;
        _playButton.Hotkey = PlayHotkeyAvailable ? PlayKeyLabel : string.Empty;
        _stopButton.Hotkey = StopHotkeyAvailable ? StopKeyLabel : string.Empty;
        _autoStartButton.Hotkey = AutoHotkeyAvailable ? AutoKeyLabel : string.Empty;
        _autoStopButton.Hotkey = StopHotkeyAvailable ? StopKeyLabel : string.Empty;

        _captureHintLabel.Text = _activeHotkeys.ContainsKey(HotkeyAction.Capture)
            ? L.T($"{CaptureKeyLabel} 取坐标", $"{CaptureKeyLabel} pick")
            : L.T("取坐标", "Pick");
        var safeAuto = CanMinimizeSafely(RunState.AutoClicking);
        _autoStartButton.Enabled = _state == RunState.Idle && safeAuto;
        _autoFooterHint.ForeColor = safeAuto ? Theme.Muted : Theme.Amber;
        _autoFooterHint.Text = safeAuto
            ? L.T($"短暂准备后开始连点 · {StopHintForAuto()}", $"Starts after a short delay · {StopHintForAuto()}")
            : L.T("连点已禁用，请在设置中更改急停或连点快捷键。", "Change Stop or Auto click in Settings to enable clicks.");
        _autoStartButton.AccessibleDescription = _autoFooterHint.Text;
        _toolTip.SetToolTip(_autoStartButton, _autoFooterHint.Text);
        UpdateHistoryEmptyText();

        static string WithKey(FlatButton button, string text) =>
            button.Hotkey.Length == 0 ? text : $"{text} ({button.Hotkey})";
        _toolTip.SetToolTip(_recordCard, WithKey(_recordCard, L.T("开始或停止录制", "Start or stop recording")));
        _toolTip.SetToolTip(_playButton, WithKey(_playButton, L.T("回放选中的录制", "Replay the selected recording")));
        _toolTip.SetToolTip(_stopButton, WithKey(_stopButton, L.T("立即停止录制、回放或连点", "Stop recording, playback or auto click")));
        _toolTip.SetToolTip(_captureButton, _activeHotkeys.ContainsKey(HotkeyAction.Capture)
            ? L.T($"3 秒后取坐标，也可以按 {CaptureKeyLabel} 立即拾取", $"Pick after 3 seconds or press {CaptureKeyLabel} now")
            : L.T("3 秒后取坐标", "Pick after 3 seconds"));

        UpdateFooter();
    }

    private void AutoSettingChanged()
    {
        if (_suppressUi)
        {
            return;
        }

        _settings.AutoX = _autoX.Value;
        _settings.AutoY = _autoY.Value;
        _settings.AutoIntervalMs = _autoInterval.Value;
        _settings.AutoCount = _autoCount.Value;
        _settings.AutoJitterPx = _autoJitter.Value;
        _settings.AutoDoubleClick = _autoClickType.SelectedIndex == 1;
        _autoClicker.ResetCount();
        RefreshClickPlan();
        ScheduleSettingsSave();
        RefreshShell();
    }

    private void OnNavigationChanged()
    {
        if (_suppressUi)
        {
            return;
        }

        var requested = (AppMode)Math.Clamp(_nav.SelectedIndex, 0, 1);
        if (_state != RunState.Idle)
        {
            _suppressUi = true;
            _nav.SelectedIndex = (int)_mode;
            _suppressUi = false;
            ShowToast(L.T("请先停止正在进行的操作", "Stop the running action first"), 2);
            return;
        }

        SetMode(requested);
    }

    private void SwitchMode(AppMode mode)
    {
        if (_state != RunState.Idle)
        {
            ShowToast(L.T("请先停止正在进行的操作", "Stop the running action first"), 2);
            return;
        }

        SetMode(mode);
    }

    private void SetMode(AppMode mode)
    {
        if (_mode == mode)
        {
            return;
        }

        var previous = _mode == AppMode.Macro ? _macroPage : _autoPage;
        var next = mode == AppMode.Macro ? _macroPage : _autoPage;
        _mode = mode;
        _nav.SelectedIndex = (int)mode;
        _pageHost.SuspendLayout();
        try
        {
            previous.Hide();
            next.Show();
        }
        finally
        {
            _pageHost.ResumeLayout(false);
        }

        UpdateFooter();
    }

    private async Task ToggleRecordingAsync()
    {
        if (_state == RunState.Recording)
        {
            await StopRecordingAsync();
            return;
        }

        if (_state != RunState.Idle)
        {
            ShowToast(L.T("请先停止当前操作", "Stop the current action first"), 2);
            return;
        }

        if (_unsavedRecording != null)
        {
            await ArchivePendingRecordingAsync();
            return;
        }

        await StartRecordingAsync();
    }

    private async Task StartRecordingAsync()
    {
        _cts = new CancellationTokenSource();
        var wasForeground = IsOurAppForeground();
        SetState(RunState.Preparing);
        try
        {
            var proceed = await CountdownOverlay.RunAsync(
                this,
                _settings.StartDelaySeconds,
                L.T("准备录制", "Preparing to record"),
                Theme.Accent,
                _cts.Token);

            if (!proceed)
            {
                return;
            }

            await PrepareForRunAsync(RunState.Recording, wasForeground, _cts.Token);
            _cts.Token.ThrowIfCancellationRequested();

            _recording = BuildDocument();

            _recorder.RecordMouseMoves = _recordMovesCheck.Checked;
            if (!_recorder.Start(out var error))
            {
                RestoreAfterRun();
                MessageDialog.Show(
                    this,
                    L.T("无法开始录制", "Cannot start recording"),
                    L.T(
                        error + "\n\n请确认系统允许轻录监听全局输入。",
                        error + "\n\nMake sure the system allows ClickFlow to monitor global input."),
                    L.T("知道了", "OK"),
                    danger: true);
                return;
            }

            SetState(RunState.Recording);
            _cts.Dispose();
            _cts = null;
            ShowToast(L.T("录制已开始 · ", "Recording · ") + StopHintForRecording(), 2.5);
        }
        catch (OperationCanceledException)
        {
            ShowToast(L.T("已取消录制", "Recording cancelled"), 2);
        }
        catch (Exception ex)
        {
            HandleError(ex);
        }
        finally
        {
            if (_state != RunState.Recording)
            {
                _cts?.Dispose();
                _cts = null;
                SetState(RunState.Idle);
                RestoreAfterRun();
            }
        }
    }

    private async Task StopRecordingAsync(bool limitReached = false, bool interrupted = false,
        Rectangle? stopButton = null, int stopKey = 0)
    {
        if (_state != RunState.Recording)
        {
            return;
        }

        var events = _recorder.Stop();
        MacroRecorder.TrimStopGesture(events, stopButton, stopKey);
        var recording = _recording ?? BuildDocument();
        _recording = null;
        if (events.Count == 0)
        {
            ShowToast(interrupted
                ? L.T("输入监听中断，未录到操作。", "Input monitoring ended before any action was recorded.")
                : L.T("没有录到操作，请再试一次", "No input captured. Try again."), 3.5);
            FinishSaving();
            return;
        }

        recording.Events = events;
        _unsavedRecording = recording;
        await ArchivePendingRecordingAsync(limitReached, interrupted);
    }

    private async Task ArchivePendingRecordingAsync(bool limitReached = false, bool interrupted = false)
    {
        if (_unsavedRecording is not { } recording)
        {
            return;
        }

        SetState(RunState.Saving);
        try
        {
            var entry = await Task.Run(() => RecordingLibrary.Add(recording));
            _unsavedRecording = null;
            RefreshHistory(RecordingLibrary.All, entry.FileName);
            var duration = Theme.FormatDuration(entry.DurationMs);
            ShowToast(interrupted
                ? L.T("输入监听中断，已保存此前录到的操作。", "Monitoring was interrupted. Earlier actions were saved.")
                : limitReached
                ? L.T("已达到 20 万事件上限，录制已保存", "200k event limit reached. Recording saved.")
                : L.T($"录制已保存 · {entry.ActionCount} 个操作 · {duration}",
                      $"Saved · {entry.ActionCount} actions · {duration}"), 5);
        }
        catch (Exception ex) when (_unsavedRecording != null)
        {
            ShowToast(L.T("录制暂未保存，点击录制卡片重试或按 Ctrl+S 另存。 ",
                          "Recording is unsaved. Click the recording card to retry or press Ctrl+S to save as. ") +
                      ex.Message, 12);
        }
        finally
        {
            FinishSaving();
        }
    }

    private async Task SavePendingRecordingAsAsync()
    {
        if (_unsavedRecording is not { } recording)
        {
            return;
        }

        SetState(RunState.Saving);
        try
        {
            using var dialog = new SaveFileDialog
            {
                Title = L.T("另存录制", "Save recording as"),
                Filter = L.T("轻录录制 (*.cfmacro)|*.cfmacro", "ClickFlow recording (*.cfmacro)|*.cfmacro"),
                DefaultExt = MacroStore.Extension,
                FileName = $"ClickFlow-{DateTime.Now:yyyyMMdd-HHmmss}{MacroStore.Extension}",
                OverwritePrompt = true
            };
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                var path = dialog.FileName;
                await Task.Run(() => MacroStore.Save(path, recording));
                _unsavedRecording = null;
                ShowToast(L.T("录制已另存为本地文件", "Recording saved to file"), 5);
            }
        }
        catch (Exception ex)
        {
            ShowToast(L.T("另存失败：", "Could not save recording: ") + ex.Message, 8);
        }
        finally
        {
            FinishSaving();
        }
    }

    private void FinishSaving()
    {
        SetState(RunState.Idle);
        RestoreAfterRun();
        if (_closeAfterSave)
        {
            _closeAfterSave = false;
            if (_unsavedRecording == null)
            {
                BeginInvoke(new Action(Close));
            }
        }
    }

    private async Task TogglePlaybackAsync()
    {
        if (_state == RunState.Playing)
        {
            StopEverything();
            return;
        }

        if (_state != RunState.Idle)
        {
            ShowToast(L.T("请先停止当前操作", "Stop the current action first"), 2);
            return;
        }

        if (_selectedEntry == null)
        {
            ShowToast(L.T(
                $"请先在右侧选中一条录制，再按 {PlayKeyLabel} 回放",
                $"Select a recording on the right, then press {PlayKeyLabel} to replay"), 3);
            return;
        }

        await PlayEntryAsync(_selectedEntry);
    }

    private Task PlayEntryAsync(RecordingEntry entry) => PlayMacroAsync(entry, null);

    private async Task PlayMacroAsync(RecordingEntry entry, MacroDocument? trial)
    {
        using var playbackCancellation = new CancellationTokenSource();
        _cts = playbackCancellation;
        var wasForeground = IsOurAppForeground();
        SetState(RunState.Loading);

        try
        {
            var displays = GetDisplayAreas();
            var virtualSize = SystemInformation.VirtualScreen.Size;
            var token = playbackCancellation.Token;
            var (document, displayStatus) = await Task.Run(async () =>
            {
                var macro = trial ?? await RecordingLibrary.LoadDocumentAsync(entry, token).ConfigureAwait(false);
                return (macro, macro.TargetWindow == null
                    ? CheckPlaybackDisplays(macro, displays, virtualSize, token)
                    : PlaybackDisplayStatus.Match);
            }, token);
            token.ThrowIfCancellationRequested();
            if (_closing || !ConfirmPlaybackDisplays(displayStatus))
            {
                return;
            }

            token.ThrowIfCancellationRequested();
            SetState(RunState.Preparing);
            var proceed = await CountdownOverlay.RunAsync(
                this,
                trial == null ? _settings.StartDelaySeconds : Math.Max(3, _settings.StartDelaySeconds),
                L.T("准备回放", "Preparing playback"),
                Theme.Green,
                playbackCancellation.Token);
            if (!proceed)
            {
                return;
            }

            token.ThrowIfCancellationRequested();
            nint initialWindow = 0;
            if (document.TargetWindow is { } target && document.Events[0].Kind != MacroEventKind.WaitForWindow)
            {
                try
                {
                    initialWindow = WindowPlayback.Resolve(target, token);
                }
                catch (InvalidOperationException ex)
                {
                    throw new InvalidOperationException(L.T($"回放停在第 1 步。{ex.Message}",
                        $"Playback stopped at step 1. {ex.Message}"), ex);
                }
            }
            await PrepareForRunAsync(RunState.Playing, wasForeground, token);
            if (!await WaitForInputReleaseAsync(HotkeyAction.Play, token)) return;

            _playbackPercent = 0;
            _playbackLoop = 1;
            _playbackLoops = trial == null ? Math.Clamp(_loopStepper.Value, 1, 999) : 1;
            SetState(RunState.Playing);
            RefreshShell();

            if (!StartPlaybackInputGuard(playbackCancellation, out var guardError))
            {
                throw new InvalidOperationException(L.T(
                    guardError + "\n\n为避免回放被手动输入干扰，本次回放已取消。",
                    guardError + "\n\nPlayback was cancelled to avoid interference from manual input."));
            }

            var options = new PlaybackOptions
            {
                Speed = _settings.PlaybackSpeed,
                Loops = _playbackLoops,
                RestoreCursor = _restoreCursorCheck.Checked,
                LoopGapMs = 260
            };
            var progress = new Progress<PlaybackProgress>(OnPlaybackProgress);
            _operationTask = _player.PlayAsync(document, options, progress, playbackCancellation.Token, initialWindow);
            ShowToast(L.T(
                $"回放中 · 按 {PlaybackStopKeys} 或点击上方急停",
                $"Playing · press {PlaybackStopKeys} or click Stop above"), 2.5);
            await _operationTask;

            if (!_closing && _state == RunState.Playing)
            {
                ShowToast(L.T(
                    $"回放完成 · 共 {_playbackLoops} 轮",
                    $"Playback complete · {_playbackLoops} loops"), 3.5);
            }
        }
        catch (OperationCanceledException)
        {
            _inputGuard.Stop();
            if (!_closing)
            {
                ShowToast(L.T("回放已停止", "Playback stopped"), 2.5);
            }
        }
        catch (Exception ex)
        {
            _inputGuard.Stop();
            HandleError(ex);
        }
        finally
        {
            _inputGuard.Stop();
            _operationTask = null;
            _cts = null;
            if (!_closing)
            {
                SetState(RunState.Idle);
                RestoreAfterRun();
            }
        }
    }

    private void RefreshPlaybackStopAreas(object? sender, EventArgs e)
    {
        if (!_closing && _inputGuard.IsRunning) _inputGuard.UpdateStopAreas(PlaybackStopAreas());
    }

    private List<Rectangle> PlaybackStopAreas()
    {
        var areas = new List<Rectangle>(3);
        if (_hud != null && _hud.Visible)
        {
            areas.Add(_hud.Bounds);
        }

        if (_headerStop.Visible && WindowState != FormWindowState.Minimized)
        {
            areas.Add(_headerStop.RectangleToScreen(_headerStop.ClientRectangle));
        }
        if (_stopButton.Visible && WindowState != FormWindowState.Minimized)
        {
            areas.Add(_stopButton.RectangleToScreen(_stopButton.ClientRectangle));
        }

        return areas;
    }

    private bool StartPlaybackInputGuard(CancellationTokenSource cancellation, out string error)
    {
        return _inputGuard.Start(
            PlaybackStopAreas(), () => _player.IsPointerDown, () => _ = cancellation.CancelAsync(),
            _activeHotkeys.GetValueOrDefault(HotkeyAction.Stop),
            _activeHotkeys.GetValueOrDefault(HotkeyAction.Play), out error);
    }

    private void OnPlaybackProgress(PlaybackProgress progress)
    {
        if (_state != RunState.Playing)
        {
            return;
        }

        _playbackPercent = (long)Math.Round(progress.Percent);
        _playbackLoop = progress.Loop;
        _playbackLoops = progress.Loops;
        RefreshShell();
    }

    private async Task ToggleAutoAsync()
    {
        if (_state == RunState.AutoClicking)
        {
            StopEverything();
            return;
        }

        if (_state != RunState.Idle)
        {
            ShowToast(L.T("请先停止当前操作", "Stop the current action first"), 2);
            return;
        }

        var options = BuildAutoOptions();
        _cts = new CancellationTokenSource();
        SetState(RunState.Preparing);

        try
        {
            var foreground = IsOurAppForeground();
            var canMinimize = CanMinimizeSafely(RunState.AutoClicking);

            if (!canMinimize)
            {
                ShowToast(L.T("没有可用的全局停止键，请先在设置中更改急停或连点快捷键。",
                    "No global stop key is available. Change the Stop or Auto click shortcut in Settings."), 7);
                return;
            }

            if (!options.UseCurrentPosition && !InputInjector.Instance.IsOnScreen(new Point(options.X, options.Y)))
            {
                ShowToast(L.T("固定坐标不在当前显示器范围内，请重新取坐标。",
                    "The fixed point is outside your displays. Pick a new position."), 5);
                return;
            }

            if (foreground)
            {
                _minimizedForRun = true;
                WindowState = FormWindowState.Minimized;
            }

            ShowToast(L.T("连点准备中 · ", "Preparing auto click · ") + StopHintForAuto(), 2);
            await Task.Delay(foreground ? 700 : 220, _cts.Token);
            if (!await WaitForInputReleaseAsync(HotkeyAction.AutoClick, _cts.Token)) return;

            _autoClicker.ResetCount();
            RefreshClickPlan();
            SetState(RunState.AutoClicking);
            _operationTask = _autoClicker.RunAsync(options, null, _cts.Token);
            await _operationTask;

            if (_state == RunState.AutoClicking)
            {
                var count = _autoClicker.Count;
                ShowToast(
                    count > 0
                        ? options.DoubleClick
                            ? L.T($"连点完成 · {count:N0} 组双击", $"Complete · {count:N0} double clicks")
                            : L.T($"连点完成 · {count:N0} 次", $"Auto click complete · {count:N0}")
                        : L.T("连点已结束", "Auto click finished"),
                    3);
            }
        }
        catch (OperationCanceledException)
        {
            ShowToast(L.T("连点已停止", "Auto click stopped"), 2.5);
        }
        catch (Exception ex)
        {
            HandleError(ex);
        }
        finally
        {
            _operationTask = null;
            _cts?.Dispose();
            _cts = null;
            if (_state != RunState.Idle)
            {
                SetState(RunState.Idle);
            }

            RestoreAfterRun();
        }
    }

    private AutoClickOptions BuildAutoOptions()
    {
        CollectAutoSettings();

        return new AutoClickOptions
        {
            UseCurrentPosition = _settings.AutoUseCurrentPosition,
            X = _settings.AutoX,
            Y = _settings.AutoY,
            Button = _settings.AutoButton,
            IntervalMs = _settings.AutoIntervalMs,
            ClickCount = _settings.AutoCount,
            JitterPx = _settings.AutoJitterPx,
            DoubleClick = _settings.AutoDoubleClick
        };
    }

    private void StopEverything(object? sender = null, EventArgs? gesture = null)
    {
        switch (_state)
        {
            case RunState.Recording:
                Rectangle? stopButton = sender is Control button && gesture is MouseEventArgs
                    ? button.RectangleToScreen(button.ClientRectangle) : null;
                var stopKey = gesture is KeyEventArgs key ? (int)key.KeyCode : 0;
                RunSafe(() => StopRecordingAsync(stopButton: stopButton, stopKey: stopKey));
                return;
            case RunState.Idle:
                ShowToast(L.T("当前没有进行中的操作", "Nothing is running"), 1.6);
                return;
            case RunState.Loading when _cts != null:
            case RunState.Preparing:
            case RunState.Playing:
            case RunState.AutoClicking:
                if (_cts != null)
                {
                    _cts.Cancel();
                    ShowToast(L.T("正在停止…", "Stopping…"), 1.8);
                }
                else
                {
                    SetState(RunState.Idle);
                    RestoreAfterRun();
                }

                return;
        }
    }

    private async Task PickPositionAsync()
    {
        if (_state != RunState.Idle) return;
        using var cancel = new CancellationTokenSource();
        _cts = cancel;
        SetState(RunState.Preparing);
        bool picked;
        try
        {
            picked = await CountdownOverlay.RunAsync(this, 3,
                L.T("将鼠标移到目标位置", "Move to your target"), Theme.Blue, cancel.Token);
        }
        finally
        {
            _cts = null;
            if (!_closing) SetState(RunState.Idle);
        }
        if (_closing) return;
        if (picked && !cancel.IsCancellationRequested) CaptureCursorPosition(switchToAuto: false);
        else ShowToast(L.T("已取消取坐标", "Position capture cancelled"));
    }

    private void CaptureCursorPosition(bool switchToAuto)
    {
        if (_state != RunState.Idle)
        {
            ShowToast(L.T("请先停止当前操作", "Stop the current action first"), 2);
            return;
        }

        var point = InputInjector.Instance.GetCursorPosition();
        _suppressUi = true;
        _autoPositionSeg.SelectedIndex = 1;
        _autoX.Value = Math.Clamp(point.X, _autoX.Min, _autoX.Max);
        _autoY.Value = Math.Clamp(point.Y, _autoY.Min, _autoY.Max);
        _suppressUi = false;

        _settings.AutoUseCurrentPosition = false;
        AutoSettingChanged();
        UpdateCoordinateControls();

        if (switchToAuto)
        {
            SwitchMode(AppMode.Auto);
        }

        RefreshShell();
        ShowToast(L.T(
            $"已捕获坐标 ({_autoX.Value}, {_autoY.Value})",
            $"Captured position ({_autoX.Value}, {_autoY.Value})"), 2.5);
    }

    // A global shortcut may still be down when there is no countdown. Installing the
    // guard now would swallow its physical key-up, and SendInput inherits modifier state.
    private async Task<bool> WaitForInputReleaseAsync(HotkeyAction action, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var key = _activeHotkeys.GetValueOrDefault(action).Key;
        if (!InputGuard.HasHeldTrigger(key)) return true;

        _waitingForRelease = true;
        RefreshShell();
        var started = Environment.TickCount64;
        try
        {
            do
            {
                if (Environment.TickCount64 - started >= 3000)
                {
                    ShowToast(L.T("启动已取消。请松开快捷键和鼠标按键后重试。",
                        "Start cancelled. Release the shortcut and mouse buttons, then try again."), 5);
                    return false;
                }
                await Task.Delay(20, token);
                token.ThrowIfCancellationRequested();
            } while (InputGuard.HasHeldTrigger(key));
            return true;
        }
        finally
        {
            _waitingForRelease = false;
        }
    }

    private async Task PrepareForRunAsync(
        RunState intended,
        bool wasForeground,
        CancellationToken cancellationToken)
    {
        if (!wasForeground && !IsOurAppForeground())
        {
            return;
        }

        if (!CanMinimizeSafely(intended))
        {
            ShowToast(L.T(
                "全局停止快捷键被占用，本次不会自动最小化",
                "Global stop hotkey is occupied; the window will not minimize"), 3);
            return;
        }

        _minimizedForRun = true;
        WindowState = FormWindowState.Minimized;
        await Task.Delay(320, cancellationToken);
    }

    private void RestoreAfterRun()
    {
        if (!_minimizedForRun)
        {
            return;
        }

        _minimizedForRun = false;
        if (_closing || IsDisposed)
        {
            return;
        }

        WindowState = FormWindowState.Normal;
        Show();
        Activate();
        NativeMethods.SetForegroundWindow(Handle);
    }

    private bool CanMinimizeSafely(RunState intended)
    {
        if (StopHotkeyAvailable)
        {
            return true;
        }

        return intended switch
        {
            RunState.Recording => RecordHotkeyAvailable,
            RunState.Playing => PlayHotkeyAvailable,
            RunState.AutoClicking => AutoHotkeyAvailable,
            _ => false
        };
    }

    private bool IsOurAppForeground()
    {
        return NativeMethods.GetForegroundWindow() == Handle || ContainsFocus;
    }

    private static MacroDocument BuildDocument()
    {
        var screen = SystemInformation.VirtualScreen;
        var title = GetForegroundWindowTitle();
        var name = string.IsNullOrWhiteSpace(title)
            ? L.T(
                $"录制 {DateTime.Now:MM-dd HH:mm}",
                $"Recording {DateTime.Now:MM-dd HH:mm}")
            : title;

        return new MacroDocument
        {
            Name = name,
            RecordedWindow = WindowPlayback.CaptureForeground(),
            CreatedUtc = DateTime.UtcNow,
            AppVersion = UpdateChecker.CurrentVersion,
            ScreenWidth = screen.Width,
            ScreenHeight = screen.Height,
            Displays = GetDisplayAreas()
        };
    }

    private enum PlaybackDisplayStatus
    {
        Match,
        Changed,
        Offscreen
    }

    private static DisplayArea[] GetDisplayAreas() =>
        Screen.AllScreens.Select(screen =>
        {
            var bounds = screen.Bounds;
            return new DisplayArea(bounds.X, bounds.Y, bounds.Width, bounds.Height);
        }).ToArray();

    private static PlaybackDisplayStatus CheckPlaybackDisplays(
        MacroDocument document, DisplayArea[] displays, Size virtualSize, CancellationToken token)
    {
        var bounds = displays.Select(area => new Rectangle(area.X, area.Y, area.Width, area.Height)).ToArray();
        var hasPointerEvents = false;
        foreach (var evt in document.Events)
        {
            token.ThrowIfCancellationRequested();
            if (!evt.IsPointer)
            {
                continue;
            }

            hasPointerEvents = true;
            var onScreen = false;
            foreach (var area in bounds)
            {
                if (!area.Contains(evt.X, evt.Y)) continue;
                onScreen = true;
                break;
            }
            if (!onScreen)
            {
                return PlaybackDisplayStatus.Offscreen;
            }
        }

        if (!hasPointerEvents)
        {
            return PlaybackDisplayStatus.Match;
        }

        var changed = document.Displays is { Length: > 0 }
            ? !displays.ToHashSet().SetEquals(document.Displays)
            : document.ScreenWidth > 0 && document.ScreenHeight > 0 &&
              (document.ScreenWidth != virtualSize.Width || document.ScreenHeight != virtualSize.Height);
        return changed ? PlaybackDisplayStatus.Changed : PlaybackDisplayStatus.Match;
    }

    private bool ConfirmPlaybackDisplays(PlaybackDisplayStatus status)
    {
        if (status == PlaybackDisplayStatus.Match)
        {
            return true;
        }

        if (status == PlaybackDisplayStatus.Offscreen)
        {
            MessageDialog.Show(
                this,
                L.T("录制坐标超出屏幕", "Recorded points are off-screen"),
                L.T("请恢复录制时的显示器布局后再回放。", "Restore the display layout used for recording before replaying."),
                L.T("知道了", "OK"),
                danger: true);
            return false;
        }

        return MessageDialog.Show(
            this,
            L.T("显示器布局已变化", "Display layout has changed"),
            L.T("继续会按原始坐标回放。请确认目标窗口和位置。", "Replay will use the original coordinates. Check the target window and position."),
            L.T("继续回放", "Replay"),
            L.T("取消", "Cancel"),
            danger: true);
    }

    private static string GetForegroundWindowTitle()
    {
        try
        {
            var handle = NativeMethods.GetForegroundWindow();
            if (handle == IntPtr.Zero)
            {
                return string.Empty;
            }

            var length = NativeMethods.GetWindowTextLength(handle);
            if (length <= 0)
            {
                return string.Empty;
            }

            var builder = new System.Text.StringBuilder(length + 2);
            NativeMethods.GetWindowText(handle, builder, builder.Capacity);
            var title = builder.ToString().Trim();
            if (title.Length == 0 ||
                title.Equals("轻录 ClickFlow", StringComparison.OrdinalIgnoreCase) ||
                title.Equals("ClickFlow", StringComparison.OrdinalIgnoreCase) ||
                title.Equals("Program Manager", StringComparison.OrdinalIgnoreCase))
            {
                return string.Empty;
            }

            return title.Length <= 80 ? title : title[..77] + "…";
        }
        catch
        {
            return string.Empty;
        }
    }

    private void ShowHelp()
    {
        if (_state != RunState.Idle)
        {
            ShowToast(L.T("请先停止当前操作", "Stop the current action first"), 2);
            return;
        }

        using var dialog = new HelpDialog(KeyLabel);
        dialog.ShowDialog(this);
    }

}
