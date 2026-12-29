using ClickFlow.Core;
using ClickFlow.UI.Controls;

namespace ClickFlow.UI;

internal sealed partial class MainForm
{
    private const int HistoryPageSize = 24;
    private IReadOnlyList<RecordingEntry> _historyEntries = [];
    private int _historyPage;
    private int _historyPages = 1;
    private bool _resettingSearch;
    private string _historyBytes = "";
    internal event Action? HistoryLoaded;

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
        if (!_closing)
        {
            HistoryLoaded?.Invoke();
        }
    }

    private void RefreshHistory(IReadOnlyList<RecordingEntry> entries, string? selectFile = null)
    {
        _historyEntries = entries;
        var query = _historySearch.Text.Trim();
        if (selectFile != null && entries.Any(entry => entry.FileName == selectFile && !MatchesHistory(entry, query)))
        {
            _resettingSearch = true;
            _historySearch.Clear();
            _resettingSearch = false;
        }
        RenderHistory(selectFile ?? _settings.LastRecordingFile, reveal: true);
    }

    private void UpdateHistorySizeLabel()
    {
        var full = _historyBytes.Length == 0 ? L.T("本地保存", "Saved locally")
            : L.T($"{_historyBytes} · 本地保存", $"{_historyBytes} · saved locally");
        _historySize.AccessibleName = full;
        _historySize.Text = TextRenderer.MeasureText(full, _historySize.Font).Width <= _historySize.ClientSize.Width
            ? full : _historyBytes;
    }

    private static bool MatchesHistory(RecordingEntry entry, string query) =>
        entry.Name.Contains(query, StringComparison.OrdinalIgnoreCase);

    private void FilterHistory()
    {
        if (!_resettingSearch)
        {
            _historyPage = 0;
            RenderHistory(_settings.LastRecordingFile);
            _historyFlow.AutoScrollPosition = Point.Empty;
        }
    }

    private void NavigateHistory(int delta)
    {
        _historyPage += delta;
        RenderHistory(_settings.LastRecordingFile);
        _historyFlow.AutoScrollPosition = Point.Empty;
    }

    private void RenderHistory(string? selectFile, bool reveal = false)
    {
        var query = _historySearch.Text.Trim();
        var matches = _historyEntries.Where(entry => MatchesHistory(entry, query)).ToList();
        var index = reveal && selectFile != null
            ? matches.FindIndex(entry => entry.FileName.Equals(selectFile, StringComparison.OrdinalIgnoreCase))
            : -1;
        if (index >= 0)
        {
            _historyPage = index / HistoryPageSize;
        }
        _historyPages = Math.Max(1, (matches.Count + HistoryPageSize - 1) / HistoryPageSize);
        _historyPage = Math.Clamp(_historyPage, 0, _historyPages - 1);
        var entries = matches.Skip(_historyPage * HistoryPageSize).Take(HistoryPageSize).ToArray();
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
            for (var i = 0; i < entries.Length; i++)
            {
                var entry = entries[i];
                if (!previousCards.TryGetValue(entry.FileName, out var card))
                {
                    card = new RecordingCard(entry) { Enabled = _state == RunState.Idle };
                    card.SelectedRequested += OnCardSelected;
                    card.PlayRequested += OnCardPlayRequested;
                    card.DeleteRequested += OnCardDeleteRequested;
                    card.ExpandedChanged += _ => ResizeHistoryCards();
                    _historyFlow.Controls.Add(card);
                }
                else
                {
                    card.UpdateEntry(entry);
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

        _historyBytes = matches.Count == 0 ? "" : FormatBytes(matches.Sum(entry => entry.FileSize));
        var count = matches.Count == _historyEntries.Count ? matches.Count.ToString() : $"{matches.Count}/{_historyEntries.Count}";
        _historyCount.Text = L.T($"{count} 条", $"{count} items");
        UpdateHistorySizeLabel();
        UpdateHistoryEmptyText();
        _historyEmpty.Visible = entries.Length == 0;
        _historyFlow.Visible = entries.Length > 0;
        _historyPrevious.Visible = _historyNext.Visible = _historyPageLabel.Visible = _historyPages > 1;
        _historyPageLabel.Text = L.T($"第 {_historyPage + 1} / {_historyPages} 页", $"Page {_historyPage + 1} / {_historyPages}");

        var selected = _historyCards.Find(card => string.Equals(
            card.Entry.FileName, selectFile, StringComparison.OrdinalIgnoreCase));
        SelectEntry(selected?.Entry, remember: selected != null ||
            !_historyEntries.Any(entry => entry.FileName.Equals(selectFile, StringComparison.OrdinalIgnoreCase)));
    }

    private void UpdateHistoryEmptyText() => _historyEmpty.Text = string.IsNullOrWhiteSpace(_historySearch.Text)
        ? L.T("这里会显示你的录制\n\n点击「开始录制」，或拖入 .cfmacro 文件。",
            "No recordings yet\n\nStart recording or drop a .cfmacro file here.")
        : L.T("没有匹配的录制\n\n请换个关键词，或按 Esc 清空搜索。", "No matching recordings\n\nTry another name or press Esc in search to clear.");

    private void ResizeHistoryCards()
    {
        var flow = _historyFlow;
        if (flow.Width <= 0)
        {
            return;
        }

        // Keep a scrollbar gutter so filtering and expanding rows do not change card widths.
        var scrollWidth = SystemInformation.GetVerticalScrollBarWidthForDpi(flow.DeviceDpi);
        var width = Math.Max(0, flow.Width - flow.Padding.Horizontal - scrollWidth - LogicalToDeviceUnits(4));
        flow.SuspendLayout();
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
            flow.ResumeLayout(false);
            flow.PerformLayout();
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

    private void SelectEntry(RecordingEntry? entry, RecordingCard? card = null, bool remember = true)
    {
        _selectedEntry = entry;
        _playTarget.Text = entry?.Name ?? L.T("选择一条录制开始回放", "Select a recording to play");
        _toolTip.SetToolTip(_playTarget, _playTarget.Text);
        _playButton.AccessibleDescription = _playTarget.Text;
        if (remember && !string.Equals(_settings.LastRecordingFile, entry?.FileName, StringComparison.OrdinalIgnoreCase))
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
        UpdateHistoryControls();
        UpdateFooter();
    }

    private void UpdateHistoryControls()
    {
        var idle = _state == RunState.Idle;
        _historySearch.Enabled = idle;
        _historyEdit.Enabled = idle && _selectedEntry != null;
        _historyMore.Enabled = _historyEdit.Enabled;
        _historyPrevious.Enabled = idle && _historyPage > 0;
        _historyNext.Enabled = idle && _historyPage + 1 < _historyPages;
    }

    private void ShowHistoryMenu()
    {
        if (_state != RunState.Idle || _selectedEntry is not { } entry)
        {
            return;
        }
        var menu = new ContextMenuStrip
        {
            BackColor = Theme.SurfaceRaised, ForeColor = Theme.Text, ShowImageMargin = false
        };
        menu.Items.Add(L.T("重命名…", "Rename…"), null, (_, _) =>
        {
            if (EditorDialogLayout.AskName(this, L.T("重命名录制", "Rename recording"), entry.Name) is { } name)
            {
                RunSafe(() => SaveHistoryChangeAsync(() => RecordingLibrary.Rename(entry, name)));
            }
        });
        menu.Items.Add(entry.Pinned ? L.T("取消置顶", "Unpin") : L.T("置顶录制", "Pin recording"), null, (_, _) =>
            RunSafe(() => SaveHistoryChangeAsync(() => RecordingLibrary.SetPinned(entry, !entry.Pinned))));
        menu.Items.Add(L.T("导出录制…", "Export recording…"), null, (_, _) => RunSafe(() => ExportRecordingAsync(entry)));
        menu.Closed += (_, _) => menu.Dispose();
        menu.Show(_historyMore, new Point(0, _historyMore.Height));
    }

    private async Task EditRecordingAsync(RecordingEntry entry)
    {
        if (_state != RunState.Idle)
        {
            return;
        }
        MacroDocument draft;
        SetState(RunState.Loading);
        try
        {
            draft = await Task.Run(() => RecordingLibrary.LoadDocument(entry));
        }
        finally
        {
            if (!_closing)
            {
                SetState(RunState.Idle);
            }
        }
        var originalName = draft.Name;
        var currentStep = 0;
        var changed = false;
        while (!_closing)
        {
            using var dialog = new MacroEditorDialog(draft, originalName, currentStep, changed);
            var result = dialog.ShowDialog(this);
            if (result == DialogResult.Retry && dialog.TrialDocument is { } trial)
            {
                currentStep = dialog.SelectedStep;
                changed = dialog.HasChanges;
                await PlayMacroAsync(entry, trial);
                continue;
            }
            if (result == DialogResult.OK)
            {
                try
                {
                    if (dialog.SaveCopy)
                    {
                        var copy = draft.Clone();
                        copy.CreatedUtc = DateTime.UtcNow;
                        copy.Pinned = false;
                        await SaveHistoryChangeAsync(() => RecordingLibrary.Add(copy));
                    }
                    else
                    {
                        await SaveHistoryChangeAsync(() => RecordingLibrary.Update(entry, draft));
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
                {
                    currentStep = dialog.SelectedStep;
                    changed = true;
                    MessageDialog.Show(this, L.T("修改未保存", "Changes were not saved"), ex.Message,
                        L.T("返回编辑", "Back to editor"), danger: true);
                    continue;
                }
            }
            return;
        }
    }

    private async Task SaveHistoryChangeAsync(Func<RecordingEntry> change)
    {
        if (_state != RunState.Idle)
        {
            return;
        }
        SetState(RunState.Saving);
        try
        {
            var entry = await Task.Run(change);
            RefreshHistory(RecordingLibrary.All, entry.FileName);
            ShowToast(L.T($"已保存 · {entry.Name}", $"Saved · {entry.Name}"), 3);
        }
        finally
        {
            FinishSaving();
        }
    }

    private async Task ExportRecordingAsync(RecordingEntry entry)
    {
        if (_state != RunState.Idle)
        {
            return;
        }
        var name = string.Concat(entry.Name.Split(Path.GetInvalidFileNameChars(), StringSplitOptions.RemoveEmptyEntries)).Trim(' ', '.');
        using var dialog = new SaveFileDialog
        {
            Title = L.T("导出录制", "Export recording"),
            Filter = L.T("轻录录制 (*.cfmacro)|*.cfmacro", "ClickFlow recording (*.cfmacro)|*.cfmacro"),
            DefaultExt = MacroStore.Extension,
            FileName = (name.Length == 0 ? "ClickFlow" : name) + MacroStore.Extension,
            OverwritePrompt = true
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }
        SetState(RunState.Saving);
        try
        {
            await Task.Run(() => RecordingLibrary.Export(entry, dialog.FileName));
            ShowToast(L.T("录制已导出", "Recording exported"), 3);
        }
        finally
        {
            FinishSaving();
        }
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
            SetMode(AppMode.Macro);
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
