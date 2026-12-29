using ClickFlow.Core;
using ClickFlow.UI.Controls;

namespace ClickFlow.UI;

internal sealed class HelpDialog : Form
{
    public HelpDialog(Func<HotkeyAction, string> keyLabel)
    {
        SuspendLayout();
        Text = AccessibleName = L.T("使用帮助 · 轻录", "Help · ClickFlow");
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = false;
        ShowInTaskbar = false;
        BackColor = Theme.Bg;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96F, 96F);
        ClientSize = new Size(706, 584);
        MinimumSize = new Size(422, 320);
        Padding = new Padding(20, 14, 20, 12);

        var title = new Label
        {
            Text = L.T("使用帮助", "Help"),
            Font = Theme.Hero, ForeColor = Theme.Text,
            Dock = DockStyle.Top, Height = 52
        };
        var footer = new Panel { Dock = DockStyle.Bottom, Height = 54, TabIndex = 1 };
        var close = new FlatButton
        {
            Text = L.T("关闭", "Close"), Style = FlatButtonStyle.Solid,
            AccentColor = Theme.Blue, Width = 98, Dock = DockStyle.Right
        };
        close.Click += (_, _) => Close();
        footer.Padding = new Padding(0, 14, 0, 0);
        footer.Controls.Add(new Label
        {
            Text = L.T("PgUp / PgDn 翻页   ·   Esc 关闭", "PgUp / PgDn to scroll   ·   Esc to close"),
            Dock = DockStyle.Fill, Font = Theme.BodySmall, TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = Theme.Muted, AutoEllipsis = true
        });
        footer.Controls.Add(close);

        // Use a native document so the keyboard, selection, screen readers and
        // text wrapping keep working even on a short display or at large DPI.
        var card = new RoundedPanel
        {
            Dock = DockStyle.Fill, FillColor = Theme.Surface, BorderColor = Theme.BorderSoft,
            Padding = new Padding(18, 14, 12, 14), TabIndex = 0
        };
        var guide = new RichTextBox
        {
            AccessibleName = L.T("快捷键与操作说明", "Shortcuts and instructions"),
            Dock = DockStyle.Fill, BackColor = Theme.Surface, ForeColor = Theme.TextSoft,
            BorderStyle = BorderStyle.None, ReadOnly = true, DetectUrls = false,
            Font = Theme.Body, ScrollBars = RichTextBoxScrollBars.Vertical,
            WordWrap = true, AcceptsTab = false, TabIndex = 0
        };
        card.Controls.Add(guide);
        Controls.Add(card);
        Controls.Add(title);
        Controls.Add(footer);
        ResumeLayout(true);

        void Write(string text, Font font, Color color)
        {
            guide.SelectionFont = font;
            guide.SelectionColor = color;
            guide.SelectedText = text;
        }
        void Heading(string text) => Write(text + "\n", Theme.Heading, Theme.Text);
        void Body(string text) => Write(text + "\n", Theme.Body, Theme.TextSoft);
        void Shortcut(string key, string action)
        {
            Write(key + "    ", Theme.BodyBold, Theme.Blue);
            Body(action);
        }

        Heading(L.T("当前全局快捷键", "Active global shortcuts"));
        Shortcut(keyLabel(HotkeyAction.Stop), L.T("停止录制、回放或连点", "Stop recording, playback or auto click"));
        Shortcut(keyLabel(HotkeyAction.Record), L.T("开始或停止录制", "Start or stop recording"));
        Shortcut(keyLabel(HotkeyAction.Play), L.T("回放选中的录制，或停止回放", "Play the selected recording or stop playback"));
        Shortcut(keyLabel(HotkeyAction.AutoClick), L.T("开始或停止自动连点", "Start or stop auto click"));
        Shortcut(keyLabel(HotkeyAction.Capture), L.T("立即获取指针坐标", "Pick the current pointer position"));
        Body(L.T("“—”表示按键不可用。可在设置中更改快捷键。", "A dash means a key is unavailable. Change shortcuts in Settings."));

        Heading(L.T("\n在主窗口中", "\nIn the main window"));
        Shortcut("Ctrl+Tab", L.T("切换录制与自动连点", "Switch between Macro and Auto click"));
        Shortcut("Ctrl+F", L.T("搜索录制。按 Esc 清空搜索", "Find a recording. Esc clears the search"));
        Shortcut("Ctrl+O  /  Ctrl+H", L.T("导入录制 / 打开帮助", "Import a recording / open help"));
        Shortcut("↑ ↓  /  ← →", L.T("在历史列表中切换录制 / 收起或展开步骤", "Select a history item / collapse or expand its steps"));
        Shortcut("Delete", L.T("确认后删除该录制及本地文件", "Confirm deletion of the recording and its local file"));

        Heading(L.T("\n开始之前", "\nBefore starting"));
        Body(L.T("录制会保存鼠标和键盘操作。请避开密码和隐私内容。回放前核对目标窗口与坐标，仅使用可信文件。",
            "Recordings store mouse and keyboard actions. Avoid passwords and private information. Check the target and coordinates, and play only files you trust."));
        Body(L.T("回放时按 Esc 急停。未拖动时也可以单击顶部悬浮条的停止区。请勿用于管理员窗口、UAC 或锁屏界面。",
            "Press Esc to stop playback. Outside a drag, you can also click Stop in the top bar. Avoid elevated windows, UAC prompts and the lock screen."));
        Body(L.T("连点次数为 0 时会持续运行。单击取点按钮后有 3 秒时间移动指针，请先核对显示的坐标。",
            "A click count of 0 runs until stopped. The pick button gives you 3 seconds to move the pointer. Check the displayed coordinates first."));
        guide.Select(0, 0);
        guide.ScrollToCaret();
        ActiveControl = guide;
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        WindowEffects.ApplyDarkChrome(this);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData != Keys.Escape) return base.ProcessCmdKey(ref msg, keyData);
        Close();
        return true;
    }
}
