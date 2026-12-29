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
    private readonly SegmentedControl _sections;
    private readonly Label _pendingTheme;
    private ThemePalette _selectedPalette;
    private Image? _backdrop;

    public SettingsDialog(AppSettings settings, Action<Form> configureHotkeys, bool canInstallUpdate)
    {
        _settings = settings;
        _canInstallUpdate = canInstallUpdate && AppUpdate.CanUpdateInPlace;
        _selectedPalette = Theme.CurrentPalette;

        SuspendLayout();
        Text = "设置 · 轻录";
        FormBorderStyle = FormBorderStyle.Sizable;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        BackColor = Theme.Bg;
        BackgroundImageLayout = ImageLayout.Stretch;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96F, 96F);
        ClientSize = new Size(786, 642);
        MinimumSize = new Size(558, 396);
        Padding = new Padding(18, 14, 18, 8);
        DoubleBuffered = true;

        var header = new TableLayoutPanel
        {
            Dock = DockStyle.Top, Height = 62, ColumnCount = 2, RowCount = 1,
            Padding = new Padding(0, 0, 0, 12), BackColor = Color.Transparent, TabIndex = 0
        };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.Controls.Add(new Label
        {
            Text = "设置", Font = Theme.Hero, ForeColor = Theme.Text, BackColor = Color.Transparent,
            AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 0, 20, 0)
        }, 0, 0);
        _sections = new SegmentedControl
        {
            Items = ["外观", L.T("通用与快捷键", "Preferences"), L.T("数据与更新", "Data & updates")],
            Icons = [Glyph.Palette, Glyph.Sliders, Glyph.Open],
            ShowAccentBar = true, Dock = DockStyle.Fill, Font = Theme.BodyBold,
            AccessibleName = L.T("设置分类", "Settings categories"), Margin = new Padding(0)
        };
        header.Controls.Add(_sections, 1, 0);

        var footer = new Panel { Dock = DockStyle.Bottom, TabIndex = 2, Height = 64, BackColor = Color.Transparent };
        footer.Paint += (_, e) =>
        {
            using var pen = new Pen(Theme.BorderSoft, 1);
            e.Graphics.DrawLine(pen, 0, 0, footer.Width, 0);
        };

        var save = new FlatButton
        {
            Text = "保存",
            Style = FlatButtonStyle.Solid,
            AccentColor = Theme.Blue,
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

        _pendingTheme = new Label
        {
            AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft, Font = Theme.BodySmall,
            ForeColor = Theme.Muted, BackColor = Color.Transparent, UseMnemonic = false
        };
        footer.Controls.Add(_pendingTheme);
        footer.Controls.Add(save);
        footer.Controls.Add(cancel);
        footer.Resize += (_, _) =>
        {
            var gap = LogicalToDeviceUnits(8);
            save.Left = Math.Max(0, footer.ClientSize.Width - save.Width);
            cancel.Left = Math.Max(0, save.Left - cancel.Width - gap);
            save.Top = cancel.Top = Math.Max(0, (footer.ClientSize.Height - save.Height) / 2);
            _pendingTheme.SetBounds(0, 0, Math.Max(0, cancel.Left - gap), footer.Height);
        };

        _content = new Panel
        {
            TabIndex = 1,
            Dock = DockStyle.Fill,
            AutoScroll = true,
            BackColor = Color.Transparent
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

        var shortcuts = BuildHotkeys(configureHotkeys);
        flow.Controls.AddRange([appearance, general, shortcuts, data, about]);
        _sections.SelectedIndexChanged += (_, _) => ShowSection();
        ShowSection();

        void ShowSection()
        {
            _content.AutoScrollPosition = Point.Empty;
            flow.SuspendLayout();
            appearance.Visible = _sections.SelectedIndex == 0;
            general.Visible = shortcuts.Visible = _sections.SelectedIndex == 1;
            data.Visible = about.Visible = _sections.SelectedIndex == 2;
            flow.ResumeLayout(true);
            DescribeSelection();
        }
        content.ClientSizeChanged += (_, _) =>
        {
            var width = Math.Max(0, content.ClientSize.Width - LogicalToDeviceUnits(10));
            flow.SuspendLayout();
            foreach (Control card in flow.Controls)
            {
                card.Width = width;
            }
            flow.ResumeLayout(true);
        };

        _checkUpdateButton.Click += async (_, _) => await CheckUpdatesAsync();
        _releaseButton.Click += (_, _) => UpdateChecker.OpenReleasePage(
            _update?.ReleaseUrl ?? UpdateChecker.ReleasePage);
        _installUpdateButton.Click += async (_, _) => await InstallUpdateAsync();

        Controls.Add(content);
        Controls.Add(footer);
        Controls.Add(header);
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

    private void DescribeSelection()
    {
        _pendingTheme.Text = _sections.SelectedIndex switch
        {
            0 => L.T("所选主题 · ", "Selected theme · ") + L.S(_selectedPalette.Name),
            1 => L.T("语言和字号在重启后生效", "Restart to apply language and font size"),
            _ => L.T("录制和设置保存在本机", "Recordings and settings stay on this PC")
        };
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData is (Keys.Control | Keys.Tab) or (Keys.Control | Keys.Shift | Keys.Tab))
        {
            var length = _sections.Items.Length;
            _sections.SelectedIndex = (_sections.SelectedIndex + (keyData.HasFlag(Keys.Shift) ? -1 : 1) + length) % length;
            _sections.Focus();
            return true;
        }
        if (keyData == Keys.Escape)
        {
            DialogResult = DialogResult.Cancel;
            Close();
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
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
            Style = FlatButtonStyle.Outline, Icon = Glyph.Keyboard, Size = new Size(244, 36), Location = new Point(18, 70)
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
        ActiveControl = _sections;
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
        if (IsDisposed || Disposing || _backdrop?.Size == ClientSize) return;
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
            L.T("选择背景主题，保存后应用。", "Choose a background theme and save to apply."),
            374);

        var themeType = new SegmentedControl
        {
            Items = [L.T("渐变", "Gradients"), L.T("纯色", "Solid colors")],
            SelectedIndex = _selectedPalette.HasGradient || _selectedPalette.Id == "custom" ? 0 : 1,
            AccessibleName = L.T("主题类别", "Theme category"),
            AccentColor = Theme.Blue,
            Font = Theme.Body,
            Size = new Size(246, 36),
            Location = new Point(18, 68)
        };

        var swatchFlow = new FlowLayoutPanel
        {
            TabStop = false,
            BackColor = Color.Transparent,
            WrapContents = true,
            AutoScroll = false,
            Padding = new Padding(0)
        };

        foreach (var palette in Theme.Presets.OrderBy(palette => palette.IsLight))
        {
            var swatch = new PaletteSwatch(palette)
            {
                Selected = palette.Id == _selectedPalette.Id
            };
            swatch.Click += (_, _) => SelectPalette(palette);
            _swatches.Add(swatch);
            swatchFlow.Controls.Add(swatch);
        }

        var custom = new FlatButton
        {
            Text = "自定义颜色…",
            Style = FlatButtonStyle.Outline,
            AccentColor = Theme.Blue,
            Icon = Glyph.Palette,
            Font = Theme.BodySmall,
            Size = new Size(154, 32),
            Radius = 8
        };
        custom.Click += (_, _) => ChooseCustomColor();

        var fontRow = new TableLayoutPanel
        {
            ColumnCount = 3,
            RowCount = 1,
            BackColor = Color.Transparent
        };
        fontRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        fontRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 200));
        fontRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        fontRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var fontLabel = new Label
        {
            Text = "界面字号",
            Font = Theme.Body,
            ForeColor = Theme.TextSoft,
            BackColor = Color.Transparent,
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 0, 16, 0)
        };

        fontScale = new SegmentedControl
        {
            Items = new[] { "小", "标准", "大" },
            AccentColor = Theme.Blue,
            AccessibleName = L.T("界面字号", "Font size"),
            Dock = DockStyle.Fill,
            Margin = new Padding(0)
        };

        var fontHint = new Label
        {
            Text = "重启后生效",
            Font = Theme.BodySmall,
            ForeColor = Theme.Muted,
            BackColor = Color.Transparent,
            AutoEllipsis = true,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = new Padding(14, 0, 0, 0)
        };
        fontRow.Controls.Add(fontLabel, 0, 0);
        fontRow.Controls.Add(fontScale, 1, 0);
        fontRow.Controls.Add(fontHint, 2, 0);

        card.Controls.Add(themeType);
        card.Controls.Add(swatchFlow);
        card.Controls.Add(custom);
        card.Controls.Add(fontRow);
        var laidOutWidth = -1;
        var laidOutDpi = 0;
        card.ClientSizeChanged += (_, _) => FitAppearance();
        card.DpiChangedAfterParent += (_, _) =>
        {
            laidOutDpi = 0;
            FitAppearance();
        };
        themeType.SelectedIndexChanged += (_, _) =>
        {
            var pagePosition = _content.AutoScrollPosition;
            ShowThemeGroup();
            _content.AutoScrollPosition = new Point(0, -pagePosition.Y);
        };
        ShowThemeGroup();

        return card;

        void ShowThemeGroup()
        {
            var showGradients = themeType.SelectedIndex == 0;
            swatchFlow.SuspendLayout();
            foreach (var swatch in _swatches)
            {
                swatch.Visible = swatch.Palette.HasGradient == showGradients;
            }
            laidOutWidth = -1;
            FitAppearance();
            swatchFlow.ResumeLayout(true);
        }

        void FitAppearance()
        {
            if (laidOutWidth == card.ClientSize.Width && laidOutDpi == card.DeviceDpi)
            {
                return;
            }
            laidOutWidth = card.ClientSize.Width;
            laidOutDpi = card.DeviceDpi;

            int Scale(int units) => (int)Math.Round(units * laidOutDpi / 96f);
            var inset = Scale(18);
            var gap = Scale(8);
            var available = Math.Max(1, laidOutWidth - 2 * inset);
            var columns = Math.Clamp((available + gap) / (Scale(140) + gap), 1, 4);
            var width = (available - (columns - 1) * gap) / columns;
            var height = Scale(52);
            var tiles = _swatches.Where(swatch => swatch.Palette.HasGradient == (themeType.SelectedIndex == 0)).ToArray();
            var rows = (tiles.Length + columns - 1) / columns;

            swatchFlow.SuspendLayout();
            swatchFlow.SetBounds(inset, Scale(112), available, rows * height + (rows - 1) * gap);
            for (var index = 0; index < tiles.Length; ++index)
            {
                var lastColumn = index % columns == columns - 1;
                var lastRow = index / columns == rows - 1;
                tiles[index].Size = new Size(width, height);
                tiles[index].Margin = new Padding(0, 0, lastColumn ? 0 : gap, lastRow ? 0 : gap);
            }
            swatchFlow.ResumeLayout(true);
            themeType.SetBounds(inset, Scale(68), Scale(246), Scale(36));
            custom.Size = new Size(Scale(154), Scale(32));
            custom.Location = new Point(inset, swatchFlow.Bottom + Scale(12));
            fontRow.ColumnStyles[1].Width = Scale(244);
            fontRow.SetBounds(inset, custom.Bottom + Scale(14), available, Scale(36));
            card.Height = fontRow.Bottom + Scale(18);
        }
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
            AccessibleName = L.T("界面语言", "Language"),
            AccentColor = Theme.Blue,
            Size = new Size(240, 36),
            Location = new Point(132, 64)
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
            AccessibleName = L.T("启动页面", "Start page"),
            AccentColor = Theme.Blue,
            Size = new Size(240, 36),
            Location = new Point(132, 112)
        };
        card.Controls.Add(startupPage);

        checkUpdates = new ModernCheckBox
        {
            Text = "启动时检查更新",
            Size = new Size(390, 30),
            Location = new Point(18, 176),
            AccentColor = Theme.Blue,
            Checked = _settings.CheckUpdatesOnStartup
        };
        card.Controls.Add(checkUpdates);

        recordMoves = new ModernCheckBox
        {
            Text = "录制鼠标移动轨迹",
            Size = new Size(390, 30),
            Location = new Point(18, 214),
            AccentColor = Theme.Blue,
            Checked = _settings.RecordMouseMoves
        };
        card.Controls.Add(recordMoves);

        restoreCursor = new ModernCheckBox
        {
            Text = "回放后恢复鼠标位置",
            Size = new Size(390, 30),
            Location = new Point(18, 254),
            AccentColor = Theme.Blue,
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
            UseMnemonic = false,
            ForeColor = Theme.Muted,
            BackColor = Color.Transparent,
            AutoSize = false,
            Location = new Point(18, 78),
            Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right,
            Size = new Size(724, 26),
            AutoEllipsis = true
        };
        card.Controls.Add(path);

        var open = new FlatButton
        {
            Text = L.T("打开记忆目录", "Open folder"),
            Style = FlatButtonStyle.Outline, Icon = Glyph.Open,
            Size = new Size(184, 36),
            Location = new Point(18, 118)
        };
        open.Click += (_, _) => LocalMemory.OpenDirectory();
        card.Controls.Add(open);

        var restore = new FlatButton
        {
            Text = L.T("恢复旧版录制", "Recover recordings"),
            Style = FlatButtonStyle.Outline, Icon = Glyph.History,
            Size = new Size(234, 36),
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
            Text = L.T("检查更新", "Check now"),
            Style = FlatButtonStyle.Tint,
            AccentColor = Theme.Blue,
            Font = Theme.Body, Size = new Size(134, 36),
            Location = new Point(18, 142)
        };
        card.Controls.Add(checkButton);

        releaseButton = new FlatButton
        {
            Text = L.T("打开发布页", "Releases"),
            Style = FlatButtonStyle.Ghost,
            Font = Theme.Body, Size = new Size(114, 36),
            Location = new Point(156, 142)
        };
        card.Controls.Add(releaseButton);

        installButton = new FlatButton
        {
            Text = L.T("下载并安装", "Download and install"),
            Style = FlatButtonStyle.Solid, AccentColor = Theme.Blue, Font = Theme.Body,
            Size = new Size(184, 36), Location = new Point(274, 142), Enabled = false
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
            Radius = 11,
            FillColor = Theme.Surface,
            BorderColor = Theme.Border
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
            AutoEllipsis = true, Size = new Size(724, 24),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            Location = new Point(18, 40)
        };
        card.Controls.Add(titleLabel);
        card.Controls.Add(subtitleLabel);
        return card;
    }

    private void SelectPalette(ThemePalette palette)
    {
        _selectedPalette = palette;
        DescribeSelection();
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

        SelectPalette(Theme.FromBackground(L.T("自定义背景", "Custom background"), dialog.Color));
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
            Text = L.S(palette.Name);
            Cursor = Cursors.Hand;
            Font = Theme.BodyBold;
            AccessibleRole = AccessibleRole.RadioButton;
            AccessibleName = Text;
            TabStop = true;
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.UserPaint |
                ControlStyles.SupportsTransparentBackColor |
                ControlStyles.ResizeRedraw |
                ControlStyles.Selectable,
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
                if (IsHandleCreated)
                {
                    AccessibilityNotifyClients(AccessibleEvents.StateChange, -1);
                }
            }
        }

        protected override AccessibleObject CreateAccessibilityInstance() => new SwatchAccessibleObject(this);

        private sealed class SwatchAccessibleObject(PaletteSwatch owner) : ControlAccessibleObject(owner)
        {
            public override AccessibleStates State =>
                base.State | (owner.Selected ? AccessibleStates.Checked : AccessibleStates.None);

            public override string? DefaultAction => L.T("选择", "Select");

            public override void DoDefaultAction()
            {
                if (owner.Enabled && owner.Visible)
                {
                    owner.Focus();
                    owner.OnClick(EventArgs.Empty);
                }
            }
        }

        protected override bool IsInputKey(Keys keyData) =>
            keyData is Keys.Enter or Keys.Space || base.IsInputKey(keyData);

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode is Keys.Enter or Keys.Space)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                OnClick(EventArgs.Empty);
            }
            base.OnKeyDown(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) Focus();
            base.OnMouseDown(e);
        }

        protected override void OnGotFocus(EventArgs e)
        {
            Invalidate();
            base.OnGotFocus(e);
        }

        protected override void OnLostFocus(EventArgs e)
        {
            Invalidate();
            base.OnLostFocus(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Width < 3 || Height < 3)
            {
                return;
            }

            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var rect = new RectangleF(1, 1, Width - 2, Height - 2);
            var radius = LogicalToDeviceUnits(9);
            using (var brush = Theme.CreatePaletteBrush(Palette, rect, 0f))
            {
                Theme.FillRounded(e.Graphics, rect, radius, brush);
            }

            Theme.DrawRounded(
                e.Graphics,
                rect,
                radius,
                _selected ? Theme.Blue : Theme.Border,
                _selected ? LogicalToDeviceUnits(2) : 1f);

            var swatchText = Palette.IsLight ? Theme.Hex("#18202D") : Color.White;
            var textLeft = LogicalToDeviceUnits(11);
            TextRenderer.DrawText(
                e.Graphics,
                Text,
                Font,
                new Rectangle(textLeft, 0, Math.Max(0, Width - textLeft - LogicalToDeviceUnits(28)), Height),
                swatchText,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis |
                TextFormatFlags.NoPrefix);

            if (_selected)
            {
                var size = LogicalToDeviceUnits(17);
                var badge = new RectangleF(Width - size - LogicalToDeviceUnits(7), (Height - size) / 2f, size, size);
                Theme.FillRounded(e.Graphics, badge, size / 2f, Theme.Alpha(swatchText, 35));
                Theme.DrawGlyph(e.Graphics, Glyph.Check, RectangleF.Inflate(badge, -2, -2), swatchText, 1.8f);
            }

            if (Focused && ShowFocusCues)
            {
                Theme.DrawRounded(e.Graphics, RectangleF.Inflate(rect, -3, -3), radius - 2, swatchText);
            }
        }
    }
}
