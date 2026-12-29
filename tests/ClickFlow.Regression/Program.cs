using System.Diagnostics;
using System.Drawing;
using System.IO.Compression;
using System.Text.Json;
using ClickFlow.Core;

if (args is ["--input-target"])
{
    InputTarget.Run();
    return;
}

if (args is ["--ui-smoke" or "--ui-layout", var uiSample])
{
    try { DesktopSmoke.Run(Path.GetFullPath(uiSample), args[0] == "--ui-smoke"); }
    catch (Exception ex)
    {
        Console.Error.WriteLine(ex);
        Environment.ExitCode = 1;
    }
    return;
}

var root = Directory.CreateTempSubdirectory("ClickFlow.Regression-");
try
{
    var profile = Path.Combine(root.FullName, "profile");
    var previous = Path.Combine(root.FullName, "previous", "data");
    Environment.SetEnvironmentVariable("CLICKFLOW_DATA_DIR", profile);

    var previousLibrary = Directory.CreateDirectory(Path.Combine(previous, "recordings"));
    var oldProgram = Path.GetDirectoryName(previous)!;
    var newProgram = Directory.CreateDirectory(Path.Combine(root.FullName, "new-version")).FullName;
    var flag = Path.Combine(oldProgram, "portable.flag");
    File.WriteAllText(flag, "portable\n");
    var userData = Path.Combine(root.FullName, "LocalAppData");
    Require(LocalMemory.ResolveDataDirectory(oldProgram, userData, null) ==
        LocalMemory.ResolveDataDirectory(newProgram, userData, null),
        "A legacy release and a fresh extract must both use the same saved profile.");
    File.WriteAllText(flag, "");
    Require(LocalMemory.ResolveDataDirectory(oldProgram, userData, null) == previous,
        "An explicit portable marker must keep the data next to the application.");
    Require(LocalMemory.ResolveDataDirectory(oldProgram, userData, profile) == profile,
        "An explicit profile override must take precedence.");

    Require(LocalMemory.DataDirectory == profile && LocalMemory.RestoreAdjacentData() == null &&
        !Directory.Exists(profile), "An override must skip automatic imports and never touch an adjacent profile.");

    var originalFile = Path.Combine(previousLibrary.FullName, "original.cfmacro");
    File.Copy(args[0], originalFile);
    File.WriteAllText(Path.Combine(previous, "settings.json"), """
        {"PlaybackSpeed":1.5,"LastRecordingFile":"original.cfmacro"}
        """);
    Directory.CreateDirectory(RecordingLibrary.FolderPath);
    File.WriteAllText(Path.Combine(RecordingLibrary.FolderPath, "library.json"), "invalid json");

    Require(LocalMemory.RestoreAdjacentData(previous) == null, "Adjacent restore should succeed.");
    var settings = LocalMemory.LoadSettings();
    Require(settings.PlaybackSpeed == 1.5 && settings.LastRecordingFile == "original.cfmacro" &&
        settings.RestoreCursor, "Previous settings and omitted defaults should be restored.");
    Require(RecordingLibrary.All is [{ FileName: "original.cfmacro" }] &&
        File.ReadAllBytes(originalFile).SequenceEqual(File.ReadAllBytes(RecordingLibrary.All[0].FilePath)),
        "The prior library must be rebuilt from an unchanged copy of the macro.");

    settings.StartDelaySeconds = 0;
    settings.RecordMouseMoves = false;
    settings.RestoreCursor = false;
    settings.AutoUseCurrentPosition = false;
    LocalMemory.SaveSettings(settings);
    settings = LocalMemory.LoadSettings();
    Require(settings.StartDelaySeconds == 0 && !settings.RecordMouseMoves &&
        !settings.RestoreCursor && !settings.AutoUseCurrentPosition &&
        settings.LastRecordingFile == "original.cfmacro", "Explicit default values must survive a round trip.");

    var original = RecordingLibrary.All[0];
    using (File.Open(original.FilePath, FileMode.Open, FileAccess.Read, FileShare.Read))
    {
        RequireThrows<IOException>(() => RecordingLibrary.Delete(original));
        Require(RecordingLibrary.All.Contains(original), "Failed file deletion must retain the history entry.");
    }
    RecordingLibrary.Delete(original);
    Require(LocalMemory.RestoreAdjacentData(previous) == null && RecordingLibrary.All.Count == 0,
        "Automatic migration must not re-import a recording deleted from the new profile.");
    Require(File.Exists(originalFile), "Recovery must preserve the source recording.");

    var firstRestore = RecordingLibrary.RestoreFrom(previous);
    Require(firstRestore.Added == 1, "Explicit recovery should restore the original file.");
    Require(RecordingLibrary.RestoreFrom(previous).Added == 0, "Repeated recovery must skip copies.");
    var differentFile = MacroStore.Load(originalFile);
    differentFile.Name = "Same filename, different recording";
    MacroStore.Save(originalFile, differentFile);
    Require(RecordingLibrary.RestoreFrom(previous).Added == 1 &&
        RecordingLibrary.RestoreFrom(previous).Added == 0 && RecordingLibrary.All.Count == 2,
        "Filename collisions must preserve both recordings without retry duplicates.");

    var backup = Directory.CreateDirectory(RecordingLibrary.FolderPath + "-backup");
    var nestedMacro = Path.Combine(backup.FullName, "backup.cfmacro");
    File.Copy(args[0], nestedMacro);
    var imported = RecordingLibrary.Import(nestedMacro);
    Require(RecordingLibrary.All.Contains(imported) && RecordingLibrary.Import(imported.FilePath) == imported,
        "A sibling backup must import, and a known recording in the library must not duplicate.");

    var malformed = Path.Combine(root.FullName, "invalid.cfmacro");
    foreach (var json in new[]
    {
        """{"Version":99,"Events":[{}]}""",
        """{"Events":[{"Kind":99}]}""",
        """{"Events":[{"Kind":"Down","Data":99}]}""",
        """{"Events":[{"Kind":"KeyDown","Data":0}]}""",
        """{"Events":[{"T":-1}]}"""
    })
    {
        File.WriteAllText(malformed, json);
        RequireThrows<InvalidDataException>(() => RecordingLibrary.Import(malformed));
    }

    var settingsPath = Path.Combine(profile, "settings.json");
    var lastSettings = File.ReadAllText(settingsPath);
    using (File.Open(settingsPath, FileMode.Open, FileAccess.Read, FileShare.Read))
    {
        settings.StartDelaySeconds = 5;
        try
        {
            LocalMemory.SaveSettings(settings);
            throw new InvalidOperationException("Replacing locked settings should fail.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Windows error codes for replacing a locked file can vary.
        }
    }
    Require(File.ReadAllText(settingsPath) == lastSettings &&
        !Directory.EnumerateFiles(profile, "*.tmp").Any(), "A failed settings write must keep the last saved copy.");

    CheckEditing(root.FullName, nestedMacro);
    CheckWindowPlayback();
    CheckPreferences(settings);
    CheckProfileWrites(profile);
    CheckUpdatePackage(root.FullName);
    CheckTimeline(originalFile);
    InputSafety.Check();

    var events = new List<MacroEvent>(200_000);
    for (var i = 0; i < 100_000; i++)
    {
        events.Add(new MacroEvent { T = i * 2, Kind = MacroEventKind.KeyDown, Data = 65 });
        events.Add(new MacroEvent { T = i * 2 + 1, Kind = MacroEventKind.KeyUp, Data = 65 });
    }
    var clock = Stopwatch.StartNew();
    var before = GC.GetAllocatedBytesForCurrentThread();
    var summary = DisplayActionBuilder.Summarize(events);
    var summaryBytes = GC.GetAllocatedBytesForCurrentThread() - before;
    var summaryMs = clock.ElapsedMilliseconds;
    clock.Restart();
    before = GC.GetAllocatedBytesForCurrentThread();
    var preview = DisplayActionBuilder.Preview(events, 40);
    var previewBytes = GC.GetAllocatedBytesForCurrentThread() - before;
    var previewMs = clock.ElapsedMilliseconds;
    clock.Restart();
    before = GC.GetAllocatedBytesForCurrentThread();
    var full = DisplayActionBuilder.Build(events, sortActions: false);
    var fullBytes = GC.GetAllocatedBytesForCurrentThread() - before;
    var fullMs = clock.ElapsedMilliseconds;
    Require(summary.KeyCount == 100_000 && preview.Summary.KeyCount == 100_000 &&
        preview.Actions.Count == 40 && preview.Actions.SequenceEqual(full.Actions.Take(40)),
        "A large recording must retain every key press while limiting the preview.");
    Require(summaryBytes < 128 * 1024 && previewBytes < 512 * 1024,
        "History must not format or allocate a row per action outside the preview.");
    Console.WriteLine($"200,000 events: summary {summaryMs} ms / {summaryBytes} B, preview {previewMs} ms / {previewBytes} B, " +
        $"full timeline (unsorted) {fullMs} ms / {fullBytes} B allocated on the current thread.");
    Console.WriteLine("ClickFlow regression checks passed.");
}
finally
{
    root.Delete(recursive: true);
}

static void CheckTimeline(string originalFile)
{
    List<MacroEvent> events =
    [
        new() { Kind = MacroEventKind.Down, T = 0 },
        new() { Kind = MacroEventKind.KeyDown, Data = 0xA2, T = 0 },
        new() { Kind = MacroEventKind.KeyDown, Data = 0xA1, T = 0 },
        new() { Kind = MacroEventKind.KeyDown, Data = 'C', T = 0 },
        new() { Kind = MacroEventKind.KeyDown, Data = 'C', T = 1 },
        new() { Kind = MacroEventKind.KeyUp, Data = 'C', T = 10 },
        new() { Kind = MacroEventKind.KeyDown, Data = 0xA2, T = 20 },
        new() { Kind = MacroEventKind.KeyUp, Data = 0xA1, T = 25 },
        new() { Kind = MacroEventKind.KeyUp, Data = 0xA2, T = 26 },
        new() { Kind = MacroEventKind.Wheel, Data = 120, T = 30 },
        new() { Kind = MacroEventKind.Wheel, Data = 240, T = 42 },
        new() { Kind = MacroEventKind.Wheel, Data = 120, T = 43, Horizontal = true },
        new() { Kind = MacroEventKind.Up, T = 80, X = 45 },
        new() { Kind = MacroEventKind.WaitForWindow, T = 87, Wait = new("Example", 3000) },
        new() { Kind = MacroEventKind.Down, T = 90 },
        new() { Kind = MacroEventKind.KeyDown, Data = 'A', T = 100 }
    ];
    var full = DisplayActionBuilder.Build(events);
    Require(full.Actions is [{ Kind: DisplayActionKind.Drag, DurationMs: 80 },
        { Title: "Ctrl + Shift + C", DurationMs: 10 }, { Count: 3, DurationMs: 12 },
        { Horizontal: true }, { Kind: DisplayActionKind.Wait }, { Kind: DisplayActionKind.Click },
        { Title: "A" }], "Physical modifier keys, a held drag, scroll direction and pending keys must be preserved.");

    var counts = DisplayActionBuilder.Summarize(events);
    Require(counts is { ActionCount: 7, DragCount: 1, KeyCount: 2, ClickCount: 1, ScrollCount: 2, DurationMs: 100 },
        "A summary must count actions with exactly the same rules as the full timeline.");
    for (var n = 0; n <= full.Actions.Count; n++)
    {
        var result = DisplayActionBuilder.Preview(events, n);
        Require(result.Actions.SequenceEqual(full.Actions.Take(n)) && result.Summary.ActionCount == counts.ActionCount,
            "A bounded preview must include early drags, resolve held keys and handle ties deterministically.");
    }

    var cancelled = new CancellationToken(true);
    RequireThrows<OperationCanceledException>(() => DisplayActionBuilder.Preview(events, 2, cancelled));
    RequireThrows<OperationCanceledException>(() => MacroStore.LoadAsync(originalFile, cancelled).GetAwaiter().GetResult());
    Require(MacroStore.LoadAsync(originalFile, default).GetAwaiter().GetResult().Events.Count ==
        MacroStore.Load(originalFile).Events.Count, "Cancellable macro reads must use the same validation as imports.");
}

static void CheckEditing(string root, string originalPath)
{
    var recording = RecordingLibrary.Import(originalPath);
    var originalBytes = File.ReadAllBytes(recording.FilePath);
    var legacy = RecordingLibrary.LoadDocument(recording);
    Require(legacy.Version == 1, "The original sample must open as a version 1 macro.");

    var draft = new MacroDocument
    {
        Name = "Editing fixture",
        Events =
        [
            new() { Kind = MacroEventKind.Down, T = 100, X = 120, Y = 230 },
            new() { Kind = MacroEventKind.Up, T = 128, X = 120, Y = 230 },
            new() { Kind = MacroEventKind.KeyDown, T = 200, Data = 0xA2 },
            new() { Kind = MacroEventKind.KeyDown, T = 201, Data = 'C' },
            new() { Kind = MacroEventKind.KeyUp, T = 212, Data = 'C' },
            new() { Kind = MacroEventKind.KeyUp, T = 213, Data = 0xA2 },
            new() { Kind = MacroEventKind.Down, T = 400, X = 215, Y = 250 },
            new() { Kind = MacroEventKind.Move, T = 420, X = 250, Y = 275 },
            new() { Kind = MacroEventKind.Up, T = 450, X = 255, Y = 285 }
        ]
    };
    var editor = new MacroEditing(draft);
    var steps = editor.GetSteps();
    Require(steps is [{ Count: 2 }, { Count: 4 }, { Count: 3 }], "Clicks, shortcuts and drags must stay together.");
    editor.Edit(steps[0], 50, new Point(135, 200));
    Require(draft.Events[0] is { T: 50, X: 135, Y: 200 } && draft.Events[1] is { T: 78, X: 135, Y: 200 } &&
        draft.Events[2].T == 150, "Moving a click must affect both edges and keep the next gap.");
    editor.Remove(steps[1]);
    Require(draft.Events.Count == 5 && draft.Events[2].T == 265, "Deleting a chord leaves no stuck modifier or extra gap.");
    RequireThrows<ArgumentOutOfRangeException>(() =>
        editor.Edit(editor.GetSteps()[1], 0, new Point(int.MaxValue, 1)));
    Require(draft.Events[2].X == 215, "A failed drag edit must leave all original coordinates unchanged.");
    editor.InsertWait(2, new WindowWait("Test dialog", 2000));
    var finalSteps = editor.GetSteps();
    var trial = editor.Trial(finalSteps[2]);
    Require(trial.Events is [{ Kind: MacroEventKind.WaitForWindow, T: 0 }, { Kind: MacroEventKind.Down, T: 0 }, _, _] &&
        trial.Events[3].T == 50 && draft.Events[2].T == 78,
        "A trial after a window transition must carry its wait and keep the original timing intact.");
    draft.Events[0].X = 136;
    Require(trial.Events[1].X == 215, "Trial steps are independent of the editable draft.");

    var copy = RecordingLibrary.Add(draft);
    Require(copy.FileName != recording.FileName && originalBytes.SequenceEqual(File.ReadAllBytes(recording.FilePath)),
        "Saving a copy leaves the original recording intact.");
    var renamed = RecordingLibrary.Rename(copy, "Favorite");
    var pinned = RecordingLibrary.SetPinned(renamed, true);
    Require(RecordingLibrary.All[0] == pinned && RecordingLibrary.LoadDocument(pinned) is
        { Name: "Favorite", Pinned: true, Version: 2 }, "Pin and rename must persist in the macro and library.");

    var export = Path.Combine(root, "export.cfmacro");
    RecordingLibrary.Export(pinned, export);
    Require(File.ReadAllBytes(pinned.FilePath).SequenceEqual(File.ReadAllBytes(export)),
        "Export must preserve the stored bytes.");
    RequireThrows<IOException>(() => RecordingLibrary.Export(recording, pinned.FilePath));

    var lockedDraft = RecordingLibrary.LoadDocument(pinned);
    lockedDraft.Name = "Locked";
    using (File.Open(pinned.FilePath, FileMode.Open, FileAccess.Read, FileShare.Read))
    {
        try
        {
            RecordingLibrary.Update(pinned, lockedDraft);
            throw new InvalidOperationException("Replacing a locked macro should fail.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Windows error codes can differ for a locked destination.
        }
    }
    Require(RecordingLibrary.All[0].Name == "Favorite" && RecordingLibrary.LoadDocument(pinned).Name == "Favorite",
        "A failed edit must retain the previous file and metadata.");
}

static void CheckWindowPlayback()
{
    var binding = new WindowBinding("sample", "SampleWindow", "Window", -400, 100, 350, 250, 144);
    var shifted = new Rectangle(500, -60, 350, 250);
    Require(WindowPlayback.Translate(binding, shifted, 144, new Point(-300, 150)) == new Point(600, -10),
        "Window-relative coordinates must support moving across monitors and negative origins.");
    RequireThrows<InvalidOperationException>(() =>
        WindowPlayback.Translate(binding, shifted, 96, new Point(-300, 150)));
    RequireThrows<InvalidOperationException>(() =>
        WindowPlayback.Translate(binding, shifted, 144, new Point(0, 150)));
    RequireThrows<InvalidDataException>(() =>
        WindowPlayback.ValidateBinding(binding, [new MacroEvent { Kind = MacroEventKind.Down, X = 2000 }]));
    WindowPlayback.ValidateBinding(binding,
        [new MacroEvent { Kind = MacroEventKind.WaitForWindow }, new MacroEvent { Kind = MacroEventKind.Down, X = 2000 }]);
}

static void CheckPreferences(AppSettings settings)
{
    var key = new HotkeyBinding((int)'K', HotkeyModifiers.Control | HotkeyModifiers.Shift);
    Require(key.IsValid && !new HotkeyBinding((int)'K').IsValid &&
        !new HotkeyBinding((int)'F', HotkeyModifiers.Control).IsValid, "Global shortcuts must leave ordinary typing and History search alone.");
    Require(!new HotkeyBinding(0x09, HotkeyModifiers.Control).IsValid &&
        !new HotkeyBinding(0x73, HotkeyModifiers.Alt).IsValid && !new HotkeyBinding(0x7B).IsValid &&
        !new HotkeyBinding(0x2E, HotkeyModifiers.Control | HotkeyModifiers.Alt).IsValid &&
        Enum.GetValues<HotkeyAction>().All(action => HotkeyBinding.Default(action).IsValid),
        "Leave Tab navigation, Alt+F4, F12 and Ctrl+Alt+Delete available to the desktop.");
    var chord = new HotkeyChordState();
    chord.Update(0xA2, true);
    chord.Update(0xA3, true);
    chord.Update(0xA2, false);
    Require(chord.Modifiers == HotkeyModifiers.Control, "Either Control key can hold the modifier.");
    chord.Update(0xA3, false);
    Require(chord.Modifiers == HotkeyModifiers.None, "Releasing both modifiers clears the chord.");

    settings.Hotkeys[HotkeyAction.Stop] = key;
    settings.AutoDoubleClick = true;
    settings.AutoPresets.Add(new AutoClickPreset("Double", new AutoClickOptions
    {
        DoubleClick = true, X = -50, Y = 100, UseCurrentPosition = false, ClickCount = 3, IntervalMs = 650
    }));
    LocalMemory.SaveSettings(settings);
    var reloaded = LocalMemory.LoadSettings();
    Require(reloaded.AutoDoubleClick && reloaded.Hotkeys[HotkeyAction.Stop] == key &&
        reloaded.AutoPresets is [{ Options: { DoubleClick: true, ClickCount: 3, X: -50, IntervalMs: 650 } }],
        "Shortcuts, active click type and named presets must survive a settings round trip.");
}

static void CheckProfileWrites(string profile)
{
    var path = Path.Combine(profile, "settings.json");
    File.WriteAllText(path, """
        {"PlaybackSpeed":123,"StartDelaySeconds":2147483647,"LoopCount":0,"AutoButton":100,
         "AutoCount":-1,"AutoIntervalMs":0,"AutoJitterPx":-1,"UiScale":9,
         "Hotkeys":null,"AutoPresets":null,"ExtensionExample":{"Value":42}}
        """);
    var normalized = LocalMemory.LoadSettings();
    Require(normalized is { PlaybackSpeed: 4, StartDelaySeconds: 3, LoopCount: 1, AutoButton: MouseButtonKind.Left,
        AutoCount: 1, AutoIntervalMs: 10, AutoJitterPx: 0, UiScale: 1.1, Hotkeys.Count: 0, AutoPresets.Count: 0 },
        "Invalid values must not trigger an infinite click plan or a different speed from the UI.");
    LocalMemory.SaveSettings(normalized);
    using (var json = JsonDocument.Parse(File.ReadAllBytes(path)))
    {
        Require(json.RootElement.GetProperty("ExtensionExample").GetProperty("Value").GetInt32() == 42,
            "Saving a profile must preserve unrelated settings.");
    }
    File.SetLastWriteTimeUtc(path, new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
    var stamp = File.GetLastWriteTimeUtc(path);
    LocalMemory.SaveSettings(LocalMemory.LoadSettings());
    Require(File.GetLastWriteTimeUtc(path) == stamp, "Unchanged settings must avoid replacing the file.");

    File.WriteAllText(path, "{bad");
    var recovered = LocalMemory.LoadSettings();
    LocalMemory.SaveSettings(recovered);
    Require(File.ReadAllText(Path.Combine(profile, "settings.invalid.json")) == "{bad" &&
        LocalMemory.LoadSettings().PlaybackSpeed == 1, "Keep the previous malformed settings for recovery.");

    var log = Path.Combine(profile, "error.log");
    File.WriteAllBytes(log, new byte[LocalErrorLog.MaxBytes]);
    Require(LocalErrorLog.TryWrite(new IOException("Sample fault")) &&
        File.ReadAllText(log).Contains("Sample fault") && new FileInfo(log).Length < 4096 &&
        new FileInfo(Path.Combine(profile, "error.previous.log")).Length == LocalErrorLog.MaxBytes,
        "Rotate large logs without hiding the new error.");
    using (File.Open(log, FileMode.Open, FileAccess.Read, FileShare.Read))
        Require(!LocalErrorLog.TryWrite(new IOException("Locked")), "A failed log write must not report success.");
    Console.WriteLine("Profile: override, compatibility, unchanged write, invalid JSON backup and log rotation passed.");
}

static void CheckUpdatePackage(string root)
{
    var hash = new string('A', 64);
    const string name = "ClickFlow-v1.2.5-win-x64.zip";
    const string url = "https://github.com/yinyouxie/ClickFlow/releases/download/v1.2.5/" + name;
    using var release = JsonDocument.Parse($$"""
        {"tag_name":"v1.2.5","assets":[
          {"browser_download_url":"{{url}}","size":100,"digest":"sha256:{{hash}}"},
          {"browser_download_url":"{{url}}.sha256"}]}
        """);
    var update = UpdateChecker.ReadRelease(release.RootElement, "1.2.4");
    Require(update is { HasUpdate: true, Assets.Size: 100 } && update.Assets.Package.AbsoluteUri == url,
        "The in-app updater must use the established release assets.");
    Require(UpdateChecker.ReadRelease(release.RootElement, "1.2.5") is { HasUpdate: false, Assets: null },
        "An equal release must not be installed again.");
    Require(AppUpdate.ReadChecksum($"{hash}  {name}\r\n", name, $"sha256:{hash}") == hash,
        "The checksum sidecar must agree with the Release API digest.");
    RequireThrows<InvalidDataException>(() => AppUpdate.ReadChecksum($"{hash}  another.zip", name, null));

    var exe = Path.Combine(AppContext.BaseDirectory, "ClickFlow.exe");
    var zip = Path.Combine(root, "fixture.zip");
    using (var archive = ZipFile.Open(zip, ZipArchiveMode.Create))
    {
        archive.CreateEntryFromFile(exe, "ClickFlow/ClickFlow.exe");
    }
    var candidate = Path.Combine(root, "candidate.exe");
    var installedVersion = typeof(AppUpdate).Assembly.GetName().Version!.ToString(3);
    RequireThrows<InvalidDataException>(() => AppUpdate.VerifyPackage(zip, hash, candidate, installedVersion, default));
    Require(!File.Exists(candidate), "A hash mismatch must stop before extracting any program.");
    var verified = AppUpdate.VerifyPackage(zip, AppUpdate.HashFile(zip), candidate, installedVersion, default);
    Require(verified == AppUpdate.HashFile(exe),
        "The updater must select and verify the expected executable.");
}

static void Require(bool condition, string message)
{
    if (!condition)
    {
        throw new InvalidOperationException(message);
    }
}

static void RequireThrows<TException>(Action action) where TException : Exception
{
    try
    {
        action();
    }
    catch (TException)
    {
        return;
    }

    throw new InvalidOperationException($"Expected {typeof(TException).Name}.");
}
