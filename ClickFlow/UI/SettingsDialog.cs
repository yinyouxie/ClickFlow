using System.Drawing.Drawing2D;
using ClickFlow.Core;
using ClickFlow.UI.Controls;

namespace ClickFlow.UI;

internal sealed class SettingsDialog : Form
{
    private readonly AppSettings _settings;
    private readonly List<PaletteSwatch> _swatches = new();
    private readonly SegmentedControl _fontScale;
    private readonly SegmentedControl _language;
    private readonly SegmentedControl _startupPage;
    private readonly ModernCheckBox _checkUpdates;
    private readonly ModernCheckBox _recordMovesSetting;
    private readonly ModernCheckBox _restoreCursorSetting;
    private readonly Label _updateStatus;
    private readonly FlatButton _checkUpdateButton;
    private readonly FlatButton _releaseButton;
    private readonly FlatButton _installUpdateButton;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly bool _canInstallUpdate;
    private UpdateCheckResult? _update;
    private readonly Panel _content;
    private ThemePalette _selectedPalette;
    private Image? _backdrop;

    public SettingsDialog(AppSettings settings, Action<Form> configureHotkeys, bool canInstallUpdate)
    {
        _settings = settings;
        _canInstallUpdate = canInstallUpdate && AppUpdate.CanUpdateInPlace;
        _selectedPalette = Theme.CurrentPalette;

        SuspendLayout();
        Text = "设置 · 轻录";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        BackColor = Theme.Bg;
        BackgroundImageLayout = ImageLayout.Stretch;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96F, 96F);
        ClientSize = new Size(840, 700);
        Padding = new Padding(24, 16, 24, 18);

        var title = new Label
        {
            Text = "设置",
            Font = Theme.Hero,
            ForeColor = Theme.Text,
            BackColor = Color.Transparent,
            Dock = DockStyle.Top,
            Height = 40
        };
        var subtitle = new Label
        {
            Text = "外观、通用行为和版本更新都集中在这里。",
            Font = Theme.Body,
            ForeColor = Theme.Muted,
            BackColor = Color.Transparent,
            Dock = DockStyle.Top,
            Height = 28
        };
        var headerSpacer = new Panel { Dock = DockStyle.Top, Height = 8, BackColor = Color.Transparent };

        var footer = new Panel { Dock = DockStyle.Bottom, Height = 68, BackColor = Color.Transparent };
        footer.Paint += (_, e) =>
        {
            using var pen = new Pen(Theme.BorderSoft, 1);
            e.Graphics.DrawLine(pen, 0, 0, footer.Width, 0);
        };

        var save = new FlatButton
        {
            Text = "保存",
            Style = FlatButtonStyle.Solid,
            AccentColor = Theme.Green,
            Size = new Size(108, 40)
        };
        save.Click += (_, _) => { DialogResult = DialogResult.OK; Close(); };

