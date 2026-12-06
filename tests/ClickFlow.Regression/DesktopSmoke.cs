using System.Diagnostics;
using System.Reflection;
using ClickFlow.Core;
using ClickFlow.UI;
using ClickFlow.UI.Controls;

internal static class DesktopSmoke
{
    public static void Run(string sample)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try { Verify(sample); }
            catch (Exception ex) { error = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error != null) throw new InvalidOperationException("ClickFlow desktop smoke check failed.", error);
    }

    private static void Verify(string sample)
    {
        var root = Directory.CreateTempSubdirectory("ClickFlow-Smoke-");
        try
        {
            Environment.SetEnvironmentVariable("CLICKFLOW_DATA_DIR", root.FullName);
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            Application.EnableVisualStyles();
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
            search.Text = "no matching recording";
            Require(Field<Label>(form, "_historyEmpty").Visible && !history.Visible,
                "A query with no results must show the empty state.");
            search.Clear();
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
            var switches = new double[100];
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
            var record = Field<RecordCard>(form, "_recordCard");
            var play = Field<FlatButton>(form, "_playButton");
            var speed = Field<NumberStepper>(form, "_speedStepper");
            var sections = new[] { record.Parent!.Parent!, play.Parent!.Parent!, speed.Parent!.Parent! }
                .Cast<RoundedPanel>().ToArray();
            Require(sections[0].Bottom < sections[1].Top && sections[1].Bottom < sections[2].Top,
                "Recording, playback controls and playback settings need separate vertical space.");
            Require(sections.Select(card => card.FillColor).Distinct().Count() == sections.Length,
                "The sidebar sections need distinct colors.");
            var darkRecordingFill = sections[0].FillColor;
            Call(form, "ApplyTheme", Theme.Resolve("white", 0));
            Require(sections[0].FillColor != darkRecordingFill && sections[0].SectionAccent == Theme.Accent &&
                    sections[0].Controls[0].BackColor == sections[0].FillColor && nav.SelectedTextColor == Theme.Text,
                "Section backgrounds and active tab text must update together in a light theme.");
            nav.SelectedIndex = 1;
            VerifyAutoLayout(form);
            Call(form, "ApplyTheme", Theme.Resolve("aurora", 0));
            VerifyAutoLayout(form);
            form.Close();

            LocalMemory.SaveSettings(new AppSettings { Language = "en-US", UiScale = 1.1 });
            using var english = new MainForm { ShowInTaskbar = false, Opacity = 0 };
            english.Show();
            english.Size = english.MinimumSize;
            english.PerformLayout();
            VerifyMacroLayout(english);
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
                using var settings = new SettingsDialog(new AppSettings { Language = language }, _ => { }, false);
                using var settingsImage = new Bitmap(settings.Width, settings.Height);
                settings.DrawToBitmap(settingsImage, settings.ClientRectangle);
                Require(Field<ClickFlow.UI.Controls.FlatButton>(settings, "_installUpdateButton").Width >= 180,
                    "The update entry must fit its label.");
            }
            Console.WriteLine($"Desktop smoke: 100 recordings, search and paging, compact Chinese/English layout, live theme changes, DPI {form.DeviceDpi}, page switch P95 {switches[94]:F2} ms.");
        }
        finally
        {
            root.Delete(recursive: true);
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
            "The search label and field should both be visible at the minimum width.");
        var history = Field<FlowLayoutPanel>(form, "_historyFlow");
        Require(!history.HorizontalScroll.Visible &&
                history.Controls.Cast<Control>().All(card => card.Right <= history.ClientSize.Width),
            "History must fit horizontally with and without a vertical scroll bar.");
        VerifySidebar(Field<RecordCard>(form, "_recordCard"));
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
