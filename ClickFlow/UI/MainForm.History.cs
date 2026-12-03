using ClickFlow.Core;
using ClickFlow.UI.Controls;

namespace ClickFlow.UI;

internal sealed partial class MainForm
{
    private async Task LoadInitialHistoryAsync()
    {
        SetState(RunState.Loading);
        try
        {
            var entries = await Task.Run(() => RecordingLibrary.All);
            if (_closing)
            {
                return;
            }
            RefreshHistory(entries, _settings.LastRecordingFile);
        }
        finally
        {
            if (!_closing)
            {
                SetState(RunState.Idle);
            }
        }

        if (!string.IsNullOrWhiteSpace(_initialFile))
        {
            await ImportMacroFileAsync(_initialFile);
        }
        else if (string.Equals(_settings.StartupPage, "auto", StringComparison.OrdinalIgnoreCase))
        {
            _nav.SelectedIndex = 1;
        }

        if (!_closing && _memoryWarning != null)
        {
            MessageDialog.Show(
                this, L.T("恢复旧版数据", "Recover previous data"), _memoryWarning, L.T("知道了", "OK"));
        }
    }

    private void RefreshHistory(IReadOnlyList<RecordingEntry> entries, string? selectFile = null)
    {
        var previousFile = selectFile ?? _selectedEntry?.FileName;
        var previousCards = _historyCards.ToDictionary(card => card.Entry.FileName, StringComparer.OrdinalIgnoreCase);
        var currentFiles = entries.Select(entry => entry.FileName).ToHashSet(StringComparer.OrdinalIgnoreCase);

        _historyFlow.SuspendLayout();
        try
        {
            foreach (var card in _historyCards)
            {
                if (!currentFiles.Contains(card.Entry.FileName))
                {
                    card.Dispose();
                }
            }

            _historyCards.Clear();
            var scale = WindowEffects.GetDpiScale(this);
            for (var i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                if (!previousCards.TryGetValue(entry.FileName, out var card))
                {
                    card = new RecordingCard(entry, scale) { Enabled = _state == RunState.Idle };
                    card.SelectedRequested += OnCardSelected;
                    card.PlayRequested += OnCardPlayRequested;
                    card.DeleteRequested += OnCardDeleteRequested;
                    card.ExpandedChanged += _ => ResizeHistoryCards();
                    _historyFlow.Controls.Add(card);
                }

                _historyCards.Add(card);
                if (_historyFlow.Controls[i] != card)
                {
                    _historyFlow.Controls.SetChildIndex(card, i);
                }
            }

            ResizeHistoryCards();
        }
        finally
        {
            _historyFlow.ResumeLayout(true);
        }

        var bytes = FormatBytes(entries.Sum(entry => entry.FileSize));
        _historyCount.Text = L.T($"{entries.Count} 条", $"{entries.Count} items");
        _historySize.Text = entries.Count == 0
            ? L.T("本地保存", "Saved locally")
            : L.T($"{bytes} · 本地保存", $"{bytes} · saved locally");
        _historyEmpty.Visible = entries.Count == 0;
        if (_historyEmpty.Visible)
        {
            _historyEmpty.BringToFront();
        }

        var selected = _historyCards.Find(card => string.Equals(
            card.Entry.FileName, previousFile, StringComparison.OrdinalIgnoreCase));
        SelectEntry(selected?.Entry, selected);
    }

    private void ResizeHistoryCards()
    {
        if (_historyFlow.ClientSize.Width <= 0)
        {
            return;
        }

        var width = Math.Max(
            260,
            _historyFlow.ClientSize.Width - _historyFlow.Padding.Horizontal -
            SystemInformation.VerticalScrollBarWidth - 10);
        _historyFlow.SuspendLayout();
        try
        {
            foreach (var card in _historyCards)
            {
                if (card.Width != width)
                {
                    card.Width = width;
                }
            }
        }
        finally
        {
            _historyFlow.ResumeLayout(true);
        }
    }

    private void OnCardSelected(RecordingCard card)
    {
        if (_state != RunState.Idle)
        {
            return;
        }

        SelectEntry(card.Entry, card);
    }

    private void OnCardPlayRequested(RecordingCard card)
    {
        if (_state != RunState.Idle)
        {
            ShowToast(L.T("请先停止当前操作", "Stop the current action first"), 2);
            return;
        }

        if (!card.IsSelected)
        {
            SelectEntry(card.Entry, card);
            ShowToast(L.T("已选中这条录制，再点一次 ▶ 回放", "Selected; click ▶ again to replay"), 2.5);
            return;
        }

        RunSafe(() => PlayEntryAsync(card.Entry));
    }