        var cancel = new FlatButton
        {
            Text = "取消",
            Style = FlatButtonStyle.Ghost,
            Size = new Size(96, 40)
        };
        cancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };

        footer.Controls.Add(save);
        footer.Controls.Add(cancel);
        footer.Resize += (_, _) =>
        {
            var right = footer.ClientSize.Width - 24;
            save.Left = Math.Max(0, right - save.Width);
            cancel.Left = Math.Max(0, save.Left - cancel.Width - 10);
            save.Top = 14;
            cancel.Top = 14;
        };

        _content = new Panel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            BackColor = Color.Transparent,
            Padding = new Padding(0, 0, 18, 0)
        };
        var content = _content;
        var flow = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            BackColor = Color.Transparent,
            Margin = new Padding(0),
            Padding = new Padding(0)
        };
        content.Controls.Add(flow);
        content.Resize += (_, _) =>
        {
            var width = Math.Max(1, content.ClientSize.Width - content.Padding.Horizontal - LogicalToDeviceUnits(16));
            flow.Width = width;
            foreach (Control card in flow.Controls)
            {
                card.Width = width;
            }
        };

        var appearance = BuildAppearance(out _fontScale);
        var general = BuildGeneral(
            out _language,
            out _startupPage,
            out _checkUpdates,
            out _recordMovesSetting,
            out _restoreCursorSetting);
        var data = BuildData();
        var about = BuildAbout(
            out _updateStatus,
            out _checkUpdateButton,
            out _releaseButton,
            out _installUpdateButton);

        flow.Controls.Add(appearance);
        flow.Controls.Add(general);
        flow.Controls.Add(BuildHotkeys(configureHotkeys));
        flow.Controls.Add(data);
        flow.Controls.Add(about);

        _checkUpdateButton.Click += async (_, _) => await CheckUpdatesAsync();
        _releaseButton.Click += (_, _) => UpdateChecker.OpenReleasePage(
            _update?.ReleaseUrl ?? UpdateChecker.ReleasePage);
        _installUpdateButton.Click += async (_, _) => await InstallUpdateAsync();

        Controls.Add(content);
        Controls.Add(footer);
        Controls.Add(headerSpacer);
        Controls.Add(subtitle);
        Controls.Add(title);
        ResumeLayout(true);

        _fontScale.SelectedIndex = ScaleIndex(settings.UiScale);
        _language.SelectedIndex = string.Equals(
            settings.Language,
            "en-US",
            StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        _startupPage.SelectedIndex = string.Equals(
            settings.StartupPage,
            "auto",
            StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        _checkUpdates.Checked = settings.CheckUpdatesOnStartup;
        L.Apply(this);
    }

    public ThemePalette SelectedPalette => _selectedPalette;

    public double UiScale => _fontScale.SelectedIndex switch
    {
        0 => 0.94,
        2 => 1.06,
        _ => 1.0
    };

    public string Language => _language.SelectedIndex == 1 ? "en-US" : "zh-CN";

    public string StartupPage => _startupPage.SelectedIndex == 1 ? "auto" : "macro";

    public bool CheckUpdatesOnStartup => _checkUpdates.Checked;
    public string? RestoreDirectory { get; private set; }
    public StagedUpdate? PreparedUpdate { get; private set; }

    public bool RecordMouseMoves => _recordMovesSetting.Checked;

    public bool RestoreCursor => _restoreCursorSetting.Checked;

    private RoundedPanel BuildHotkeys(Action<Form> configure)
    {
        var card = SectionCard(L.T("快捷键", "Shortcuts"),
            L.T("为录制、回放、急停、连点和取坐标设置全局按键。", "Set keys for recording, playback, stopping, auto click and position capture."), 122);
        var button = new FlatButton
        {
            Text = L.T("自定义快捷键…", "Customize shortcuts…"),
            Style = FlatButtonStyle.Ghost, Size = new Size(205, 36), Location = new Point(18, 70)
        };
        button.Click += (_, _) => configure(this);
        card.Controls.Add(button);
        return card;
    }

    public bool RestartRequired =>
        Math.Abs(UiScale - Math.Clamp(_settings.UiScale, 0.9, 1.1)) > 0.001 ||
        !string.Equals(Language, _settings.Language, StringComparison.OrdinalIgnoreCase);

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        WindowEffects.ApplyDarkChrome(this);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        var area = Screen.FromControl(this).WorkingArea;
        Size = new Size(Math.Min(Width, area.Width), Math.Min(Height, area.Height));
        Location = new Point(
            Math.Clamp(Left, area.Left, Math.Max(area.Left, area.Right - Width)),
            Math.Clamp(Top, area.Top, Math.Max(area.Top, area.Bottom - Height)));
        ActiveControl = null;
        _content.AutoScrollPosition = Point.Empty;
        UpdateBackdrop();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        UpdateBackdrop();
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _lifetime.Cancel();
        _lifetime.Dispose();
        BackgroundImage = null;
        _backdrop?.Dispose();
        _backdrop = null;
        base.OnFormClosed(e);
    }

    private void UpdateBackdrop()
    {
        var next = Theme.CreateBackdrop(ClientSize);
        var previous = _backdrop;
        _backdrop = next;
        BackgroundImage = next;
        if (previous != null && !ReferenceEquals(previous, next))
        {
            if (IsHandleCreated && !IsDisposed)
            {
                BeginInvoke(new Action(() =>
                {
                    if (!ReferenceEquals(BackgroundImage, previous))
                    {
                        previous.Dispose();
                    }
                }));
            }
            else
            {
                previous.Dispose();
            }
        }
    }

    private RoundedPanel BuildAppearance(out SegmentedControl fontScale)
    {
        var card = SectionCard(
            "外观",
            "选择背景配色和界面字号。支持纯白、浅色和渐变主题。",
            452);

        var swatchFlow = new FlowLayoutPanel
        {
            Location = new Point(18, 74),
            Size = new Size(760, 202),
            BackColor = Color.Transparent,
            WrapContents = true,
            AutoScroll = false,
            Padding = new Padding(0)
        };

        foreach (var palette in Theme.Presets)
        {
            var swatch = new PaletteSwatch(palette)
            {
                Selected = palette.Id == _selectedPalette.Id
            };
            swatch.Click += (_, _) => SelectPalette(palette);
            _swatches.Add(swatch);
            swatchFlow.Controls.Add(swatch);
        }

        card.Controls.Add(swatchFlow);

        var custom = new FlatButton
        {
            Text = "自定义颜色…",
            Style = FlatButtonStyle.Ghost,
            Size = new Size(146, 34),
            Location = new Point(18, 286)
        };
        custom.Click += (_, _) => ChooseCustomColor();
        card.Controls.Add(custom);

        var fontLabel = new Label
        {
            Text = "界面字号",
            Font = Theme.Body,
            ForeColor = Theme.TextSoft,
            BackColor = Color.Transparent,
            AutoSize = true,
            Location = new Point(18, 356)
        };
        card.Controls.Add(fontLabel);

        fontScale = new SegmentedControl
        {
            Items = new[] { "小", "标准", "大" },
            AccentColor = Theme.Blue,
            Size = new Size(224, 36),
            Location = new Point(104, 344)
        };
        card.Controls.Add(fontScale);

        var fontHint = new Label
        {
            Text = "重启后生效",
            Font = Theme.BodySmall,
            ForeColor = Theme.MutedDim,
            BackColor = Color.Transparent,
            AutoSize = true,
            Location = new Point(344, 354)
        };
        card.Controls.Add(fontHint);

        return card;
    }

    private RoundedPanel BuildGeneral(
        out SegmentedControl language,
        out SegmentedControl startupPage,
        out ModernCheckBox checkUpdates,
        out ModernCheckBox recordMoves,
        out ModernCheckBox restoreCursor)
    {
        var card = SectionCard(
            "通用",
            "启动时打开哪个页面，以及录制和回放时的默认行为。",
            330);

        var languageLabel = new Label
        {
            Text = "界面语言",
            Font = Theme.Body,
            ForeColor = Theme.TextSoft,
            BackColor = Color.Transparent,
            AutoSize = true,
            Location = new Point(18, 74)
        };
        card.Controls.Add(languageLabel);

        language = new SegmentedControl
        {
            Items = new[] { "简体中文", "English" },
            AccentColor = Theme.Blue,
            Size = new Size(240, 36),
            Location = new Point(104, 64)
        };
        card.Controls.Add(language);

        var startupLabel = new Label
        {
            Text = "启动页面",
            Font = Theme.Body,
            ForeColor = Theme.TextSoft,
            BackColor = Color.Transparent,
            AutoSize = true,
            Location = new Point(18, 124)
        };
        card.Controls.Add(startupLabel);

        startupPage = new SegmentedControl
        {
            Items = new[] { "宏录制", "自动连点" },
            AccentColor = Theme.Blue,
            Size = new Size(240, 36),
            Location = new Point(104, 112)
        };
        card.Controls.Add(startupPage);

        checkUpdates = new ModernCheckBox
        {
            Text = "启动时检查更新",
            Size = new Size(260, 26),
            Location = new Point(18, 176),
            AccentColor = Theme.Green,
            Checked = _settings.CheckUpdatesOnStartup
        };
        card.Controls.Add(checkUpdates);

        recordMoves = new ModernCheckBox
        {
            Text = "录制鼠标移动轨迹",
            Size = new Size(260, 26),
            Location = new Point(18, 214),
            AccentColor = Theme.Green,
            Checked = _settings.RecordMouseMoves
        };
        card.Controls.Add(recordMoves);

        restoreCursor = new ModernCheckBox
        {
            Text = "回放后恢复鼠标位置",
            Size = new Size(260, 26),
            Location = new Point(18, 254),
            AccentColor = Theme.Green,
            Checked = _settings.RestoreCursor
        };
        card.Controls.Add(restoreCursor);

        return card;
    }

    private RoundedPanel BuildData()
    {
        var card = SectionCard(
            L.T("本地记忆", "Local memory"),
            L.T("录制历史、设置和上次选中的宏保存在此目录。",
                "Recordings, settings and the selected macro are stored here."),
            188);

        var path = new Label
        {
            Text = LocalMemory.DataDirectory,
            Font = Theme.Mono,
            ForeColor = Theme.Muted,
            BackColor = Color.Transparent,
            AutoSize = false,
            Location = new Point(18, 78),
            Size = new Size(620, 26),
            AutoEllipsis = true
        };
        card.Controls.Add(path);

        var open = new FlatButton
        {
            Text = L.T("打开记忆目录", "Open memory folder"),
            Style = FlatButtonStyle.Ghost,
            Size = new Size(176, 36),
            Location = new Point(18, 118)
        };
        open.Click += (_, _) => LocalMemory.OpenDirectory();
        card.Controls.Add(open);

        var restore = new FlatButton
        {
            Text = L.T("恢复旧版录制", "Recover old recordings"),
            Style = FlatButtonStyle.Ghost,
            Size = new Size(188, 36),
            Location = new Point(206, 118)
        };
        restore.Click += (_, _) =>
        {
            using var folder = new FolderBrowserDialog
            {
                Description = L.T("选择旧版 ClickFlow 文件夹或其中的 data 文件夹",
                    "Choose the previous ClickFlow folder or its data folder"),
                UseDescriptionForTitle = true,
                ShowNewFolderButton = false
            };
            if (folder.ShowDialog(this) == DialogResult.OK)
            {
                RestoreDirectory = folder.SelectedPath;
                DialogResult = DialogResult.Retry;
            }
        };
        card.Controls.Add(restore);

        return card;
    }

    private RoundedPanel BuildAbout(
        out Label updateStatus,
        out FlatButton checkButton,
        out FlatButton releaseButton,
        out FlatButton installButton)
    {
        var card = SectionCard(
            "关于与更新",
            "轻录 ClickFlow · 本地录制与回放工具",
            200);

        var version = new Label
        {
            Text = L.T(
                $"当前版本 v{UpdateChecker.CurrentVersion}",
                $"Version v{UpdateChecker.CurrentVersion}"),
            Font = Theme.Body,
            ForeColor = Theme.TextSoft,
            BackColor = Color.Transparent,
            AutoSize = true,
            Location = new Point(18, 78)
        };
        card.Controls.Add(version);

        updateStatus = new Label
        {
            Text = "检查是否有新版本。",
            Font = Theme.BodySmall,
            ForeColor = Theme.MutedDim,
            BackColor = Color.Transparent,
            AutoEllipsis = true,
            Size = new Size(710, 26),
            Location = new Point(18, 112),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
        };
        card.Controls.Add(updateStatus);

        checkButton = new FlatButton
        {
            Text = "检查更新",
            Style = FlatButtonStyle.Tint,
            AccentColor = Theme.Blue,
            Size = new Size(128, 36),
            Location = new Point(18, 142)
        };
        card.Controls.Add(checkButton);

        releaseButton = new FlatButton
        {
            Text = "打开发布页",
            Style = FlatButtonStyle.Ghost,
            Size = new Size(132, 36),
            Location = new Point(158, 142)
        };
        card.Controls.Add(releaseButton);

        installButton = new FlatButton
        {
            Text = L.T("下载并安装", "Download and install"),
            Style = FlatButtonStyle.Solid, AccentColor = Theme.Green,
            Size = new Size(195, 36), Location = new Point(302, 142), Enabled = false
        };
        card.Controls.Add(installButton);

        return card;
    }

    private static RoundedPanel SectionCard(string title, string subtitle, int height)
    {
        var card = new RoundedPanel
        {
            Width = 760,
            Height = height,
            Margin = new Padding(0, 0, 0, 14),
            Radius = 16,
            FillColor = Theme.Surface,
            BorderColor = Theme.BorderSoft
        };

        var titleLabel = new Label
        {
            Text = title,
            Font = Theme.LabelBold,
            ForeColor = Theme.Text,
            BackColor = Color.Transparent,
            AutoSize = true,
            Location = new Point(18, 14)
        };
        var subtitleLabel = new Label
        {
            Text = subtitle,
            Font = Theme.BodySmall,
            ForeColor = Theme.Muted,
            BackColor = Color.Transparent,
            AutoSize = true,
            Location = new Point(18, 40)
        };
        card.Controls.Add(titleLabel);
        card.Controls.Add(subtitleLabel);
        return card;
    }

    private void SelectPalette(ThemePalette palette)
    {
        _selectedPalette = palette;
        foreach (var swatch in _swatches)
        {
            swatch.Selected = swatch.Palette.Id == palette.Id;
        }
    }

    private void ChooseCustomColor()
    {
        using var dialog = new ColorDialog
        {
            FullOpen = true,
            AnyColor = true,
            Color = _selectedPalette.Bg
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        _selectedPalette = Theme.FromBackground("自定义背景", dialog.Color);
        foreach (var swatch in _swatches)
        {
            swatch.Selected = false;
        }
    }

    private async Task CheckUpdatesAsync()
    {
        _checkUpdateButton.Enabled = false;
        _releaseButton.Enabled = false;
        _installUpdateButton.Enabled = false;
        _updateStatus.ForeColor = Theme.Muted;
        _updateStatus.Text = L.T("正在检查…", "Checking…");

        try
        {
            var result = await UpdateChecker.CheckAsync(_lifetime.Token);
            if (IsDisposed || Disposing)
            {
                return;
            }

            _update = result;
            if (result.Error != null)
            {
                _updateStatus.ForeColor = Theme.Amber;
                _updateStatus.Text = L.T("检查失败：", "Check failed: ") + result.Error;
            }
            else if (result.HasUpdate)
            {
                _updateStatus.ForeColor = Theme.Green;
                _updateStatus.Text = L.T(
                    $"发现新版本 v{result.LatestVersion}",
                    $"New version v{result.LatestVersion} available");
                _installUpdateButton.Enabled = _canInstallUpdate && result.Assets != null;
            }
            else
            {
                _updateStatus.ForeColor = Theme.Muted;
                _updateStatus.Text = L.T(
                    $"已是最新版本 v{result.CurrentVersion}",
                    $"Up to date: v{result.CurrentVersion}");
            }

            _releaseButton.Enabled = true;
        }
        catch (OperationCanceledException)
        {
            if (!IsDisposed) _updateStatus.Text = L.T("检查已取消", "Check cancelled");
        }
        catch (Exception ex)
        {
            if (!IsDisposed)
            {
                _updateStatus.ForeColor = Theme.Amber;
                _updateStatus.Text = L.T("检查失败：", "Check failed: ") + ex.Message;
            }
        }
        finally
        {
            if (!IsDisposed) _checkUpdateButton.Enabled = _releaseButton.Enabled = true;
        }
    }

    private async Task InstallUpdateAsync()
    {
        if (!_canInstallUpdate || _update?.Assets is not { } assets)
        {
            return;
        }
        var title = L.T($"安装 v{assets.Version}", $"Install v{assets.Version}");
        if (!MessageDialog.Show(this, title,
            L.T("下载并校验后将重启轻录，沿用本地录制和设置。",
                "ClickFlow will check the download and restart with your local recordings and settings."),
            L.T("下载安装", "Install"), L.T("取消", "Cancel")))
        {
            return;
        }

        _checkUpdateButton.Enabled = _releaseButton.Enabled = _installUpdateButton.Enabled = false;
        _updateStatus.ForeColor = Theme.Muted;
        _updateStatus.Text = L.T("正在下载更新…", "Downloading update…");
        var token = _lifetime.Token;
        var progress = new Progress<int>(percent =>
        {
            if (!IsDisposed && !token.IsCancellationRequested)
            {
                _updateStatus.Text = percent == 100
                    ? L.T("正在校验程序…", "Verifying the executable…")
                    : L.T($"正在下载更新 · {percent}%", $"Downloading update · {percent}%");
            }
        });
        try
        {
            var update = await AppUpdate.PrepareAsync(assets, progress, token);
            if (IsDisposed || token.IsCancellationRequested)
            {
                AppUpdate.Cleanup(update.Install, update.Id);
                return;
            }
            PreparedUpdate = update;
            DialogResult = DialogResult.Yes;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // Closing the settings window cancels a download in progress.
        }
        catch (Exception ex)
        {
            if (!IsDisposed)
            {
                _updateStatus.ForeColor = Theme.Amber;
                _updateStatus.Text = L.T("更新失败 · 可以重试", "Update failed · try again");
                MessageDialog.Show(this, title, ex.Message, L.T("确定", "OK"), danger: true);
            }
        }
        finally
        {
            if (!IsDisposed)
            {
                _checkUpdateButton.Enabled = _releaseButton.Enabled = _installUpdateButton.Enabled = true;
            }
        }
    }

    private static int ScaleIndex(double scale) =>
        scale < 0.97 ? 0 : scale > 1.03 ? 2 : 1;

    private sealed class PaletteSwatch : Control
    {
        public PaletteSwatch(ThemePalette palette)
        {
            Palette = palette;
            Text = palette.Name;
            Size = new Size(178, 48);
            Margin = new Padding(0, 0, 8, 8);
            Cursor = Cursors.Hand;
            Font = Theme.BodySmall;
            AccessibleRole = AccessibleRole.PushButton;
            AccessibleName = palette.Name;
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.UserPaint |
                ControlStyles.SupportsTransparentBackColor |
                ControlStyles.ResizeRedraw,
                true);
            BackColor = Color.Transparent;
        }

        public ThemePalette Palette { get; }

        private bool _selected;

        public bool Selected
        {
            get => _selected;
            set
            {
                if (_selected == value)
                {
                    return;
                }

                _selected = value;
                Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var rect = new RectangleF(1, 1, Width - 2, Height - 2);
            using (var path = Theme.Rounded(rect, 10))
            using (var brush = new SolidBrush(Palette.Bg))
            {
                e.Graphics.FillPath(brush, path);
            }

            Theme.DrawRounded(
                e.Graphics,
                rect,
                10,
                _selected ? Theme.Blue : Theme.Border,
                _selected ? 2f : 1f);

            using (var swatch = new SolidBrush(Palette.Border))
            {
                e.Graphics.FillEllipse(swatch, 12, Height / 2f - 7, 14, 14);
            }

            var swatchText = Theme.Contrast(Palette.Bg);
            TextRenderer.DrawText(
                e.Graphics,
                L.S(Palette.Name),
                Font,
                new Rectangle(34, 0, Width - 46, Height),
                swatchText,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);

            if (_selected)
            {
                Theme.DrawGlyph(
                    e.Graphics,
                    Glyph.Check,
                    new RectangleF(Width - 24, Height / 2f - 7, 14, 14),
                    swatchText,
                    2f);
            }
        }
    }
}
