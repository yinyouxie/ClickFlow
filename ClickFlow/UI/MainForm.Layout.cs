using ClickFlow.Core;
using ClickFlow.UI.Controls;

namespace ClickFlow.UI;

internal sealed partial class MainForm
{
    private TableLayoutPanel _root = null!;
    private Panel _pageHost = null!;
    private TableLayoutPanel _macroPage = null!;
    private TableLayoutPanel _autoPage = null!;
    private SegmentedControl _nav = null!;
    private StatusPill _statusPill = null!;
    private FlatButton _helpButton = null!;
    private FlatButton _settingsButton = null!;

    private FlatButton _headerStop = null!;
    private Label _playTarget = null!;
    private FlatButton _clearSearch = null!;
    private Label _searchShortcut = null!;
    private RecordCard _recordCard = null!;
    private FlatButton _playButton = null!;
    private FlatButton _stopButton = null!;
    private NumberStepper _speedStepper = null!;
    private SegmentedControl _delaySeg = null!;
    private NumberStepper _loopStepper = null!;
    private ModernCheckBox _recordMovesCheck = null!;
    private ModernCheckBox _restoreCursorCheck = null!;
    private FlowLayoutPanel _historyFlow = null!;
    private Label _historyCount = null!;
    private Label _historySize = null!;
    private Label _historyEmpty = null!;
    private FlatButton _importButton = null!;
    private FlatButton _folderButton = null!;
    private TextBox _historySearch = null!;
    private FlatButton _historyEdit = null!;
    private FlatButton _historyMore = null!;
    private FlatButton _historyPrevious = null!;
    private FlatButton _historyNext = null!;
    private Label _historyPageLabel = null!;
    private Label _captureHintLabel = null!;
    private Label _autoFooterHint = null!;

    private SegmentedControl _autoPositionSeg = null!;
    private SegmentedControl _autoButtonSeg = null!;
    private SegmentedControl _autoClickType = null!;
    private FlatButton _autoPresetsButton = null!;
    private NumberStepper _autoX = null!;
    private NumberStepper _autoY = null!;
    private NumberStepper _autoInterval = null!;
    private NumberStepper _autoCount = null!;
    private NumberStepper _autoJitter = null!;
    private FlatButton _captureButton = null!;
    private FlatButton _autoStartButton = null!;
    private FlatButton _autoStopButton = null!;
    private AutoPulseView _autoPulse = null!;
    private Label _footerHint = null!;

    private void BuildUi()
    {
        SuspendLayout();
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96F, 96F);
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;
        Font = Theme.Body;
        Text = "轻录 ClickFlow";
        ClientSize = new Size(1120, 740);
        MinimumSize = new Size(780, 460);
        StartPosition = FormStartPosition.CenterScreen;
        DoubleBuffered = true;
        SetStyle(ControlStyles.ResizeRedraw, true);
        KeyPreview = true;
        AllowDrop = true;

