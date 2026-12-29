using System.Drawing.Drawing2D;
using ClickFlow.Core;

namespace ClickFlow.UI.Controls;

internal sealed class RecordingCard : Control
{
    private const int MaxPreviewActions = 40;
    private static readonly SemaphoreSlim PreviewReads = new(2, 2);
    private CancellationTokenSource? _previewCancellation;

    private int HeaderHeight => S(72);
    private int RowHeight => S(44);
    private enum Part { None, Row, Play, Expand, Delete }
    private Part _hover;
    private Part _pressed;
    private List<DisplayAction>? _actions;
    private string? _loadError;
    private bool _loading;
    private int _loadRevision;
    private int _previewActionCount;
    private bool _selected;
    private bool _expanded;
    private Rectangle _playRect;
    private Rectangle _expandRect;
    private Rectangle _deleteRect;

    public RecordingEntry Entry { get; private set; }

    public bool IsSelected => _selected;

    public bool IsExpanded => _expanded;

    public event Action<RecordingCard>? SelectedRequested;

    public event Action<RecordingCard>? PlayRequested;

    public event Action<RecordingCard>? DeleteRequested;

    public event Action<RecordingCard>? ExpandedChanged;

    public RecordingCard(RecordingEntry entry)
    {
        Entry = entry;
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.UserPaint |
            ControlStyles.SupportsTransparentBackColor |
            ControlStyles.ResizeRedraw |
            ControlStyles.Selectable,
            true);
        BackColor = Color.Transparent;
        Cursor = Cursors.Hand;
        TabStop = true;
        Height = HeaderHeight;
        Margin = new Padding(0, 0, 0, S(4));
        AccessibleRole = AccessibleRole.ListItem;
        AccessibleName = entry.Name;
        AccessibleDescription = $"{entry.Summary}. {entry.DetailSummary}. " +
            L.T("上下键选择，左右键折叠或展开，Delete 删除。", "Up and Down select, Left and Right collapse or expand, Delete removes.");
        LayoutRects();
    }

    public void SetSelected(bool selected)
    {
        if (_selected == selected)
        {
            return;
        }

        _selected = selected;
        if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.StateChange, -1);
        Invalidate();
    }

    public void UpdateEntry(RecordingEntry entry)
    {
        if (ReferenceEquals(Entry, entry))
        {
            return;
        }
        var expanded = _expanded;
        if (expanded)
        {
            SetExpanded(false);
        }
        Entry = entry;
        AccessibleName = entry.Name;
        AccessibleDescription = $"{entry.Summary}. {entry.DetailSummary}. " +
            L.T("上下键选择，左右键折叠或展开，Delete 删除。", "Up and Down select, Left and Right collapse or expand, Delete removes.");
        if (expanded)
        {
            SetExpanded(true);
        }
        Invalidate();
    }

    public void SetExpanded(bool expanded)
    {
        if (_expanded == expanded)
        {
            return;
        }

        _expanded = expanded;
        if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.StateChange, -1);
        var revision = ++_loadRevision;
        _previewCancellation?.Cancel();
        _previewCancellation = null;
        _loading = expanded;
        _actions = null;
        _loadError = null;
        _previewActionCount = 0;

        UpdateHeight();
        Invalidate();
        ExpandedChanged?.Invoke(this);
        if (expanded)
        {
            _ = LoadActionsAsync(revision);
        }
    }

    public void ToggleExpanded()
    {
        SetExpanded(!_expanded);
    }

    public void UpdateHeight()
    {
        var height = HeaderHeight;
        if (_expanded)
        {
            var rows = Math.Max(1, _actions?.Count ?? 0);

            height += S(10) + rows * RowHeight + S(12);
            if (_previewActionCount > MaxPreviewActions)
            {
                height += S(24);
            }
        }

        Height = height;
    }

    private int S(int value) => LogicalToDeviceUnits(value);

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        UpdateHeight();
        LayoutRects();
    }

    protected override AccessibleObject CreateAccessibilityInstance() => new RowAccessibleObject(this);

    private sealed class RowAccessibleObject(RecordingCard owner) : ControlAccessibleObject(owner)
    {
        public override AccessibleStates State => base.State | AccessibleStates.Selectable |
            (owner.IsSelected ? AccessibleStates.Selected : 0) |
            (owner.IsExpanded ? AccessibleStates.Expanded : AccessibleStates.Collapsed);
        public override string DefaultAction => owner.IsExpanded ? L.T("折叠", "Collapse") : L.T("展开", "Expand");
        public override void DoDefaultAction()
        {
            if (owner.Enabled && owner.Visible) owner.Activate(Part.Expand);
        }
    }

    private async Task LoadActionsAsync(int revision)
    {
        using var request = new CancellationTokenSource();
        _previewCancellation = request;
        var token = request.Token;
        try
        {
            var entry = Entry;
            var result = await Task.Run(async () =>
            {
                await PreviewReads.WaitAsync(token).ConfigureAwait(false);
                try
                {
                    var document = await RecordingLibrary.LoadDocumentAsync(entry, token).ConfigureAwait(false);
                    return DisplayActionBuilder.Preview(document.Events, MaxPreviewActions, token);
                }
                finally
                {
                    PreviewReads.Release();
                }
            }, token);
            if (CanApplyPreview(revision))
            {
                _actions = result.Actions;
                _previewActionCount = result.Summary.ActionCount;
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // A collapse, filter or page change superseded this request.
        }
        catch (Exception ex)
        {
            if (CanApplyPreview(revision))
            {
                _loadError = ex.Message;
            }
        }
        finally
        {
            if (_previewCancellation == request) _previewCancellation = null;
            if (CanApplyPreview(revision))
            {
                _loading = false;
                UpdateHeight();
                Invalidate();
                ExpandedChanged?.Invoke(this);
            }
        }
    }

    private bool CanApplyPreview(int revision) => !IsDisposed && _expanded && revision == _loadRevision;

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Width < 2 || Height < 2) return;
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var fill = _selected ? Theme.Blend(Theme.Surface, Theme.Blue, Theme.IsLight ? .10 : .15)
            : _hover != Part.None ? Theme.SurfaceHover : Theme.Surface;
        if (_selected || _hover != Part.None)
            Theme.FillRounded(g, ClientRectangle, S(8), fill);
        else
        {
            using var divider = new Pen(Theme.BorderSoft);
            g.DrawLine(divider, S(10), Height - 1, Width - S(10), Height - 1);
        }
        if (_selected)
            Theme.FillRounded(g, new Rectangle(0, S(15), S(4), HeaderHeight - S(30)), S(2), Theme.Blue);
        if (Focused && ShowFocusCues)
            Theme.DrawRounded(g, new Rectangle(0, 0, Width, HeaderHeight), S(8), Theme.Text, S(2));

        if (e.ClipRectangle.Top < HeaderHeight) DrawHeader(g);
        if (_expanded) DrawActions(g);
    }

    private void DrawHeader(Graphics g)
    {
        var wide = Width >= S(550);
        var compact = Width < S(420);
        var left = compact ? S(12) : S(56);
        var right = _playRect.Left - S(8);
        var titleRight = wide ? right - S(118) : right;
        var icon = Entry.Pinned ? Glyph.Pin : Entry.KeyCount > 0 && Entry.ClickCount + Entry.DragCount == 0
            ? Glyph.Keyboard : Entry.DragCount > Entry.ClickCount ? Glyph.Drag : Glyph.Mouse;
        if (!compact)
        {
            var ink = Entry.Pinned ? Theme.Amber : _selected ? Theme.Blue : Theme.Muted;
            Theme.FillRounded(g, new Rectangle(S(12), S(19), S(34), S(34)), S(8),
                Theme.Alpha(ink, _selected ? 38 : 24));
            Theme.DrawGlyph(g, icon, new Rectangle(S(19), S(26), S(20), S(20)), ink);
        }

        const TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
            TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;
        var title = compact && Entry.Pinned ? L.T("置顶 · ", "Pinned · ") + Entry.Name : Entry.Name;
        var created = Entry.CreatedLocal.ToString("MM-dd HH:mm");
        var meta = wide ? $"{created}    {Entry.DetailSummary}" : $"{created}  ·  {Entry.Summary}";
        TextRenderer.DrawText(g, title, Theme.LabelBold,
            new Rectangle(left, S(10), Math.Max(0, titleRight - left), S(26)), Theme.Text, flags);
        TextRenderer.DrawText(g, meta, Theme.BodySmall,
            new Rectangle(left, S(37), Math.Max(0, titleRight - left), S(23)), Theme.Muted, flags);
        if (wide)
        {
            var bounds = new Rectangle(titleRight, S(11), S(104), S(25));
            TextRenderer.DrawText(g, RecordingEntry.FormatDuration(Entry.DurationMs), Theme.Mono, bounds,
                Theme.TextSoft, flags | TextFormatFlags.Right);
            bounds.Y = S(36);
            TextRenderer.DrawText(g, L.T($"{Entry.ActionCount:N0} 个操作", $"{Entry.ActionCount:N0} actions"),
                Theme.BodySmall, bounds, Theme.Muted, flags | TextFormatFlags.Right);
        }
        DrawButton(_playRect, Part.Play, Glyph.Play);
        DrawButton(_expandRect, Part.Expand, _expanded ? Glyph.ChevronUp : Glyph.ChevronDown);
        DrawButton(_deleteRect, Part.Delete, Glyph.Clear);

        void DrawButton(Rectangle rect, Part part, Glyph glyph)
        {
            var hovered = _hover == part;
            var active = part == Part.Play && _selected && Enabled;
            var ink = part == Part.Delete && hovered ? Theme.Accent : active ? Theme.Blue : Theme.Muted;
            if (hovered || active)
                Theme.FillRounded(g, rect, S(6), Theme.Alpha(ink, hovered ? 50 : 28));
            Theme.DrawGlyph(g, glyph, Rectangle.Inflate(rect, -S(6), -S(6)), ink);
        }
    }

    private void DrawActions(Graphics g)
    {
        var y = HeaderHeight;
        using (var pen = new Pen(Theme.BorderSoft, 1f))
        {
            g.DrawLine(pen, S(16), y + 0.5f, Width - S(16), y + 0.5f);
        }

        y += S(10);
        if (_loading)
        {
            TextRenderer.DrawText(
                g,
                L.T("正在读取操作…", "Loading actions…"),
                Theme.BodySmall,
                new Rectangle(S(24), y + S(8), Width - S(48), S(22)),
                Theme.Muted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            return;
        }

        if (!string.IsNullOrWhiteSpace(_loadError))
        {
            TextRenderer.DrawText(
                g,
                L.T("无法读取录制文件：", "Cannot read recording: ") + _loadError,
                Theme.BodySmall,
                new Rectangle(S(24), y + S(8), Width - S(48), S(22)),
                Theme.Accent,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis |
                TextFormatFlags.NoPadding);
            return;
        }

        if (_actions == null || _actions.Count == 0)
        {
            TextRenderer.DrawText(
                g,
                L.T("这条录制只有鼠标移动轨迹", "This recording only contains mouse movement"),
                Theme.BodySmall,
                new Rectangle(S(24), y + S(8), Width - S(48), S(22)),
                Theme.Muted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            return;
        }

        var clip = g.VisibleClipBounds;
        foreach (var action in _actions)
        {
            if (y > clip.Bottom) break;
            if (y + RowHeight >= clip.Top) DrawActionRow(g, action, y);
            y += RowHeight;
        }

        if (_previewActionCount > MaxPreviewActions)
        {
            TextRenderer.DrawText(
                g,
                L.T(
                    $"还有 {_previewActionCount - MaxPreviewActions} 个操作未展开显示",
                    $"{_previewActionCount - MaxPreviewActions} more actions not shown"),
                Theme.BodySmall,
                new Rectangle(S(24), y + S(4), Width - S(48), S(20)),
                Theme.MutedDim,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
        }
    }

    private void DrawActionRow(Graphics g, DisplayAction action, int y)
    {
        var (color, glyph) = action.Kind switch
        {
            DisplayActionKind.Click => (Theme.Accent, Glyph.Mouse),
            DisplayActionKind.Drag => (Theme.Purple, Glyph.Drag),
            DisplayActionKind.Scroll => (Theme.Amber, Glyph.Scroll),
            DisplayActionKind.Wait => (Theme.Cyan, Glyph.History),
            _ => (Theme.Blue, Glyph.Keyboard)
        };

        var icon = new RectangleF(S(24), y + S(10), S(18), S(18));
        using (var brush = new SolidBrush(Theme.Alpha(color, 20)))
        {
            g.FillEllipse(brush, icon);
        }

        Theme.DrawGlyph(
            g,
            glyph,
            new RectangleF(icon.Left + S(3), icon.Top + S(3), S(12), S(12)),
            color,
            1.4f);

        TextRenderer.DrawText(
            g,
            action.Title,
            Theme.BodyBold,
            new Rectangle(S(52), y + S(2), Math.Max(S(20), Width - S(52) - S(100)), S(20)),
            Theme.TextSoft,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
            TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis |
            TextFormatFlags.NoPadding);

        TextRenderer.DrawText(
            g,
            action.Detail,
            Theme.BodySmall,
            new Rectangle(S(52), y + S(23), Math.Max(S(20), Width - S(52) - S(100)), S(20)),
            Theme.Muted,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
            TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis |
            TextFormatFlags.NoPadding);

        TextRenderer.DrawText(
            g,
            Theme.FormatDuration(action.StartMs),
            Theme.TinyMono,
            new Rectangle(Width - S(92), y + S(9), S(72), S(20)),
            Theme.Muted,
            TextFormatFlags.Right | TextFormatFlags.VerticalCenter |
            TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        LayoutRects();
    }

    private void LayoutRects()
    {
        _deleteRect = new Rectangle(Width - S(38), S(20), S(32), S(32));
        _expandRect = new Rectangle(Width - S(74), S(20), S(32), S(32));
        _playRect = new Rectangle(Width - S(110), S(20), S(32), S(32));
    }

    private Part Hit(Point p) => !ClientRectangle.Contains(p) ? Part.None :
        _playRect.Contains(p) ? Part.Play : _expandRect.Contains(p) ? Part.Expand :
        _deleteRect.Contains(p) ? Part.Delete : Part.Row;

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var next = Hit(e.Location);
        if (next != _hover)
        {
            _hover = next;
            Invalidate();
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hover = Part.None;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        _pressed = e.Button == MouseButtons.Left ? Hit(e.Location) : Part.None;
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        var pressed = _pressed;
        _pressed = Part.None;
        base.OnMouseUp(e);
        if (Enabled && e.Button == MouseButtons.Left && pressed == Hit(e.Location)) Activate(pressed);
    }

    private void Activate(Part part)
    {
        switch (part)
        {
            case Part.Play: PlayRequested?.Invoke(this); break;
            case Part.Delete: DeleteRequested?.Invoke(this); break;
            case Part.Row:
            case Part.Expand:
                SelectedRequested?.Invoke(this);
                if (part == Part.Expand) ToggleExpanded();
                break;
        }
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

    protected override bool IsInputKey(Keys keyData) => keyData is Keys.Enter or Keys.Space
        or Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Delete || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Modifiers == Keys.None)
        {
            switch (e.KeyCode)
            {
                case Keys.Up:
                case Keys.Down:
                    if (Parent is { } parent)
                    {
                        var index = parent.Controls.GetChildIndex(this) + (e.KeyCode == Keys.Up ? -1 : 1);
                        if (index >= 0 && index < parent.Controls.Count && parent.Controls[index] is RecordingCard next)
                            next.Activate(Part.Row);
                    }
                    break;
                case Keys.Left:
                case Keys.Right:
                    Activate(Part.Row);
                    SetExpanded(e.KeyCode == Keys.Right);
                    break;
                case Keys.Space:
                case Keys.Enter:
                    Activate(Part.Expand);
                    break;
                case Keys.Delete:
                    Activate(Part.Delete);
                    break;
                default:
                    base.OnKeyDown(e);
                    return;
            }
            e.SuppressKeyPress = true;
        }
        base.OnKeyDown(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _loadRevision++;
            _previewCancellation?.Cancel();
            _previewCancellation = null;
            _actions = null;
        }

        base.Dispose(disposing);
    }
}
