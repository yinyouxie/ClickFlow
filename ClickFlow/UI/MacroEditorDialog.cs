using System.Globalization;
using ClickFlow.Core;
using static ClickFlow.UI.EditorDialogLayout;

namespace ClickFlow.UI;

internal sealed class MacroEditorDialog : Form
{
    private readonly MacroEditing _editor;
    private readonly string _originalName;
    private readonly TextBox _name;
    private readonly DataGridView _table;
    private readonly Label _target;
    private readonly Button _edit;
    private readonly Button _remove;
    private readonly Button _runStep;
    private readonly Button _runRange;
    private readonly Button _save;
    private readonly Button _saveCopy;
    private List<MacroStep> _steps = [];
    private bool _changed;

    public MacroDocument Document => _editor.Document;
    public MacroDocument? TrialDocument { get; private set; }
    public bool SaveCopy { get; private set; }
    public int SelectedStep => _table.CurrentCell?.RowIndex ?? 0;
    public bool HasChanges => _changed || !string.Equals(_name.Text.Trim(), _originalName, StringComparison.Ordinal);

    public MacroEditorDialog(MacroDocument document, string originalName, int selectedStep, bool changed)
    {
        _editor = new MacroEditing(document);
        _originalName = originalName;
        _changed = changed;
        Setup(this, L.T("编辑录制", "Edit recording"), new Size(790, 496));
        MinimumSize = new Size(690, 430);

        var grid = Grid(1, 5, 16);
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var heading = Grid(2, 1);
        heading.AutoSize = true;
        heading.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        heading.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var nameLabel = L.T("录制名称", "Recording name");
        var nameCaption = EditorDialogLayout.Label(nameLabel);
        nameCaption.Anchor = AnchorStyles.Left;
        _name = TextInput(nameLabel, document.Name);
        _name.MaxLength = 80;
        heading.Controls.Add(nameCaption, 0, 0);
        heading.Controls.Add(_name, 1, 0);
        grid.Controls.Add(heading, 0, 0);

        var targetBar = Grid(2, 1);
        targetBar.AutoSize = true;
        targetBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        targetBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var chooseTarget = EditorDialogLayout.Button(L.T("目标窗口…", "Target window…"));
        chooseTarget.Click += (_, _) => ChooseTargetWindow();
        _target = EditorDialogLayout.Label(string.Empty);
        _target.Dock = DockStyle.Fill;
        _target.AutoSize = false;
        _target.AutoEllipsis = true;
        _target.TextAlign = ContentAlignment.MiddleLeft;
        _target.Margin = new Padding(8, 0, 0, 0);
        targetBar.Controls.Add(chooseTarget, 0, 0);
        targetBar.Controls.Add(_target, 1, 0);
        grid.Controls.Add(targetBar, 0, 1);

        _table = BuildTable();
        grid.Controls.Add(_table, 0, 2);

        var editBar = Buttons();
        _edit = EditorDialogLayout.Button(L.T("修改步骤…", "Edit step…"));
        _edit.Click += (_, _) => EditStep();
        var wait = EditorDialogLayout.Button(L.T("插入等待窗口…", "Insert window wait…"));
        wait.Click += (_, _) => InsertWait();
        _remove = EditorDialogLayout.Button(L.T("删除选中", "Delete selected"));
        _remove.Click += (_, _) => RemoveRange();
        _runStep = EditorDialogLayout.Button(L.T("试跑单步", "Run step"));
        _runStep.Click += (_, _) => Trial(single: true);
        _runRange = EditorDialogLayout.Button(L.T("试跑选中", "Run selection"));
        _runRange.Click += (_, _) => Trial(single: false);
        editBar.Controls.AddRange([_edit, wait, _remove, _runStep, _runRange]);
        grid.Controls.Add(editBar, 0, 3);

        var saveBar = Buttons(right: true);
        _save = EditorDialogLayout.Button(L.T("保存修改", "Save changes"), primary: true);
        _save.Click += (_, _) => Save(copy: false);
        _saveCopy = EditorDialogLayout.Button(L.T("另存为副本", "Save a copy"));
        _saveCopy.Click += (_, _) => Save(copy: true);
        var close = EditorDialogLayout.Button(L.T("关闭", "Close"));
        close.Click += (_, _) => Close();
        saveBar.Controls.AddRange([_save, _saveCopy, close]);
        grid.Controls.Add(saveBar, 0, 4);

        Controls.Add(grid);
        UpdateTarget();
        RefreshSteps(selectedStep);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        WindowEffects.ApplyDarkChrome(this);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        var area = Screen.FromControl(this).WorkingArea;
        if (Height > area.Height || Width > area.Width)
        {
            MinimumSize = new Size(Math.Min(MinimumSize.Width, area.Width), Math.Min(MinimumSize.Height, area.Height));
            Size = new Size(Math.Min(Width, area.Width), Math.Min(Height, area.Height));
        }
        Location = new Point(
            Math.Clamp(Left, area.Left, Math.Max(area.Left, area.Right - Width)),
            Math.Clamp(Top, area.Top, Math.Max(area.Top, area.Bottom - Height)));
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (DialogResult is not (DialogResult.OK or DialogResult.Retry) && HasChanges)
        {
            e.Cancel = !MessageDialog.Show(this, Text,
                L.T("放弃本次修改？", "Discard these changes?"),
                L.T("放弃修改", "Discard"), L.T("继续编辑", "Keep editing"), danger: true);
        }

        base.OnFormClosing(e);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape)
        {
            Close();
            return true;
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    private DataGridView BuildTable()
    {
        var table = new DataGridView
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 4, 0, 2),
            AccessibleName = L.T("录制步骤", "Recorded steps"),
            VirtualMode = true,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false,
            MultiSelect = true,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            RowHeadersVisible = false,
            EnableHeadersVisualStyles = false,
            BorderStyle = BorderStyle.FixedSingle,
            BackgroundColor = Theme.Surface,
            GridColor = Theme.BorderSoft,
            ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize,
            DefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = Theme.Surface,
                ForeColor = Theme.Text,
                SelectionBackColor = Theme.SurfaceHover,
                SelectionForeColor = Theme.Text,
                Padding = new Padding(4, 0, 4, 0)
            },
            ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = Theme.SurfaceRaised, ForeColor = Theme.Text,
                SelectionBackColor = Theme.SurfaceRaised, SelectionForeColor = Theme.Text
            }
        };
        table.RowTemplate.Height = 27;
        AddColumn(table, "#", 12, 44);
        AddColumn(table, L.T("操作", "Action"), 28, 130);
        AddColumn(table, L.T("详情", "Details"), 48, 140);
        AddColumn(table, L.T("等待 (ms)", "Delay (ms)"), 18, 91);
        table.CellValueNeeded += (_, e) =>
        {
            if (e.RowIndex < 0 || e.RowIndex >= _steps.Count)
            {
                return;
            }
            var step = _steps[e.RowIndex];
            e.Value = e.ColumnIndex switch
            {
                0 => e.RowIndex + 1,
                1 => _editor.Describe(step).Title,
                2 => _editor.Describe(step).Detail,
                3 => _editor.DelayBefore(step).ToString(CultureInfo.CurrentCulture),
                _ => null
            };
        };
        table.SelectionChanged += (_, _) => UpdateActions();
        table.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) EditStep(); };
        table.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Delete)
            {
                RemoveRange();
                e.SuppressKeyPress = true;
            }
        };
        return table;
    }

    private static void AddColumn(DataGridView table, string title, int weight, int minimum) =>
        table.Columns.Add(new DataGridViewTextBoxColumn
        {
            HeaderText = title, SortMode = DataGridViewColumnSortMode.NotSortable,
            AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, FillWeight = weight, MinimumWidth = minimum
        });

    private void RefreshSteps(int preferredRow)
    {
        _steps = _editor.GetSteps();
        _table.RowCount = _steps.Count;
        if (_steps.Count != 0)
        {
            var row = Math.Clamp(preferredRow, 0, _steps.Count - 1);
            _table.ClearSelection();
            _table.CurrentCell = _table[0, row];
            _table.Rows[row].Selected = true;
        }
        _table.Invalidate();
        UpdateActions();
    }

    private (int Start, int End)? Selection()
    {
        var rows = _table.SelectedRows;
        if (rows.Count == 0)
        {
            return null;
        }
        var start = _steps.Count;
        var end = -1;
        foreach (DataGridViewRow row in rows)
        {
            start = Math.Min(start, row.Index);
            end = Math.Max(end, row.Index);
        }
        return end - start + 1 == rows.Count && start >= 0 && end < _steps.Count ? (start, end) : null;
    }

    private void UpdateActions()
    {
        if (_save is null)
        {
            return;
        }
        var selected = Selection();
        _edit.Enabled = selected is { } one && one.Start == one.End;
        _runStep.Enabled = _edit.Enabled;
        _runRange.Enabled = selected is { } range && range.Start != range.End;
        _remove.Enabled = selected.HasValue;
        _save.Enabled = _steps.Count > 0;
        _saveCopy.Enabled = _save.Enabled;
    }

    private void EditStep()
    {
        if (Selection() is not { } selection || selection.Start != selection.End)
        {
            return;
        }
        var step = _steps[selection.Start];
        var delayLabel = L.T("此步骤前等待（毫秒）", "Delay before this step (ms)");
        using var delayInput = TextInput(delayLabel, _editor.DelayBefore(step).ToString(CultureInfo.InvariantCulture));
        if (Document.Events[step.First].Wait is { } wait)
        {
            if (ReadWindowWait(wait, delayInput) is not { } replacement || !TryDelay(delayInput, out var delay))
            {
                return;
            }
            if (ApplyEdit(step, delay, null))
            {
                _editor.SetWait(step, replacement);
            }
        }
        else if (_editor.Position(step) is { } point)
        {
            using var x = TextInput("X", point.X.ToString(CultureInfo.InvariantCulture));
            using var y = TextInput("Y", point.Y.ToString(CultureInfo.InvariantCulture));
            if (ShowFields(this, _edit.Text, (delayLabel, delayInput), ("X", x), ("Y", y)) != DialogResult.OK)
            {
                return;
            }
            if (!int.TryParse(x.Text, out var nextX) || !int.TryParse(y.Text, out var nextY) ||
                !TryDelay(delayInput, out var delay))
            {
                ShowProblem(L.T("请输入有效的坐标和非负等待时间。", "Enter valid coordinates and a nonnegative delay."));
                return;
            }
            ApplyEdit(step, delay, new Point(nextX, nextY));
        }
        else if (ShowFields(this, _edit.Text, (delayLabel, delayInput)) == DialogResult.OK &&
                 TryDelay(delayInput, out var delay))
        {
            ApplyEdit(step, delay, null);
        }
        RefreshSteps(selection.Start);
    }

    private bool TryDelay(TextBox field, out long delay)
    {
        if (long.TryParse(field.Text, out delay) && delay >= 0)
        {
            return true;
        }
        ShowProblem(L.T("请输入非负的毫秒数。", "Enter a nonnegative number of milliseconds."));
        return false;
    }

    private bool ApplyEdit(MacroStep step, long delay, Point? point)
    {
        try
        {
            _editor.Edit(step, delay, point);
            _changed = true;
            return true;
        }
        catch (ArgumentOutOfRangeException ex)
        {
            ShowProblem(ex.Message);
            return false;
        }
    }

    private void InsertWait()
    {
        using var placement = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        placement.Items.AddRange([L.T("选中步骤之前", "Before the selected step"),
            L.T("选中步骤之后", "After the selected step")]);
        placement.SelectedIndex = 0;
        if (ReadWindowWait(null, placement: _steps.Count == 0 ? null : placement) is not { } wait)
        {
            return;
        }
        var row = _table.CurrentCell?.RowIndex ?? _steps.Count;
        var before = placement.SelectedIndex == 0;
        var eventIndex = row >= _steps.Count ? Document.Events.Count :
            before ? _steps[row].First : _steps[row].Last + 1;
        _editor.InsertWait(eventIndex, wait);
        _changed = true;
        RefreshSteps(before ? row : row + 1);
    }

    private WindowWait? ReadWindowWait(WindowWait? current, TextBox? delay = null, ComboBox? placement = null)
    {
        var titleLabel = L.T("窗口标题包含", "Window title contains");
        var timeoutLabel = L.T("最长等待（秒，1–120）", "Timeout (seconds, 1–120)");
        using var title = TextInput(titleLabel, current?.TitleContains ?? "");
        title.MaxLength = 512;
        using var timeout = TextInput(timeoutLabel, (current?.TimeoutMs / 1000 ?? 10).ToString(CultureInfo.InvariantCulture));
        var fields = new List<(string Label, Control Input)> { (titleLabel, title), (timeoutLabel, timeout) };
        if (delay != null)
        {
            fields.Add((delay.AccessibleName!, delay));
        }
        if (placement != null)
        {
            fields.Add((L.T("插入位置", "Insert position"), placement));
        }
        if (ShowFields(this, L.T("等待窗口", "Wait for window"), fields.ToArray()) != DialogResult.OK)
        {
            return null;
        }
        if (title.Text.Trim().Length == 0 || !int.TryParse(timeout.Text, out var seconds) || seconds is < 1 or > 120)
        {
            ShowProblem(L.T("请输入窗口标题片段和 1–120 秒的超时。", "Enter a window title fragment and a 1–120 second timeout."));
            return null;
        }
        return new WindowWait(title.Text.Trim(), seconds * 1000);
    }

    private void RemoveRange()
    {
        if (Selection() is { } range)
        {
            _editor.Remove(new MacroStep(_steps[range.Start].First, _steps[range.End].Last));
            _changed = true;
            RefreshSteps(range.Start);
        }
    }

    private void Trial(bool single)
    {
        if (Selection() is not { } range || (single && range.Start != range.End))
        {
            return;
        }

        var trial = _editor.Trial(new MacroStep(_steps[range.Start].First, _steps[range.End].Last));
        if (!ValidateTarget(trial))
        {
            return;
        }
        Document.Name = _name.Text.Trim();
        TrialDocument = trial;
        DialogResult = DialogResult.Retry;
    }

    private void Save(bool copy)
    {
        var name = _name.Text.Trim();
        if (name.Length == 0 || Document.IsEmpty)
        {
            ShowProblem(L.T("请输入名称并保留至少一个步骤。", "Enter a name and keep at least one step."));
            return;
        }
        if (!ValidateTarget(Document))
        {
            return;
        }
        Document.Name = copy && name == _originalName
            ? name[..Math.Min(name.Length, L.IsEnglish ? 73 : 76)] + L.T("（副本）", " (copy)")
            : name;
        Document.AppVersion = UpdateChecker.CurrentVersion;
        SaveCopy = copy;
        DialogResult = DialogResult.OK;
    }

    private void ChooseTargetWindow()
    {
        using var list = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            BackColor = Theme.Field, ForeColor = Theme.Text
        };
        var targets = new List<WindowBinding?> { null };
        list.Items.Add(L.T("使用原屏幕坐标", "Use recorded screen coordinates"));
        if (Document.RecordedWindow is { } recorded)
        {
            targets.Add(recorded);
            list.Items.Add(L.T($"录制时的窗口 · {recorded.Title}", $"Original window · {recorded.Title}"));
        }
        if (Document.TargetWindow is { } current && !targets.Contains(current))
        {
            targets.Add(current);
            list.Items.Add(L.T($"已绑定 · {current.Title}", $"Currently bound · {current.Title}"));
        }
        foreach (var candidate in WindowPlayback.OpenWindows())
        {
            targets.Add(candidate);
            list.Items.Add($"{candidate.Title}  [{candidate.ProcessName}]");
        }
        list.SelectedIndex = Math.Max(0, targets.IndexOf(Document.TargetWindow));
        if (ShowFields(this, L.T("绑定目标窗口", "Bind a target window"),
            (L.T("选择时请把窗口放回录制时的位置", "Put the window at its recorded position before selecting it"), list)) != DialogResult.OK)
        {
            return;
        }
        var target = targets[list.SelectedIndex];
        if (Document.TargetWindow != target)
        {
            Document.TargetWindow = target;
            if (target != null)
            {
                Document.Version = MacroDocument.CurrentVersion;
            }
            _changed = true;
            UpdateTarget();
        }
    }

    private void UpdateTarget() => _target.Text = Document.TargetWindow?.Title ??
        L.T("屏幕坐标回放", "Screen coordinates");

    private bool ValidateTarget(MacroDocument document)
    {
        try
        {
            if (document.TargetWindow is { } target)
            {
                WindowPlayback.ValidateBinding(target, document.Events);
            }
            return true;
        }
        catch (InvalidDataException ex)
        {
            ShowProblem(ex.Message);
            return false;
        }
    }

    private void ShowProblem(string message) =>
        MessageDialog.Show(this, Text, message, L.T("确定", "OK"), danger: true);
}
