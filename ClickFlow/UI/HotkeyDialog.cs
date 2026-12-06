using ClickFlow.Core;
using static ClickFlow.UI.EditorDialogLayout;

namespace ClickFlow.UI;

internal sealed class HotkeyDialog : Form
{
    internal delegate bool ApplyHotkeys(Dictionary<HotkeyAction, HotkeyBinding> choices, out string error);

    public HotkeyDialog(Dictionary<HotkeyAction, HotkeyBinding>? saved,
        IReadOnlyDictionary<HotkeyAction, HotkeyBinding> active, ApplyHotkeys apply)
    {
        Setup(this, L.T("全局快捷键", "Global shortcuts"), new Size(550, 350));
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        var grid = Grid(3, 8, 16);
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 32));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30));
        var editorLabel = EditorDialogLayout.Label(L.T("点击输入框后按键", "Focus a box and press keys"));
        grid.Controls.Add(editorLabel, 1, 0);
        grid.Controls.Add(EditorDialogLayout.Label(L.T("当前生效", "Active")), 2, 0);
        var inputs = new Dictionary<HotkeyAction, ChordInput>();
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        foreach (var action in Enum.GetValues<HotkeyAction>())
        {
            var row = (int)action + 1;
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var name = ActionName(action);
            var configured = saved?.GetValueOrDefault(action);
            var input = new ChordInput(name, configured is { IsValid: true } ? configured.Value : HotkeyBinding.Default(action));
            inputs.Add(action, input);
            grid.Controls.Add(EditorDialogLayout.Label(name), 0, row);
            grid.Controls.Add(input, 1, row);
            grid.Controls.Add(EditorDialogLayout.Label(active.TryGetValue(action, out var binding)
                ? binding.ToString() : L.T("不可用", "Unavailable")), 2, row);
        }
        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var status = EditorDialogLayout.Label(L.T("可用功能键，或 Ctrl / Alt 加其他键。Esc 始终可在回放中急停。",
            "Use a function key or Ctrl / Alt with another key. Esc always stops playback."));
        status.AutoSize = false;
        status.Dock = DockStyle.Fill;
        status.TextAlign = ContentAlignment.MiddleLeft;
        grid.Controls.Add(status, 0, 6);
        grid.SetColumnSpan(status, 3);

        var actions = Buttons(right: true);
        var save = EditorDialogLayout.Button(L.T("保存", "Save"), true);
        var restore = EditorDialogLayout.Button(L.T("恢复默认", "Reset defaults"));
        var cancel = EditorDialogLayout.Button(L.T("取消", "Cancel"));
        cancel.DialogResult = DialogResult.Cancel;
        actions.Controls.AddRange([save, cancel, restore]);
        grid.Controls.Add(actions, 0, 7);
        grid.SetColumnSpan(actions, 3);
        Controls.Add(grid);
        CancelButton = cancel;
        restore.Click += (_, _) =>
        {
            foreach (var (action, input) in inputs)
            {
                input.SetBinding(HotkeyBinding.Default(action));
            }
        };
        save.Click += (_, _) =>
        {
            var choices = inputs.ToDictionary(pair => pair.Key, pair => pair.Value.Binding);
            if (apply(choices, out var error))
            {
                DialogResult = DialogResult.OK;
                return;
            }
            status.ForeColor = Theme.Amber;
            status.Text = error;
        };
        foreach (var input in inputs.Values)
        {
            input.InvalidBinding += binding =>
            {
                status.ForeColor = Theme.Amber;
                status.Text = L.T($"快捷键 {binding} 不可用。", $"{binding} cannot be used as a global shortcut.");
            };
        }
    }

    public static string ActionName(HotkeyAction action) => action switch
    {
        HotkeyAction.Record => L.T("录制", "Record"),
        HotkeyAction.Play => L.T("回放", "Play"),
        HotkeyAction.Stop => L.T("急停", "Stop"),
        HotkeyAction.AutoClick => L.T("自动连点", "Auto click"),
        _ => L.T("取坐标", "Capture position")
    };

    private sealed class ChordInput : TextBox
    {
        public HotkeyBinding Binding { get; private set; }
        public event Action<HotkeyBinding>? InvalidBinding;

        public ChordInput(string name, HotkeyBinding initial)
        {
            AccessibleName = name;
            Dock = DockStyle.Top;
            ReadOnly = true;
            ShortcutsEnabled = false;
            BackColor = Theme.Field;
            ForeColor = Theme.Text;
            SetBinding(initial);
        }

        public void SetBinding(HotkeyBinding binding)
        {
            Binding = binding;
            Text = binding.ToString();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            var key = keyData & Keys.KeyCode;
            if (key is Keys.Tab or Keys.Escape || (key == Keys.F4 && keyData.HasFlag(Keys.Alt)))
            {
                return base.ProcessCmdKey(ref msg, keyData);
            }
            if (KeyNames.IsModifier((int)key))
            {
                return true;
            }
            var modifiers = HotkeyModifiers.None;
            if (keyData.HasFlag(Keys.Control)) modifiers |= HotkeyModifiers.Control;
            if (keyData.HasFlag(Keys.Alt)) modifiers |= HotkeyModifiers.Alt;
            if (keyData.HasFlag(Keys.Shift)) modifiers |= HotkeyModifiers.Shift;
            var binding = new HotkeyBinding((int)key, modifiers);
            if (binding.IsValid)
            {
                SetBinding(binding);
            }
            else
            {
                InvalidBinding?.Invoke(binding);
            }
            return true;
        }
    }
}
