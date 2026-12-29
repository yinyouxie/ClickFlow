namespace ClickFlow.UI;

internal static class EditorDialogLayout
{
    public static void Setup(Form form, string title, Size size)
    {
        form.Text = title;
        form.ClientSize = size;
        form.AutoScaleDimensions = new SizeF(96, 96);
        form.AutoScaleMode = AutoScaleMode.Dpi;
        form.StartPosition = FormStartPosition.CenterParent;
        form.ShowInTaskbar = false;
        form.MinimizeBox = false;
        form.Font = Theme.BodySmall;
        form.BackColor = Theme.Bg;
        form.ForeColor = Theme.Text;
        form.HandleCreated += (_, _) => WindowEffects.ApplyDarkChrome(form);
    }

    public static TableLayoutPanel Grid(int columns, int rows, int padding = 0) => new()
    {
        Dock = DockStyle.Fill,
        ColumnCount = columns,
        RowCount = rows,
        GrowStyle = TableLayoutPanelGrowStyle.FixedSize,
        Margin = new Padding(0),
        Padding = new Padding(padding)
    };

    public static FlowLayoutPanel Buttons(bool right = false) => new()
    {
        Dock = DockStyle.Fill,
        FlowDirection = right ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
        WrapContents = false,
        AutoSize = true,
        AutoSizeMode = AutoSizeMode.GrowAndShrink,
        Margin = new Padding(0)
    };

    public static Button Button(string text, bool primary = false) => new()
    {
        Text = text,
        AutoSize = true,
        MinimumSize = new Size(0, 32),
        Margin = new Padding(0, 4, 6, 4),
        Padding = new Padding(6, 0, 6, 0),
        FlatStyle = FlatStyle.Flat,
        BackColor = primary ? Theme.Blue : Theme.SurfaceRaised,
        ForeColor = primary ? Theme.Contrast(Theme.Blue) : Theme.Text,
        FlatAppearance = { BorderColor = primary ? Theme.Blue : Theme.Border },
        UseVisualStyleBackColor = false
    };

    public static TextBox TextInput(string name, string value = "") => new()
    {
        AccessibleName = name,
        Text = value,
        Dock = DockStyle.Fill,
        BackColor = Theme.Field,
        ForeColor = Theme.Text,
        BorderStyle = BorderStyle.FixedSingle,
        Margin = new Padding(0, 3, 0, 7)
    };

    public static Label Label(string text) => new()
    {
        Text = text,
        AutoSize = true,
        ForeColor = Theme.Muted,
        UseMnemonic = false,
        Margin = new Padding(0, 2, 8, 5)
    };

    public static DialogResult ShowFields(Form owner, string title, params (string Label, Control Input)[] fields)
    {
        using var form = new Form { FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false };
        Setup(form, title, new Size(490, 105 + 49 * fields.Length));
        var grid = Grid(1, fields.Length * 2 + 2, 16);
        for (var i = 0; i < fields.Length; i++)
        {
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var field = fields[i];
            field.Input.AccessibleName = field.Label;
            field.Input.Dock = DockStyle.Top;
            grid.Controls.Add(Label(field.Label), 0, i * 2);
            grid.Controls.Add(field.Input, 0, i * 2 + 1);
        }

        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var actions = Buttons(right: true);
        var ok = Button(L.T("确定", "OK"), primary: true);
        ok.DialogResult = DialogResult.OK;
        var cancel = Button(L.T("取消", "Cancel"));
        cancel.DialogResult = DialogResult.Cancel;
        actions.Controls.AddRange([ok, cancel]);
        grid.Controls.Add(actions, 0, grid.RowCount - 1);
        form.AcceptButton = ok;
        form.CancelButton = cancel;
        form.Controls.Add(grid);

        var result = form.ShowDialog(owner);
        foreach (var field in fields)
        {
            grid.Controls.Remove(field.Input);
        }
        return result;
    }

    public static string? AskName(Form owner, string title, string initial = "")
    {
        using var name = TextInput(L.T("名称", "Name"), initial);
        name.MaxLength = 80;
        name.SelectAll();
        if (ShowFields(owner, title, (name.AccessibleName!, name)) != DialogResult.OK)
        {
            return null;
        }

        var value = name.Text.Trim();
        if (value.Length != 0)
        {
            return value;
        }

        MessageDialog.Show(owner, title, L.T("请输入名称。", "Enter a name."), L.T("确定", "OK"));
        return null;
    }
}
