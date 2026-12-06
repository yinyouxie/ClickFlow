using ClickFlow.Core;
using static ClickFlow.UI.EditorDialogLayout;

namespace ClickFlow.UI;

internal sealed partial class MainForm
{
    private void ManageAutoPresets()
    {
        if (_state != RunState.Idle)
        {
            return;
        }
        _settings.AutoPresets = (_settings.AutoPresets ?? []).Where(preset => preset is { IsValid: true }).ToList();
        var presets = _settings.AutoPresets;
        using var dialog = new Form { FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false };
        var title = L.T("连点方案", "Click presets");
        Setup(dialog, title, new Size(534, 340));
        var grid = Grid(1, 3, 16);
        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var list = new ListBox
        {
            Dock = DockStyle.Fill, DisplayMember = nameof(AutoClickPreset.Name),
            AccessibleName = title, BackColor = Theme.Field, ForeColor = Theme.Text,
            IntegralHeight = false, BorderStyle = BorderStyle.FixedSingle
        };
        var description = EditorDialogLayout.Label(string.Empty);
        description.Margin = new Padding(0, 10, 0, 4);
        var actions = Buttons();
        var use = EditorDialogLayout.Button(L.T("应用", "Apply"), primary: true);
        var add = EditorDialogLayout.Button(L.T("保存当前参数…", "Save current settings…"));
        var remove = EditorDialogLayout.Button(L.T("删除方案", "Delete preset"));
        var cancel = EditorDialogLayout.Button(L.T("关闭", "Close"));
        cancel.DialogResult = DialogResult.Cancel;
        actions.Controls.AddRange([use, add, remove, cancel]);
        grid.Controls.Add(list, 0, 0);
        grid.Controls.Add(description, 0, 1);
        grid.Controls.Add(actions, 0, 2);
        dialog.Controls.Add(grid);
        dialog.CancelButton = cancel;

        AutoClickPreset? selected = null;
        void RefreshDescription()
        {
            selected = list.SelectedItem as AutoClickPreset;
            use.Enabled = remove.Enabled = selected != null;
            if (selected?.Options is not { } options)
            {
                description.Text = L.T("保存当前连点参数，之后可从这里切换。", "Save the current settings to switch to them later.");
                return;
            }
            var mode = options.DoubleClick ? L.T("双击", "Double click") : L.T("单击", "Single click");
            var position = options.UseCurrentPosition ? L.T("跟随鼠标", "Follow pointer") : $"({options.X}, {options.Y})";
            var count = options.ClickCount == 0 ? "∞" : options.ClickCount.ToString();
            description.Text = $"{KeyNames.MouseName(options.Button)} · {mode} · {position} · {options.IntervalMs} ms · {count}";
        }
        void RefreshPresets(AutoClickPreset? select = null)
        {
            list.BeginUpdate();
            list.Items.Clear();
            list.Items.AddRange(presets.OrderBy(preset => preset.Name, StringComparer.CurrentCultureIgnoreCase).Cast<object>().ToArray());
            list.SelectedItem = select;
            list.EndUpdate();
            RefreshDescription();
        }

        list.SelectedIndexChanged += (_, _) => RefreshDescription();
        use.Click += (_, _) => dialog.DialogResult = DialogResult.OK;
        list.DoubleClick += (_, _) => { if (selected != null) dialog.DialogResult = DialogResult.OK; };
        add.Click += (_, _) =>
        {
            var name = AskName(dialog, L.T("保存连点方案", "Save click preset"));
            if (name == null)
            {
                return;
            }
            var existing = presets.FindIndex(preset => string.Equals(preset.Name, name, StringComparison.CurrentCultureIgnoreCase));
            if (existing >= 0 && !MessageDialog.Show(dialog, title,
                L.T($"覆盖「{name}」的参数？", $"Replace the settings for “{name}”?"),
                L.T("覆盖", "Replace"), L.T("取消", "Cancel")))
            {
                return;
            }
            var preset = new AutoClickPreset(name, BuildAutoOptions());
            if (existing < 0) presets.Add(preset);
            else presets[existing] = preset;
            PersistSettings();
            RefreshPresets(preset);
        };
        remove.Click += (_, _) =>
        {
            if (selected != null && MessageDialog.Show(dialog, title,
                L.T($"删除方案「{selected.Name}」？", $"Delete preset “{selected.Name}”?"),
                L.T("删除", "Delete"), L.T("取消", "Cancel")))
            {
                presets.Remove(selected);
                PersistSettings();
                RefreshPresets();
            }
        };
        RefreshPresets();

        if (dialog.ShowDialog(this) != DialogResult.OK || selected?.Options is not { } applied)
        {
            return;
        }
        _settings.AutoUseCurrentPosition = applied.UseCurrentPosition;
        _settings.AutoX = applied.X;
        _settings.AutoY = applied.Y;
        _settings.AutoButton = applied.Button;
        _settings.AutoIntervalMs = applied.IntervalMs;
        _settings.AutoCount = applied.ClickCount;
        _settings.AutoJitterPx = applied.JitterPx;
        if (_settings.AutoDoubleClick != applied.DoubleClick) _autoClicker.ResetCount();
        _settings.AutoDoubleClick = applied.DoubleClick;
        _suppressUi = true;
        ApplyAutoSettings();
        _suppressUi = false;
        UpdateCoordinateControls();
        PersistSettings();
        RefreshShell();
        ShowToast(L.T($"已应用 · {selected.Name}", $"Applied · {selected.Name}"), 3);
    }
}