        _root = LayoutGrid(1, 3);
        _root.Padding = new Padding(20, 6, 20, 4);
        _root.RowStyles.Add(new RowStyle(SizeType.Absolute, 60));
        _root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _root.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));

        _pageHost = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 12, 0, 6)
        };
        _macroPage = BuildPage(BuildLeftMacro(), BuildRightMacro());
        _autoPage = BuildPage(BuildLeftAuto(), BuildRightAuto());
        _autoPage.Visible = false;
        _pageHost.Controls.Add(_macroPage);
        _pageHost.Controls.Add(_autoPage);
        _pageHost.ClientSizeChanged += (_, _) => SizePages();

        _root.Controls.Add(BuildHeader(), 0, 0);
        _root.Controls.Add(_pageHost, 0, 1);
        _root.Controls.Add(BuildFooter(), 0, 2);
        Controls.Add(_root);
        ResumeLayout(true);
        SizePages();
    }

    private TableLayoutPanel BuildHeader()
    {
        var header = LayoutGrid(3, 2);
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        header.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        header.RowStyles.Add(new RowStyle(SizeType.Absolute, 1));

        var brand = LayoutGrid(2, 1);
        brand.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        brand.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        brand.Controls.Add(new LogoMark
        {
            Anchor = AnchorStyles.Left, Size = new Size(34, 34), Margin = new Padding(0, 0, 10, 0)
        }, 0, 0);
        brand.Controls.Add(UiLabel(L.T("轻录  ClickFlow", "ClickFlow"), Theme.Heading, Theme.Text), 1, 0);

        _nav = new SegmentedControl
        {
            Items = new[] { "宏录制", "自动连点" },
            Icons = [Glyph.Record, Glyph.Mouse],
            Size = new Size(258, 48),
            Anchor = AnchorStyles.None,
            Margin = new Padding(8, 0, 8, 0),
            AccentColor = Theme.Blue,
            SelectedTextColor = Theme.Text,
            ShowAccentBar = true,
            Font = Theme.BodyBold,
            AccessibleName = L.T("页面", "Pages")
        };

        var toolbar = LayoutGrid(4, 1);
        toolbar.Dock = DockStyle.None;
        toolbar.Anchor = AnchorStyles.Right;
        toolbar.AutoSize = true;
        toolbar.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _headerStop = new FlatButton
        {
            Text = L.T("停止", "Stop"), Style = FlatButtonStyle.Solid, AccentColor = Theme.Accent,
            Size = new Size(86, 34), Icon = Glyph.Stop, Margin = new Padding(0), Visible = false
        };
        _headerStop.Click += StopEverything;
        _statusPill = new StatusPill
        {
            Size = new Size(154, 32),
            Anchor = AnchorStyles.Right,
            Margin = new Padding(0, 0, 8, 0),
            AutoWidth = false,
            Text = "待机",
            DotColor = Theme.Green
        };
        _settingsButton = new FlatButton
        {
            Icon = Glyph.Settings,
            AccentColor = Theme.TextSoft,
            Style = FlatButtonStyle.Ghost,
            Size = new Size(34, 34),
            Margin = new Padding(0, 0, 6, 0),
            Radius = 9,
            AccessibleName = L.T("设置", "Settings")
        };
        _helpButton = new FlatButton
        {
            Icon = Glyph.Help,
            AccentColor = Theme.TextSoft,
            Style = FlatButtonStyle.Ghost,
            Size = new Size(34, 34),
            Margin = new Padding(0),
            Radius = 9,
            AccessibleName = L.T("使用帮助", "Help")
        };
        toolbar.Controls.Add(_statusPill, 0, 0);
        toolbar.Controls.Add(_helpButton, 1, 0);
        toolbar.Controls.Add(_settingsButton, 2, 0);
        toolbar.Controls.Add(_headerStop, 3, 0);

        header.Controls.Add(brand, 0, 0);
        header.Controls.Add(_nav, 1, 0);
        header.Controls.Add(toolbar, 2, 0);
        var divider = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0), BackColor = Theme.BorderSoft };
        header.Controls.Add(divider, 0, 1);
        header.SetColumnSpan(divider, 3);
        return header;
    }

    private static TableLayoutPanel BuildPage(TableLayoutPanel sidebar, Control main)
    {
        var page = LayoutGrid(2, 1);
        page.Dock = DockStyle.None;
        page.Anchor = AnchorStyles.Top | AnchorStyles.Left;
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 346));
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        // A short window scrolls the settings column at its natural height.
        var scroll = new Panel
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 16, 0),
            BackColor = Color.Transparent,
            AutoScroll = true
        };
        sidebar.Dock = DockStyle.Top;
        scroll.Controls.Add(sidebar);
        scroll.ClientSizeChanged += (_, _) =>
        {
            var gap = scroll.ClientSize.Width < scroll.Width ? (int)Math.Round(6 * scroll.DeviceDpi / 96f) : 0;
            if (scroll.Padding.Right != gap)
            {
                scroll.Padding = new Padding(0, 0, gap, 0);
            }
        };
        main.Dock = DockStyle.Fill;
        main.Margin = new Padding(0);
        page.Controls.Add(scroll, 0, 0);
        page.Controls.Add(main, 1, 0);
        return page;
    }

    private void SizePages()
    {
        var bounds = _pageHost.ClientRectangle;
        // Preserve the search and transport controls on small displays and at high scaling.
        var compact = bounds.Width < LogicalToDeviceUnits(900);
        // At 150% with large English text each label needs room even when Clear appears.
        // Narrower buttons omit their optional icon before truncating their text.
        _historyEdit.Width = LogicalToDeviceUnits(compact ? 64 : 78);
        _historyMore.Width = LogicalToDeviceUnits(compact ? 68 : 80);
        _nav.Width = LogicalToDeviceUnits(compact ? 230 : 258);
        _statusPill.Width = LogicalToDeviceUnits(compact ? 134 : 154);
        var column = LogicalToDeviceUnits(compact ? 300 : 346);
        if (_macroPage.ColumnStyles[0].Width != column)
        {
            _macroPage.ColumnStyles[0].Width = column;
            _autoPage.ColumnStyles[0].Width = column;
        }
        _macroPage.Bounds = bounds;
        _autoPage.Bounds = bounds;
    }

    private static void CreatePageHandles(Control page)
    {
        _ = page.Handle;
        foreach (Control child in page.Controls)
        {
            if (child is not TextBoxBase)
            {
                CreatePageHandles(child);
            }
        }
    }

    private TableLayoutPanel BuildLeftMacro()
    {
        var panel = SidebarGrid(136, 12, 136, 12, 258);
        panel.Controls.Add(BuildRecordingSection(), 0, 0);
        panel.Controls.Add(BuildPlaybackActions(), 0, 2);
        panel.Controls.Add(BuildSettingsCard(), 0, 4);
        return panel;
    }

    private RoundedPanel BuildRecordingSection()
    {
        var card = ContentCard();
        card.Padding = new Padding(14, 14, 14, 10);
        var layout = LayoutGrid(1, 3);
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 72));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 1));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _recordCard = new RecordCard { Dock = DockStyle.Fill, Margin = new Padding(0) };
        _recordMovesCheck = new ModernCheckBox
        {
            Text = "录制鼠标移动轨迹",
            Checked = true,
            Dock = DockStyle.Fill,
            Margin = new Padding(2, 6, 0, 0),
            AccentColor = Theme.Blue
        };
        layout.Controls.Add(_recordCard, 0, 0);
        layout.Controls.Add(new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.Transparent,
            Margin = new Padding(0)
        }, 0, 1);
        layout.Controls.Add(_recordMovesCheck, 0, 2);
        card.Controls.Add(layout);
        card.UseSurface();
        return card;
    }

    private RoundedPanel BuildPlaybackActions()
    {
        var card = ContentCard();
        card.Padding = new Padding(16, 14, 16, 16);
        var actions = LayoutGrid(2, 3);
        actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
        actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
        actions.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        actions.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        actions.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        AddSpanningRow(actions, SectionTitle(L.T("回放", "Playback"), Glyph.Play), 0);
        _playTarget = UiLabel(L.T("选择一条录制开始回放", "Select a recording to play"), Theme.Body, Theme.Muted);
        _playTarget.UseMnemonic = false;
        AddSpanningRow(actions, _playTarget, 1);
        _playButton = new FlatButton
        {
            Text = "回放选中",
            Icon = Glyph.Play,
            Hotkey = "F2",
            Style = FlatButtonStyle.Solid,
            AccentColor = Theme.Blue,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 4, 4, 0)
        };
        _stopButton = new FlatButton
        {
            Text = "停止",
            Icon = Glyph.Stop,
            Hotkey = "F3",
            Style = FlatButtonStyle.Tint,
            AccentColor = Theme.Accent,
            Dock = DockStyle.Fill,
            Margin = new Padding(4, 4, 0, 0)
        };
        actions.Controls.Add(_playButton, 0, 2);
        actions.Controls.Add(_stopButton, 1, 2);
        card.Controls.Add(actions);
        card.UseSurface();
        return card;
    }

    private RoundedPanel BuildSettingsCard()
    {
        var card = ContentCard();
        var table = FieldGrid(34, 42, 42, 42, 36, 38);
        AddSpanningRow(table, SectionTitle(L.T("回放设置", "Playback options"), Glyph.Sliders), 0);

        _speedStepper = new NumberStepper
        {
            Min = 25, Max = 400, Step = 25, ValueScale = 100, Value = 100, Suffix = "×"
        };
        _delaySeg = new SegmentedControl
        {
            Items = new[] { "关闭", "3 秒", "5 秒" },
            SelectedIndex = 1,
            AccentColor = Theme.Blue,
            Font = Theme.BodySmall
        };
        _loopStepper = new NumberStepper
        {
            Min = 1, Max = 999, Value = 1, Suffix = L.T("次", "×")
        };

        _restoreCursorCheck = new ModernCheckBox
        {
            Text = "回放后恢复鼠标位置",
            Checked = true,
            Dock = DockStyle.Fill,
            Margin = new Padding(0),
            AccentColor = Theme.Blue
        };

        AddField(table, 1, "回放速度", _speedStepper);
        AddField(table, 2, "准备时间", _delaySeg);
        AddField(table, 3, "循环次数", _loopStepper);
        AddSpanningRow(table, _restoreCursorCheck, 4);

        var tip = UiLabel(L.T("停止时会自动释放按键。", "Held keys are released on stop."), Theme.BodySmall, Theme.Muted);
        tip.Margin = new Padding(0, 4, 0, 0);
        AddSpanningRow(table, tip, 5);
        card.Controls.Add(table);
        card.UseSurface();
        return card;
    }

    private TableLayoutPanel BuildLeftAuto()
    {
        var panel = SidebarGrid(194, 12, 288, 12, 48);
        panel.Controls.Add(BuildAutoPositionCard(), 0, 0);
        panel.Controls.Add(BuildAutoParametersCard(), 0, 2);
        panel.Controls.Add(NoteCard(L.T(
            "次数输入 0 时持续连点，直到手动停止。",
            "0 clicks = unlimited until stopped.")), 0, 4);
        return panel;
    }

    private RoundedPanel BuildAutoPositionCard()
    {
        var card = ContentCard();
        var position = LayoutGrid(1, 5);
        position.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        position.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        position.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        position.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
        position.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        position.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        position.Controls.Add(SectionHeader("点击位置", "F5 取坐标", out _captureHintLabel), 0, 0);

        _autoPositionSeg = new SegmentedControl
        {
            Items = [L.T("跟随鼠标", "Follow cursor"), L.T("固定坐标", "Fixed point")],
            AccessibleName = L.T("点击位置", "Click position"),
            AccentColor = Theme.Blue,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 3, 0, 3),
            Font = Theme.BodySmall
        };
        position.Controls.Add(_autoPositionSeg, 0, 1);

        var coordinates = LayoutGrid(5, 1);
        coordinates.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 18));
        coordinates.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        coordinates.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        coordinates.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 8));
        coordinates.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 18));
        coordinates.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        _autoX = new NumberStepper
        {
            Min = -10000, Max = 10000, Dock = DockStyle.Fill,
            Margin = new Padding(0, 3, 0, 3), AccessibleName = "X"
        };
        _autoY = new NumberStepper
        {
            Min = -10000, Max = 10000, Dock = DockStyle.Fill,
            Margin = new Padding(0, 3, 0, 3), AccessibleName = "Y"
        };
        coordinates.Controls.Add(UiLabel("X", Theme.BodySmall, Theme.Muted), 0, 0);
        coordinates.Controls.Add(_autoX, 1, 0);
        coordinates.Controls.Add(UiLabel("Y", Theme.BodySmall, Theme.Muted), 3, 0);
        coordinates.Controls.Add(_autoY, 4, 0);
        position.Controls.Add(coordinates, 0, 2);

        _captureButton = new FlatButton
        {
            Text = L.T("3 秒后拾取坐标", "Pick after 3 seconds"),
            Icon = Glyph.Crosshair,
            Style = FlatButtonStyle.Tint,
            AccentColor = Theme.Blue,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 3, 0, 0),
            Font = Theme.BodySmall
        };
        position.Controls.Add(_captureButton, 0, 3);
        card.Controls.Add(position);
        card.UseSurface();
        return card;
    }

    private RoundedPanel BuildAutoParametersCard()
    {
        var card = ContentCard();
        var table = FieldGrid(40, 44, 44, 44, 44, 44);
        var header = LayoutGrid(2, 1);
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.Controls.Add(SectionTitle(L.T("连点参数", "Click options"), Glyph.Sliders), 0, 0);
        _autoPresetsButton = HistoryButton(L.T("方案", "Presets"), 78);
        _autoPresetsButton.Height = 27;
        header.Controls.Add(_autoPresetsButton, 1, 0);
        AddSpanningRow(table, header, 0);

        _autoButtonSeg = new SegmentedControl
        {
            Items = new[] { "左键", "右键", "中键" },
            AccentColor = Theme.Blue,
            Font = Theme.BodySmall
        };
        _autoClickType = new SegmentedControl
        {
            Items = [L.T("单击", "Single"), L.T("双击", "Double")],
            AccentColor = Theme.Blue, Font = Theme.BodySmall
        };
        _autoInterval = new NumberStepper { Min = 10, Max = 60000, Step = 10, Value = 100, Suffix = "ms" };
        _autoCount = new NumberStepper { Max = 999999, Suffix = L.T("次", "×"), ZeroText = "∞" };
        _autoJitter = new NumberStepper { Max = 50, Suffix = "px" };

        AddField(table, 1, "鼠标键", _autoButtonSeg);
        AddField(table, 2, L.T("点击方式", "Type"), _autoClickType);
        AddField(table, 3, "点击间隔", _autoInterval);
        AddField(table, 4, "点击次数", _autoCount);
        AddField(table, 5, L.T("随机偏移", "Jitter"), _autoJitter);
        _autoJitter.AccessibleDescription = L.T("每次点击时的随机偏移范围，单位为像素。", "Maximum random offset per click, in pixels.");
        card.Controls.Add(table);
        card.UseSurface();
        return card;
    }

    private RoundedPanel BuildRightMacro()
    {
        var card = ContentCard();
        card.Padding = new Padding(18, 14, 18, 8);
        var layout = LayoutGrid(1, 4);
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 60));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));

        var toolbar = LayoutGrid(3, 2);
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        toolbar.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
        toolbar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var title = UiLabel("录制历史", Theme.Heading, Theme.Text);
        var summary = LayoutGrid(2, 1);
        summary.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        summary.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        summary.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _historyCount = UiLabel("0 条", Theme.BodySmall, Theme.Blue, autoWidth: true);
        _historyCount.Margin = new Padding(0, 0, 10, 0);
        _historySize = UiLabel("本地保存", Theme.BodySmall, Theme.Muted);
        _historySize.SizeChanged += (_, _) => UpdateHistorySizeLabel();
        summary.Controls.Add(_historyCount, 0, 0);
        summary.Controls.Add(_historySize, 1, 0);

        _importButton = HistoryTool("导入", 86, Glyph.Import);
        _folderButton = HistoryTool("文件夹", 86, Glyph.Open);
        toolbar.Controls.Add(title, 0, 0);
        toolbar.Controls.Add(summary, 0, 1);
        toolbar.Controls.Add(_importButton, 1, 0);
        toolbar.Controls.Add(_folderButton, 2, 0);
        toolbar.SetRowSpan(_importButton, 2);
        toolbar.SetRowSpan(_folderButton, 2);

        var filters = LayoutGrid(3, 1);
        filters.Margin = new Padding(0, 10, 0, 12);
        filters.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        filters.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        filters.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        filters.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _historyEdit = HistoryTool(L.T("编辑", "Edit"), 78, Glyph.Edit);
        _historyMore = HistoryTool(L.T("更多", "More"), 80, Glyph.More);
        filters.Controls.Add(BuildHistorySearch(), 0, 0);
        filters.Controls.Add(_historyEdit, 1, 0);
        filters.Controls.Add(_historyMore, 2, 0);

        var history = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0), BackColor = Theme.Surface };
        _historyFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            BackColor = Theme.Surface,
            AccessibleName = L.T("录制历史", "History"),
            Visible = false,
            Padding = new Padding(0),
            Margin = new Padding(0)
        };
        _historyEmpty = UiLabel("还没有录制记录\n\n按 F1 开始录制，停止后会自动保存在这里",
            Theme.Body, Theme.Muted, ContentAlignment.MiddleCenter);
        _historyEmpty.BackColor = Theme.Surface;
        _historyEmpty.AutoEllipsis = false;
        history.Controls.Add(_historyFlow);
        history.Controls.Add(_historyEmpty);

        var pagination = LayoutGrid(4, 1);
        pagination.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        pagination.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        pagination.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        pagination.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _historyPrevious = HistoryButton(L.T("上一页", "Previous"), 84);
        _historyNext = HistoryButton(L.T("下一页", "Next"), 76);
        _historyPageLabel = UiLabel(string.Empty, Theme.BodySmall, Theme.Muted, autoWidth: true);
        _historyPageLabel.Margin = new Padding(8, 0, 8, 0);
        pagination.Controls.Add(_historyPrevious, 1, 0);
        pagination.Controls.Add(_historyPageLabel, 2, 0);
        pagination.Controls.Add(_historyNext, 3, 0);

        layout.Controls.Add(toolbar, 0, 0);
        layout.Controls.Add(filters, 0, 1);
        layout.Controls.Add(history, 0, 2);
        layout.Controls.Add(pagination, 0, 3);
        card.Controls.Add(layout);
        card.UseSurface();
        return card;
    }

    private RoundedPanel BuildHistorySearch()
    {
        var field = ContentCard();
        field.Padding = new Padding(34, 2, 5, 2);
        field.Radius = 9;
        field.FillColor = Theme.Field;
        field.BorderColor = Theme.Border;

        var searchLabel = L.T("搜索录制名称", "Search recordings");
        _historySearch = EditorDialogLayout.TextInput(searchLabel);
        _historySearch.Font = Theme.Body;
        _historySearch.BorderStyle = BorderStyle.None;
        _historySearch.Dock = DockStyle.None;
        _historySearch.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        _historySearch.Margin = new Padding(0);
        var center = LayoutGrid(3, 1);
        center.BackColor = Theme.Field;
        center.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        center.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        center.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        center.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var label = UiLabel(L.T("搜索", "Search"), Theme.BodySmall, Theme.Muted, autoWidth: true);
        label.Margin = new Padding(0, 0, 10, 0);
        center.Controls.Add(label, 0, 0);
        center.Controls.Add(_historySearch, 1, 0);
        _clearSearch = new FlatButton
        {
            Icon = Glyph.Close, Style = FlatButtonStyle.Ghost, AccentColor = Theme.TextSoft,
            Size = new Size(28, 28), Anchor = AnchorStyles.Right, Margin = new Padding(0),
            AccessibleName = L.T("清空搜索", "Clear search"), Visible = false
        };
        _clearSearch.Click += (_, _) => { _historySearch.Clear(); _historySearch.Focus(); };
        _searchShortcut = UiLabel("Ctrl+F", Theme.TinyMono, Theme.Muted, autoWidth: true);
        _searchShortcut.Margin = new Padding(0, 0, 6, 0);
        _searchShortcut.Click += (_, _) => _historySearch.Focus();
        var trailing = new Panel { Size = new Size(58, 30), Margin = new Padding(0), Anchor = AnchorStyles.Right };
        _searchShortcut.AutoSize = false;
        _searchShortcut.Dock = DockStyle.Fill;
        _searchShortcut.TextAlign = ContentAlignment.MiddleRight;
        _clearSearch.Dock = DockStyle.Right;
        trailing.Controls.Add(_clearSearch);
        trailing.Controls.Add(_searchShortcut);
        center.Controls.Add(trailing, 2, 0);
        center.ClientSizeChanged += (_, _) =>
        {
            var wide = center.Width >= LogicalToDeviceUnits(250);
            trailing.Width = LogicalToDeviceUnits(wide ? 58 : 28);
            trailing.Visible = wide || _historySearch.TextLength != 0;
            _searchShortcut.Visible = wide && _historySearch.TextLength == 0;
        };
        _historySearch.TextChanged += (_, _) =>
        {
            _clearSearch.Visible = _historySearch.TextLength != 0;
            var wide = center.Width >= LogicalToDeviceUnits(250);
            trailing.Visible = wide || _historySearch.TextLength != 0;
            _searchShortcut.Visible = wide && _historySearch.TextLength == 0;
        };
        field.Controls.Add(center);
        field.Click += (_, _) => _historySearch.Focus();
        center.Click += (_, _) => _historySearch.Focus();
        label.Click += (_, _) => _historySearch.Focus();
        _historySearch.GotFocus += (_, _) => field.BorderColor = Theme.Blue;
        _historySearch.LostFocus += (_, _) => field.BorderColor = Theme.Border;
        field.Paint += (_, args) =>
        {
            var scale = field.DeviceDpi / 96f;
            var size = 16f * scale;
            Theme.DrawGlyph(args.Graphics, Glyph.Search,
                new RectangleF(10f * scale, (field.Height - size) / 2f, size, size),
                _historySearch.Focused ? Theme.Blue : Theme.Muted);
        };
        return field;
    }

    private static FlatButton HistoryButton(string text, int width) => new()
    {
        Text = text, Style = FlatButtonStyle.Ghost, Size = new Size(width, 30),
        Anchor = AnchorStyles.Right, Margin = new Padding(0, 0, 4, 0), Font = Theme.BodySmall
    };

    private static FlatButton HistoryTool(string text, int width, Glyph icon = Glyph.None) => new()
    {
        Text = text, Icon = icon, Style = FlatButtonStyle.Outline, AccentColor = Theme.Blue,
        Size = new Size(width, 36), Anchor = AnchorStyles.Right, Margin = new Padding(8, 0, 0, 0),
        Font = Theme.Body, Radius = 7
    };

    private RoundedPanel BuildRightAuto()
    {
        var card = ContentCard();
        card.Padding = new Padding(22, 16, 22, 16);
        var table = LayoutGrid(1, 3);
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        table.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        table.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        table.RowStyles.Add(new RowStyle(SizeType.Absolute, 84));

        _autoPulse = new AutoPulseView { Dock = DockStyle.Fill, Margin = new Padding(0) };
        var bottom = LayoutGrid(2, 2);
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        bottom.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
        bottom.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        _autoStartButton = new FlatButton
        {
            Text = "开始连点",
            Icon = Glyph.Play,
            Hotkey = "F4",
            Style = FlatButtonStyle.Solid,
            AccentColor = Theme.Blue,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 5, 0)
        };
        _autoStopButton = new FlatButton
        {
            Text = "停止",
            Icon = Glyph.Stop,
            Hotkey = "F3",
            Style = FlatButtonStyle.Tint,
            AccentColor = Theme.Accent,
            Dock = DockStyle.Fill,
            Margin = new Padding(5, 0, 0, 0)
        };
        _autoFooterHint = UiLabel(string.Empty, Theme.BodySmall, Theme.Muted,
            ContentAlignment.MiddleCenter);
        _autoFooterHint.AutoEllipsis = false;
        _autoFooterHint.Margin = new Padding(6, 4, 6, 0);
        bottom.Controls.Add(_autoStartButton, 0, 0);
        bottom.Controls.Add(_autoStopButton, 1, 0);
        AddSpanningRow(bottom, _autoFooterHint, 1);

        table.Controls.Add(UiLabel(L.T("连点概览", "Click overview"), Theme.Heading, Theme.Text), 0, 0);
        table.Controls.Add(_autoPulse, 0, 1);
        table.Controls.Add(bottom, 0, 2);
        card.Controls.Add(table);
        card.UseSurface();
        return card;
    }

    private TableLayoutPanel BuildFooter()
    {
        var footer = LayoutGrid(4, 2);
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.RowStyles.Add(new RowStyle(SizeType.Absolute, 1));
        footer.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var divider = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0), BackColor = Theme.BorderSoft };
        footer.Controls.Add(divider, 0, 0);
        footer.SetColumnSpan(divider, 4);

        var dot = UiLabel("●", Theme.BodySmall, Theme.Green, autoWidth: true);
        dot.Margin = new Padding(0, 0, 6, 0);
        var privacy = UiLabel("本地运行 · 不上传数据", Theme.BodySmall, Theme.Muted, autoWidth: true);
        _footerHint = UiLabel("按 F1 开始录制", Theme.BodySmall, Theme.MutedDim, ContentAlignment.MiddleCenter);
        _footerHint.Margin = new Padding(14, 0, 14, 0);
        var version = UiLabel($"v{UpdateChecker.CurrentVersion}", Theme.TinyMono, Theme.MutedDim, autoWidth: true);
        footer.Controls.Add(dot, 0, 1);
        footer.Controls.Add(privacy, 1, 1);
        footer.Controls.Add(_footerHint, 2, 1);
        footer.Controls.Add(version, 3, 1);
        return footer;
    }

    private static TableLayoutPanel LayoutGrid(int columns, int rows) => new()
    {
        Dock = DockStyle.Fill,
        BackColor = Color.Transparent,
        ColumnCount = columns,
        RowCount = rows,
        Margin = new Padding(0),
        GrowStyle = TableLayoutPanelGrowStyle.FixedSize
    };

    private static TableLayoutPanel SidebarGrid(params int[] heights)
    {
        var table = LayoutGrid(1, heights.Length);
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        foreach (var height in heights)
        {
            table.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
        }
        table.Height = heights.Sum();
        return table;
    }

    private static TableLayoutPanel FieldGrid(params int[] heights)
    {
        var table = LayoutGrid(2, heights.Length + 1);
        table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        foreach (var height in heights)
        {
            table.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
        }
        // Let DPI rounding and unused height collect below the last input row.
        table.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        return table;
    }

    private static void AddField(TableLayoutPanel table, int row, string labelText, Control input)
    {
        var label = UiLabel(labelText, Theme.Body, Theme.TextSoft, autoWidth: true);
        label.Margin = new Padding(0, 0, 14, 0);
        input.Dock = DockStyle.Fill;
        input.Margin = new Padding(0, 3, 0, 3);
        input.AccessibleName = L.S(labelText);
        table.Controls.Add(label, 0, row);
        table.Controls.Add(input, 1, row);
    }

    private static void AddSpanningRow(TableLayoutPanel table, Control control, int row)
    {
        table.Controls.Add(control, 0, row);
        table.SetColumnSpan(control, 2);
    }

    private static Label SectionTitle(string title, Glyph icon)
    {
        var label = UiLabel(title, Theme.LabelBold, Theme.Text);
        label.Padding = new Padding(27, 0, 0, 0);
        label.Paint += (_, e) =>
        {
            var size = label.LogicalToDeviceUnits(20);
            Theme.DrawGlyph(e.Graphics, icon, new Rectangle(0, (label.Height - size) / 2, size, size), Theme.Blue);
        };
        return label;
    }

    private static TableLayoutPanel SectionHeader(string title, string hint, out Label hintLabel)
    {
        var header = LayoutGrid(2, 1);
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        hintLabel = UiLabel(hint, Theme.BodySmall, Theme.Muted, autoWidth: true);
        hintLabel.Margin = new Padding(8, 0, 0, 0);
        header.Controls.Add(SectionTitle(title, Glyph.Crosshair), 0, 0);
        header.Controls.Add(hintLabel, 1, 0);
        return header;
    }

    private static Label UiLabel(
        string text, Font font, Color color,
        ContentAlignment alignment = ContentAlignment.MiddleLeft, bool autoWidth = false) => new()
    {
        Text = text,
        Font = font,
        ForeColor = color,
        BackColor = Color.Transparent,
        TextAlign = alignment,
        AutoSize = autoWidth,
        AutoEllipsis = !autoWidth,
        Anchor = AnchorStyles.Left,
        Dock = autoWidth ? DockStyle.None : DockStyle.Fill,
        Margin = new Padding(0)
    };

    private static RoundedPanel ContentCard() => new()
    {
        Dock = DockStyle.Fill,
        Margin = new Padding(0),
        Padding = new Padding(16, 12, 16, 12),
        Radius = 11,
        FillColor = Theme.Surface,
        BorderColor = Theme.BorderSoft
    };

    private static RoundedPanel NoteCard(string text)
    {
        var card = ContentCard();
        card.Radius = 10;
        card.FillColor = Theme.Field;
        card.Padding = new Padding(10, 6, 10, 6);
        var label = UiLabel(text, Theme.BodySmall, Theme.Muted);
        label.BackColor = Theme.Field;
        label.AutoEllipsis = false;
        card.Controls.Add(label);
        return card;
    }
}