    private void OnCardDeleteRequested(RecordingCard card)
    {
        if (_state != RunState.Idle)
        {
            ShowToast(L.T("请先停止当前操作", "Stop the current action first"), 2);
            return;
        }

        var confirmed = MessageDialog.Show(
            this,
            L.T("删除这条录制？", "Delete this recording?"),
            L.T(
                $"“{card.Entry.Name}”会从录制历史中移除，本地文件也会一起删除，无法恢复。",
                $"“{card.Entry.Name}” will be removed from History, its local file will be deleted, and this cannot be undone."),
            L.T("删除", "Delete"),
            L.T("取消", "Cancel"),
            danger: true);
        if (!confirmed || _state != RunState.Idle)
        {
            return;
        }

        RunSafe(() => DeleteRecordingAsync(card.Entry));
    }

    private async Task DeleteRecordingAsync(RecordingEntry entry)
    {
        var nextFile = _selectedEntry == entry
            ? _historyCards.Find(card => card.Entry != entry)?.Entry.FileName
            : _selectedEntry?.FileName;
        SetState(RunState.Saving);
        try
        {
            await Task.Run(() => RecordingLibrary.Delete(entry));
            RefreshHistory(RecordingLibrary.All, nextFile);
            ShowToast(L.T("已删除录制和本地文件", "Recording and local file deleted"), 2.5);
        }
        catch (Exception ex)
        {
            MessageDialog.Show(
                this,
                L.T("删除失败", "Delete failed"),
                ex.Message,
                L.T("知道了", "OK"),
                danger: true);
        }
        finally
        {
            FinishSaving();
        }
    }

    private void SelectEntry(RecordingEntry? entry, RecordingCard? card = null)
    {
        _selectedEntry = entry;
        if (!string.Equals(_settings.LastRecordingFile, entry?.FileName, StringComparison.OrdinalIgnoreCase))
        {
            _settings.LastRecordingFile = entry?.FileName;
            ScheduleSettingsSave();
        }

        foreach (var historyCard in _historyCards)
        {
            historyCard.SetSelected(historyCard.Entry == entry);
        }

        if (card != null)
        {
            card.Focus();
        }

        _playButton.Enabled = _state == RunState.Idle && entry != null;
        UpdateFooter();
    }

    private void ImportMacroDialog()
    {
        if (_state != RunState.Idle)
        {
            ShowToast(L.T("请先停止当前操作", "Stop the current action first"), 2);
            return;
        }

        using var dialog = new OpenFileDialog
        {
            Title = L.T("导入录制", "Import recording"),
            Filter = L.T(
                "轻录录制 (*.cfmacro)|*.cfmacro|JSON 文件 (*.json)|*.json|所有文件 (*.*)|*.*",
                "ClickFlow recording (*.cfmacro)|*.cfmacro|JSON file (*.json)|*.json|All files (*.*)|*.*"),
            CheckFileExists = true,
            Multiselect = false,
            InitialDirectory = RecordingLibrary.FolderPath
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        var path = dialog.FileName;
        RunSafe(() => ImportMacroFileAsync(path));
    }

    private async Task ImportMacroFileAsync(string path)
    {
        if (_state != RunState.Idle)
        {
            return;
        }

        SetState(RunState.Saving);
        try
        {
            var entry = await Task.Run(() => RecordingLibrary.Import(path));
            RefreshHistory(RecordingLibrary.All, entry.FileName);
            ShowToast(L.T($"已导入 · {entry.Name}", $"Imported · {entry.Name}"), 3);
        }
        catch (Exception ex)
        {
            MessageDialog.Show(
                this,
                L.T("无法导入录制", "Cannot import recording"),
                ex.Message,
                L.T("知道了", "OK"),
                danger: true);
        }
        finally
        {
            FinishSaving();
        }
    }

    private void OnFileDragEnter(object? sender, DragEventArgs e)
    {
        if (_state == RunState.Idle &&
            e.Data?.GetDataPresent(DataFormats.FileDrop) == true)
        {
            var files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files is { Length: > 0 } && files.Any(IsMacroFile))
            {
                e.Effect = DragDropEffects.Copy;
                return;
            }
        }

        e.Effect = DragDropEffects.None;
    }

    private void OnFileDragDrop(object? sender, DragEventArgs e)
    {
        if (_state != RunState.Idle)
        {
            ShowToast(L.T("请先停止当前操作", "Stop the current action first"), 2);
            return;
        }

        if (e.Data?.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } files)
        {
            var macro = files.FirstOrDefault(IsMacroFile);
            if (macro != null)
            {
                RunSafe(() => ImportMacroFileAsync(macro));
            }
        }
    }

    private static bool IsMacroFile(string path)
    {
        var extension = Path.GetExtension(path);
        return extension.Equals(MacroStore.Extension, StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".json", StringComparison.OrdinalIgnoreCase);
    }

    private static string FormatBytes(long bytes)
    {
        if (bytes < 1024)
        {
            return $"{bytes} B";
        }

        if (bytes < 1024 * 1024)
        {
            return $"{bytes / 1024.0:0.#} KB";
        }

        return $"{bytes / (1024.0 * 1024.0):0.#} MB";
    }
}
