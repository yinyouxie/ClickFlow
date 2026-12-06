using ClickFlow.Core;

namespace ClickFlow.UI;

internal sealed partial class MainForm
{
    private void ApplyTheme(ThemePalette palette)
    {
        if (_state != RunState.Idle)
        {
            ShowToast("请先停止当前操作", 2);
            return;
        }

        var previous = Theme.CurrentPalette;
        Theme.Apply(palette);
        BackColor = Theme.Bg;
        UpdateBackdrop();
        WindowEffects.ApplyDarkChrome(this);
        Theme.RecolorControlTree(this, previous, palette);

        _settings.ThemeId = palette.Id;
        _settings.CustomThemeArgb = palette.Id == "custom" ? palette.Bg.ToArgb() : 0;

        Invalidate(true);
        Refresh();
        RefreshShell();
        var name = L.S(palette.Name);
        ShowToast(L.T($"背景已切换 · {name}", $"Theme applied · {name}"), 2.5);
    }
}
