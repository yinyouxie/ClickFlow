using ClickFlow.Core;

namespace ClickFlow.UI;

internal sealed partial class MainForm
{
    private void ShowSettings()
    {
        if (_state != RunState.Idle)
        {
            ShowToast(L.T("请先停止当前操作", "Stop the current action first"), 2);
            return;
        }

        using var dialog = new SettingsDialog(_settings, ShowHotkeySettings, _unsavedRecording == null);
        var result = dialog.ShowDialog(this);
        if (result == DialogResult.Yes && dialog.PreparedUpdate is { } update)
        {
            ApplyUpdate(update);
            return;
        }
        if (result == DialogResult.Retry && dialog.RestoreDirectory is { } directory)
        {
            RunSafe(() => RestoreOldRecordingsAsync(directory));
            return;
        }

        if (result != DialogResult.OK)
        {
            return;
        }

        var restartRequired = dialog.RestartRequired;
        var paletteChanged = !string.Equals(
            dialog.SelectedPalette.Id,
            Theme.CurrentPalette.Id,
            StringComparison.OrdinalIgnoreCase) ||
            (dialog.SelectedPalette.Id == "custom" &&
             dialog.SelectedPalette.Bg.ToArgb() != Theme.CurrentPalette.Bg.ToArgb());

        _settings.UiScale = Math.Clamp(dialog.UiScale, 0.9, 1.1);
        _settings.StartupPage = dialog.StartupPage;
        _settings.CheckUpdatesOnStartup = dialog.CheckUpdatesOnStartup;
        _settings.RecordMouseMoves = dialog.RecordMouseMoves;
        _settings.RestoreCursor = dialog.RestoreCursor;
        _settings.Language = dialog.Language;
        ApplySettingsToUi();

        if (paletteChanged)
        {
            _settings.ThemeId = dialog.SelectedPalette.Id;
            _settings.CustomThemeArgb = dialog.SelectedPalette.Id == "custom"
                ? dialog.SelectedPalette.Bg.ToArgb()
                : 0;
            ApplyTheme(dialog.SelectedPalette);
        }
        else
        {
            RefreshShell();
        }

        if (!PersistSettings())
        {
            return;
        }

        if (!paletteChanged)
        {
            ShowToast(L.T("设置已保存", "Settings saved"), 2);
        }

        if (restartRequired)
        {
            MessageDialog.Show(
                this,
                L.T("需要重启", "Restart required"),
                L.T(
                    "语言或字号设置已保存。\n\n请关闭轻录后重新打开，新设置才会生效。",
                    "Language or font size was saved.\n\nPlease close and reopen ClickFlow to apply it."),
                L.T("知道了", "OK"),
                null,
                danger: false);
        }
    }

    private void ApplyUpdate(StagedUpdate update)
    {
        try
        {
            CollectSettings();
            if (!PersistSettings())
            {
                AppUpdate.Cleanup(update.Install, update.Id);
                return;
            }
            AppUpdate.StartHelper(update);
            Close();
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            AppUpdate.Cleanup(update.Install, update.Id);
            MessageDialog.Show(this, L.T("无法启动更新", "Could not start the update"), ex.Message,
                L.T("确定", "OK"), danger: true);
        }
    }

    internal void NotifyUpdateStarted(bool rolledBack)
    {
        if (rolledBack)
        {
            ShowToast(L.T("更新未完成，已恢复上一版本。", "The update did not complete. The previous version was restored."), 10);
        }
        else
        {
            ShowToast(L.T($"已更新到 v{UpdateChecker.CurrentVersion}", $"Updated to v{UpdateChecker.CurrentVersion}"), 8);
        }
    }

    private async Task RestoreOldRecordingsAsync(string folder)
    {
        if (_state != RunState.Idle)
        {
            return;
        }

        SetState(RunState.Saving);
        try
        {
            var result = await Task.Run(() =>
            {
                var directory = Path.GetFullPath(folder);
                if (!LocalMemory.IsMemoryDirectory(directory))
                {
                    directory = Path.Combine(directory, "data");
                }

                if (!LocalMemory.IsMemoryDirectory(directory))
                {
                    throw new InvalidDataException(L.T("所选目录中找不到旧版 ClickFlow 数据。",
                        "No previous ClickFlow data was found in the selected folder."));
                }

                return RecordingLibrary.RestoreFrom(directory);
            });
            RefreshHistory(RecordingLibrary.All);
            var message = result.Added == 0
                ? L.T("没有新的旧版录制可恢复", "No new recordings to recover")
                : L.T($"已恢复 {result.Added} 条旧版录制", $"Recovered {result.Added} recordings");
            if (result.Unreadable > 0)
            {
                message += L.T($" · {result.Unreadable} 个文件无法读取",
                    $" · {result.Unreadable} files could not be read");
            }
            ShowToast(message, 6);
        }
        catch (Exception ex)
        {
            RefreshHistory(RecordingLibrary.All);
            MessageDialog.Show(this, L.T("恢复未完成", "Recovery did not finish"), ex.Message,
                L.T("知道了", "OK"), danger: true);
        }
        finally
        {
            FinishSaving();
        }
    }

    private async Task CheckUpdatesOnStartupAsync()
    {
        try
        {
            var result = await UpdateChecker.CheckAsync();
            if (_closing || IsDisposed || !result.HasUpdate)
            {
                return;
            }

            BeginInvoke(() =>
            {
                if (!_closing && !IsDisposed)
                {
                    ShowToast($"发现新版本 v{result.LatestVersion} · 点击设置查看", 6);
                }
            });
        }
        catch
        {
            // A startup update check must never interrupt the user.
        }
    }
}
