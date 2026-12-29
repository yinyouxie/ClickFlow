using System.Diagnostics;
using System.Reflection;
using ClickFlow.Core;
using ClickFlow.UI;
using ClickFlow.UI.Controls;

internal static class DesktopSmoke
{
    public static void Run(string sample, bool measure)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
                Application.EnableVisualStyles();
                Control.CheckForIllegalCrossThreadCalls = true;
                // Use the real WinForms message loop. A standalone DoEvents call can
                // uninstall the UI synchronization context before an async continuation.
                using var loop = new ApplicationContext();
                using var start = new System.Windows.Forms.Timer { Interval = 1 };
                start.Tick += (_, _) =>
                {
                    start.Stop();
                    try { Verify(sample, measure); }
                    catch (Exception ex) { error = ex; }
                    finally { loop.ExitThread(); }
                };
                start.Start();
                Application.Run(loop);
            }
            catch (Exception ex) { error = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error != null) throw new InvalidOperationException("ClickFlow desktop smoke check failed.", error);
    }

    private static void Verify(string sample, bool measure)
    {
        var root = Directory.CreateTempSubdirectory("ClickFlow-Smoke-");
        try
        {
            Environment.SetEnvironmentVariable("CLICKFLOW_DATA_DIR", root.FullName);
            using var form = new MainForm { ShowInTaskbar = false, Opacity = 0 };
            var template = MacroStore.Load(sample);
            var entries = Enumerable.Range(1, 100).Select(index =>
            {
                var document = template.Clone();
                document.Name = $"QA step {index:000}";
                document.CreatedUtc = DateTime.UtcNow.Date.AddMinutes(index);
                return RecordingLibrary.Add(document);
            }).ToArray();

            form.Show();
            var started = Stopwatch.StartNew();
            while (Field<System.Collections.ICollection>(form, "_historyEntries").Count != 100 &&
                   started.Elapsed < TimeSpan.FromSeconds(7))
            {
                Application.DoEvents();
                Thread.Sleep(10);
            }
            var history = Field<FlowLayoutPanel>(form, "_historyFlow");
            Require(history.Controls.Count == 24, "A library of 100 recordings should render the first 24 cards.");
            var search = Field<TextBox>(form, "_historySearch");
            search.Text = "100";
            Require(history.Controls.Count == 1 &&
                ((RecordingCard)history.Controls[0]).Entry.FileName == entries[^1].FileName,
                "Search must display just the matching recording.");
            VerifyMacroLayout(form);
            var row = (RecordingCard)history.Controls[0];
            row.AccessibilityObject.DoDefaultAction();
            Require(row.IsExpanded && row.IsSelected &&
                    row.AccessibilityObject.State.HasFlag(AccessibleStates.Expanded) &&
                    Field<Label>(form, "_playTarget").Text == row.Entry.Name,
                "A keyboard-accessible recording must expose the selection and playback target.");
            row.AccessibilityObject.DoDefaultAction();
            Require(!row.IsExpanded, "Details can be collapsed without the mouse.");
            search.Text = "no matching recording";
            Require(Field<Label>(form, "_historyEmpty").Visible && !history.Visible,
                "A query with no results must show the empty state.");
            Field<FlatButton>(form, "_clearSearch").AccessibilityObject.DoDefaultAction();
            Require(search.TextLength == 0 && history.Controls.Count == 24 && search.Focused,
                "Clearing the query must restore the history and keep focus on search.");
            Call(form, "NavigateHistory", 4);
            Require(history.Controls.Count == 4, "The last page should contain the remaining four recordings.");
            Call(form, "NavigateHistory", -4);

            form.ClientSize = new Size(1290, 825);
            form.PerformLayout();
            Application.DoEvents();
            VerifyMacroLayout(form);
            var nav = Field<SegmentedControl>(form, "_nav");
            nav.SelectedIndex = 1;
            nav.SelectedIndex = 0;
            var switches = new double[measure ? 100 : 0];
            for (var index = 0; index < switches.Length; index++)
            {
                var frame = Stopwatch.StartNew();
                nav.SelectedIndex = 1 - nav.SelectedIndex;
                form.Refresh();
                switches[index] = frame.Elapsed.TotalMilliseconds;
            }
            Array.Sort(switches);

            form.Size = form.MinimumSize;
            form.PerformLayout();
            VerifyMacroLayout(form);
            VerifyPreparationStop(form, entries[0]);
            var record = Field<RecordCard>(form, "_recordCard");
            var play = Field<FlatButton>(form, "_playButton");
            var speed = Field<NumberStepper>(form, "_speedStepper");
            VerifyAccessibleControls(form, speed);
            VerifyContrast();
            var sections = new[] { record.Parent!.Parent!, play.Parent!.Parent!, speed.Parent!.Parent! }
                .Cast<RoundedPanel>().ToArray();
            Require(sections[0].Bottom < sections[1].Top && sections[1].Bottom < sections[2].Top,
                "Recording, playback controls and playback settings need separate vertical space.");
            Require(sections.All(card => card.FillColor == Theme.Surface && card.Controls[0].BackColor == Theme.Surface),
                "Sidebar panels must use the shared, opaque theme surface.");
            var darkRecordingFill = sections[0].FillColor;
            Call(form, "ApplyTheme", Theme.Resolve("white", 0));
            Require(sections[0].FillColor != darkRecordingFill && sections[0].FillColor == Theme.Surface &&
                    sections[0].Controls[0].BackColor == sections[0].FillColor && nav.SelectedTextColor == Theme.Text,
                "Section backgrounds and active tab text must update together in a light theme.");
            nav.SelectedIndex = 1;
            VerifyAutoLayout(form);
            VerifyShortcutConflict(form);
            var counter = Field<AutoPulseView>(form, "_autoPulse");
            Field<NumberStepper>(form, "_autoCount").Value = 17;
            Field<NumberStepper>(form, "_autoInterval").Value = 310;
            Require(counter.AccessibleName!.Contains("17") && counter.AccessibleName.Contains("310"),
                "The plan must report the active count and interval without starting a click.");
            var fjord = Theme.Resolve("fjord", 0);
            Call(form, "ApplyTheme", fjord);
            VerifyAutoLayout(form);
            form.Close();
            Require(LocalMemory.LoadSettings().ThemeId == fjord.Id, "The new theme must persist across restarts.");

            LocalMemory.SaveSettings(new AppSettings { Language = "en-US", UiScale = 1.1 });
            using var english = new MainForm { ShowInTaskbar = false, Opacity = 0 };
            english.Show();
            english.Size = english.MinimumSize;
            english.PerformLayout();
            WaitForIdle(english);
            VerifyMacroLayout(english);
            var englishSearch = Field<TextBox>(english, "_historySearch");
            englishSearch.Text = "100";
            VerifyMacroLayout(english);
            englishSearch.Clear();
            VerifyPreparationStop(english, entries[0]);
            Field<SegmentedControl>(english, "_nav").SelectedIndex = 1;
            VerifyAutoLayout(english);
            english.Close();

            foreach (var (language, scale) in new[] { ("zh-CN", 1.0f), ("en-US", 1.06f) })
            {
                L.SetLanguage(language);
                Theme.ApplyFontScale(scale);
                var draft = RecordingLibrary.LoadDocument(entries[^1]);
                using var editor = new MacroEditorDialog(draft, draft.Name, 0, false);
                using var image = new Bitmap(editor.Width, editor.Height);
                editor.DrawToBitmap(image, editor.ClientRectangle);
                var grid = Field<DataGridView>(editor, "_table");
                Require(grid.RowCount > 0 && grid.Width > 300 && grid.Height > 100,
                    "The step table must be visible in both languages.");
                VerifyButtons(editor);
                using var keys = new HotkeyDialog(null, new Dictionary<HotkeyAction, HotkeyBinding>(),
                    (Dictionary<HotkeyAction, HotkeyBinding> _, out string error) => { error = ""; return true; });
                using var keysImage = new Bitmap(keys.Width, keys.Height);
                keys.DrawToBitmap(keysImage, keys.ClientRectangle);
                VerifyButtons(keys);
                VerifyThemePicker(language);
                using var help = new HelpDialog(action => action == HotkeyAction.Stop ? "Ctrl+F3" : "—");
                help.Show();
                help.Size = help.MinimumSize;
                Application.DoEvents();
                var guide = Descendants(help).OfType<RichTextBox>().Single();
                var close = Descendants(help).OfType<FlatButton>().Single();
                Require(guide.ReadOnly && guide.WordWrap && guide.Text.Contains("Ctrl+F3") &&
                        guide.Text.Contains("Ctrl+Tab") && guide.Text.Contains(language == "en-US" ? "passwords" : "密码") &&
                        help.ClientRectangle.Contains(help.RectangleToClient(close.RectangleToScreen(close.ClientRectangle))) &&
                        guide.RectangleToScreen(guide.ClientRectangle).Bottom <= close.PointToScreen(Point.Empty).Y,
                    "Help must show effective shortcuts and leave its Close button accessible at small sizes.");
                help.Close();
            }
            var timing = measure ? $", page switch P95 {switches[94]:F2} ms" : "";
            Console.WriteLine($"Desktop smoke: 100 recordings, search and paging, Chinese/English layouts, 22 palette swatches, DPI {form.DeviceDpi}{timing}.");
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    private static void VerifyShortcutConflict(MainForm form)
    {
        var active = Field<Dictionary<HotkeyAction, HotkeyBinding>>(form, "_activeHotkeys");
        var saved = new Dictionary<HotkeyAction, HotkeyBinding>(active);
        var start = Field<FlatButton>(form, "_autoStartButton");
        try
        {
            active.Remove(HotkeyAction.AutoClick);
            active.Remove(HotkeyAction.Stop);
            Call(form, "UpdateHotkeyLabels");
            Call(form, "UpdateUiEnabled");
            Require(!start.Enabled && !string.IsNullOrEmpty(start.AccessibleDescription),
                "Without a registered stop or toggle shortcut, automatic clicking must stay disabled.");
            active[HotkeyAction.AutoClick] = HotkeyBinding.Default(HotkeyAction.AutoClick);
            Call(form, "UpdateHotkeyLabels");
            Require(start.Enabled && start.AccessibleDescription!.Contains("F4"),
                "The auto-click toggle is also a valid global stop.");
        }
        finally
        {
            active.Clear();
            foreach (var pair in saved) active.Add(pair.Key, pair.Value);
            Call(form, "UpdateHotkeyLabels");
        }
    }

    private static void WaitForIdle(MainForm form)
    {
        var clock = Stopwatch.StartNew();
        while (Field<object>(form, "_state").ToString() != "Idle" && clock.ElapsedMilliseconds < 7000)
        {
            Application.DoEvents();
            Thread.Sleep(5);
        }
        Require(Field<object>(form, "_state").ToString() == "Idle", "The UI must return to idle after stopping.");
    }

    private static void VerifyPreparationStop(MainForm form, RecordingEntry entry)
    {
        // No message pump between starting and cancelling: never run the sample against the desktop.
        var play = (Task)form.GetType().GetMethod("PlayEntryAsync", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(form, [entry])!;
        var cancel = Field<CancellationTokenSource>(form, "_cts");
        var stop = Field<FlatButton>(form, "_headerStop");
        var nav = Field<SegmentedControl>(form, "_nav");
        try
        {
            var stopBounds = form.RectangleToClient(stop.RectangleToScreen(stop.ClientRectangle));
            var tabs = form.RectangleToClient(nav.RectangleToScreen(nav.ClientRectangle));
            Require(stop.Visible && stop.Enabled && form.ClientRectangle.Contains(stopBounds) &&
                !tabs.IntersectsWith(stopBounds) && !nav.Enabled,
                $"Stop must be visible during file loading. Stop {stopBounds} tabs {tabs} window {form.ClientSize}.");
            Require(stop.Focus() && stop.Focused, "The independent Stop button must be keyboard focusable.");
            stop.AccessibilityObject.DoDefaultAction();
            Require(cancel.IsCancellationRequested, "Stop must cancel a pending load immediately.");
        }
        finally { cancel.Cancel(); }
        var timer = Stopwatch.StartNew();
        while (!play.IsCompleted && timer.ElapsedMilliseconds < 7000)
        {
            Application.DoEvents();
            Thread.Sleep(5);
        }
        Require(play.IsCompleted, "Cancellation must complete the entire playback operation.");
        play.GetAwaiter().GetResult();
        WaitForIdle(form);
        Require(!stop.Visible && nav.Enabled, "The toolbar must return after cancellation.");
    }

    private static void VerifyAccessibleControls(MainForm form, NumberStepper speed)
    {
        var delay = Field<SegmentedControl>(form, "_delaySeg");
        var tabs = delay.AccessibilityObject;
        Require(tabs.GetChildCount() == 3 && tabs.GetChild(2)!.Name == delay.Items[2],
            "All delay choices must be discoverable.");
        tabs.GetChild(2)!.DoDefaultAction();
        Require(delay.SelectedIndex == 2 && tabs.GetSelected()!.State.HasFlag(AccessibleStates.Selected),
            $"Activating a choice must update its accessible selection. Visible={delay.Visible}, " +
            $"enabled={delay.Enabled}, selected={delay.SelectedIndex}, page={Field<object>(form, "_mode")}.");
        var moves = Field<ModernCheckBox>(form, "_recordMovesCheck");
        var before = moves.Checked;
        moves.AccessibilityObject.DoDefaultAction();
        Require(moves.Checked != before && moves.AccessibilityObject.State.HasFlag(AccessibleStates.Checked) == moves.Checked,
            "The checkbox must expose its changed state.");
        var previous = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new("de-DE");
            speed.AccessibilityObject.Value = "1,25×";
            Require(speed.Value == 125, "A decimal comma in a localized speed must not be discarded.");
            speed.AccessibilityObject.Value = "0.75";
            Require(speed.Value == 75, "The invariant speed format must still be accepted.");
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = previous; }
    }

    private static void VerifyContrast()
    {
        using var canvas = new Bitmap(80, 40);
        using (var graphics = Graphics.FromImage(canvas))
        {
            graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            graphics.Clear(Color.White);
            Theme.DrawRounded(graphics, new Rectangle(0, 0, 80, 40), 8, Color.Black);
        }
        Require(canvas.GetPixel(0, 20).R < 192 && canvas.GetPixel(79, 20).R < 192 &&
                canvas.GetPixel(40, 0).R < 192 && canvas.GetPixel(40, 39).R < 192,
            "One-pixel outlines must be visible on all four sides of a control.");

        var current = Theme.CurrentPalette;
        try
        {
            foreach (var palette in Theme.Presets)
            {
                Theme.Apply(palette);
                foreach (var color in new[] { Theme.Text, Theme.TextSoft, Theme.Muted })
                    Require(Theme.ContrastRatio(color, Theme.Surface) >= 4.5,
                        $"Low text contrast on {palette.Id} for {color}.");
                foreach (var color in new[] { Theme.Blue, Theme.Accent, Theme.Green })
                    Require(Theme.ContrastRatio(color, Theme.Contrast(color)) >= 4.5,
                        $"Low button contrast on {palette.Id} for {color}.");
            }
        }
        finally { Theme.Apply(current); }
    }

    private static void VerifyThemePicker(string language)
    {
        var previous = Theme.CurrentPalette;
        var recent = Theme.Resolve("peach", 0);
        try
        {
            Theme.Apply(recent);
            using var settings = new SettingsDialog(new AppSettings { Language = language }, _ => { }, false)
            {
                Opacity = 0
            };
            settings.Show();
            Application.DoEvents();
            var tiles = Field<IEnumerable<Control>>(settings, "_swatches").ToArray();
            var swatches = (FlowLayoutPanel)tiles[0].Parent!;
            var category = swatches.Parent!.Controls.OfType<SegmentedControl>().Single();
            var viewport = Field<Panel>(settings, "_content");
            Require(settings.SelectedPalette == recent && category.SelectedIndex == 0,
                "A previously saved gradient must reopen in its category.");

            VerifyThemeGrid(12);
            settings.ClientSize = new Size(570 * settings.DeviceDpi / 96, 460 * settings.DeviceDpi / 96);
            Application.DoEvents();
            VerifyThemeGrid(12);
            var sample = tiles.Single(tile => tile.Text == L.S("峡湾蓝"));
            viewport.ScrollControlIntoView(sample);
            sample.AccessibilityObject.DoDefaultAction();
            Require(settings.SelectedPalette.Id == "fjord" &&
                    sample.AccessibilityObject.State.HasFlag(AccessibleStates.Checked) &&
                    Theme.CurrentPalette == recent,
                "Activating a swatch must update the pending selection until the settings are saved.");
            var lastGradient = tiles.Last(tile => tile.Visible);
            viewport.ScrollControlIntoView(lastGradient);
            var tileBounds = viewport.RectangleToClient(lastGradient.RectangleToScreen(lastGradient.ClientRectangle));
            Require(viewport.ClientRectangle.Contains(tileBounds), "The last gradient must be reachable by vertical scrolling.");
            category.SelectedIndex = 1;
            VerifyThemeGrid(10);
            Require(settings.SelectedPalette.Id == "fjord", "Browsing another category must preserve the selection.");
            category.SelectedIndex = 0;
            Require(sample.AccessibilityObject.State.HasFlag(AccessibleStates.Checked),
                "The selected swatch must stay marked after switching categories.");
            var sections = Field<SegmentedControl>(settings, "_sections");
            sections.SelectedIndex = 1;
            Application.DoEvents();
            Require(Field<SegmentedControl>(settings, "_language").Visible && !sample.Visible &&
                !viewport.HorizontalScroll.Visible, "General controls need their own accessible page.");
            sections.SelectedIndex = 2;
            Application.DoEvents();
            var install = Field<FlatButton>(settings, "_installUpdateButton");
            viewport.ScrollControlIntoView(install);
            foreach (var button in Descendants(viewport).OfType<FlatButton>().Where(control => control.Visible))
            {
                var width = TextRenderer.MeasureText(button.Text, button.Font, Size.Empty,
                    TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width;
                Require(width + 2 * button.LogicalToDeviceUnits(9) <= button.Width,
                    $"Settings text cut off: {button.Text}, text {width}, control {button.Width}.");
            }
            Require(install.Visible && install.Parent!.ClientRectangle.Contains(install.Bounds) &&
                !viewport.HorizontalScroll.Visible, "Data and updates must fit at the minimum width.");
            sections.SelectedIndex = 0;
            Application.DoEvents();
            Require(sample.Visible && settings.SelectedPalette.Id == "fjord",
                "Changing settings pages must retain the pending palette.");
            Require(install.Width >= 180,
                "The update entry must still fit its label.");

            using var paint = new Bitmap(sample.Width, sample.Height);
            sample.DrawToBitmap(paint, sample.ClientRectangle);
            Require(paint.GetPixel(sample.Width / 3, 8) != paint.GetPixel(sample.Width * 2 / 3, 8),
                "The theme swatch must render a visible gradient.");
            using var backdrop = Theme.CreateBackdrop(new Size(240, 180));
            Require(backdrop != null && backdrop.GetPixel(10, 90) != backdrop.GetPixel(230, 90),
                "The window backdrop must render the gradient.");
            settings.Close();

            void VerifyThemeGrid(int expectedCount)
            {
                var visible = tiles.Where(tile => tile.Visible).ToArray();
                Require(visible.Length == expectedCount && !viewport.HorizontalScroll.Visible,
                    "The theme picker must show its full category without a horizontal scrollbar.");
                Require(visible.All(tile => swatches.ClientRectangle.Contains(tile.Bounds)),
                    "No theme swatch may spill past its grid.");
                Require(visible.Select((tile, index) => visible.Skip(index + 1)
                        .All(other => !tile.Bounds.IntersectsWith(other.Bounds))).All(fits => fits),
                    "Theme swatches may not overlap.");
            }
        }
        finally
        {
            Theme.Apply(previous);
        }
    }

    private static void VerifyMacroLayout(MainForm form)
    {
        var search = Field<TextBox>(form, "_historySearch");
        var field = search.Parent!.Parent!;
        var edit = Field<FlatButton>(form, "_historyEdit");
        var more = Field<FlatButton>(form, "_historyMore");
        Require(field.Parent!.ClientRectangle.Contains(field.Bounds) &&
                edit.Parent!.ClientRectangle.Contains(edit.Bounds) &&
                more.Parent!.ClientRectangle.Contains(more.Bounds) &&
                search.Parent.ClientRectangle.Contains(search.Bounds),
            "The search field and history buttons must fit inside their toolbar row.");
        var searchLabel = search.Parent.Controls.OfType<Label>().Single();
        Require(searchLabel.Visible && searchLabel.Right <= search.Left &&
                search.ClientSize.Width >= form.DeviceDpi,
            $"The search label and field should both be visible at minimum width. DPI {form.DeviceDpi}, " +
            $"window {form.ClientSize}, search {search.Bounds}, label {searchLabel.Bounds}, parent {search.Parent.ClientSize}.");
        var history = Field<FlowLayoutPanel>(form, "_historyFlow");
        Require(!history.HorizontalScroll.Visible &&
                history.Controls.Cast<Control>().All(card => card.Right <= history.ClientSize.Width),
            "History must fit horizontally with and without a vertical scroll bar.");
        VerifySidebar(Field<RecordCard>(form, "_recordCard"));
        VerifySegmentLabels(Field<SegmentedControl>(form, "_delaySeg"));
    }

    private static IEnumerable<Control> Descendants(Control parent)
    {
        foreach (Control control in parent.Controls)
        {
            yield return control;
            foreach (var child in Descendants(control)) yield return child;
        }
    }

    private static void VerifySegmentLabels(SegmentedControl choices)
    {
        var width = (choices.ClientSize.Width - 2 * choices.LogicalToDeviceUnits(3)) / choices.Items.Length;
        foreach (var label in choices.Items)
        {
            var textWidth = TextRenderer.MeasureText(label, choices.Font, Size.Empty,
                TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width;
            Require(textWidth <= width, $"Segment label cut off: {label}, text {textWidth}, cell {width}.");
        }
    }

    private static void VerifyAutoLayout(MainForm form)
    {
        var x = Field<NumberStepper>(form, "_autoX");
        var y = Field<NumberStepper>(form, "_autoY");
        var start = Field<FlatButton>(form, "_autoStartButton");
        Require(x.Width > 0 && x.Bounds.Right < y.Left && y.Parent!.ClientRectangle.Contains(y.Bounds) &&
                start.Parent!.ClientRectangle.Contains(start.Bounds),
            "Coordinate fields and the start button must fit after resizing or switching themes.");
        VerifySidebar(Field<SegmentedControl>(form, "_autoPositionSeg"));
        foreach (var name in new[] { "_autoButtonSeg", "_autoClickType", "_autoPositionSeg", "_nav" })
            VerifySegmentLabels(Field<SegmentedControl>(form, name));
    }

    private static void VerifySidebar(Control control)
    {
        var sidebar = control.Parent!.Parent!.Parent!;
        var viewport = (Panel)sidebar.Parent!;
        Require(!viewport.HorizontalScroll.Visible && sidebar.Right <= viewport.ClientSize.Width &&
                sidebar.Controls.Cast<Control>().All(card => card.Right <= sidebar.ClientSize.Width),
            $"The sidebar must keep every column visible when its vertical scrollbar appears. " +
            $"Sidebar {sidebar.Bounds}; viewport {viewport.Size}, client {viewport.ClientSize}, display {viewport.DisplayRectangle}, " +
            $"bars {viewport.HorizontalScroll.Visible}/{viewport.VerticalScroll.Visible}.");
    }

    private static void VerifyButtons(Control parent)
    {
        foreach (Control child in parent.Controls)
        {
            if (child is Button button)
            {
                Require(button.Bounds.Right <= parent.ClientSize.Width + 1,
                    $"Button {button.Text} is cut off.");
            }
            VerifyButtons(child);
        }
    }

    private static T Field<T>(object parent, string name) =>
        (T)parent.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(parent)!;

    private static void Call(object parent, string name, params object[] args) =>
        parent.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(parent, args);

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
