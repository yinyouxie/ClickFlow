using System.Diagnostics;
using System.Reflection;
using ClickFlow.Core;
using ClickFlow.UI;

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
                ((ClickFlow.UI.Controls.RecordingCard)history.Controls[0]).Entry.FileName == entries[^1].FileName,
                "Search must display just the matching recording.");
            search.Clear();
            Call(form, "NavigateHistory", 4);
            Require(history.Controls.Count == 4, "The last page should contain the remaining four recordings.");
            Call(form, "NavigateHistory", -4);

            form.ClientSize = new Size(1290, 825);
            form.PerformLayout();
            var nav = Field<ClickFlow.UI.Controls.SegmentedControl>(form, "_nav");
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
            Console.WriteLine($"Desktop smoke: 100 recordings, search and paging, Chinese/English dialogs, DPI {form.DeviceDpi}, page switch P95 {switches[94]:F2} ms.");
            form.Close();
        }
        finally
        {
            root.Delete(recursive: true);
        }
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
