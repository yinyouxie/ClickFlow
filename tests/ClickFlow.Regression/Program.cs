using System.Diagnostics;
using ClickFlow.Core;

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

    var events = new List<MacroEvent>(200_000);
    for (var i = 0; i < 100_000; i++)
    {
        events.Add(new MacroEvent { T = i * 2, Kind = MacroEventKind.KeyDown, Data = 65 });
        events.Add(new MacroEvent { T = i * 2 + 1, Kind = MacroEventKind.KeyUp, Data = 65 });
    }
    var clock = Stopwatch.StartNew();
    var summary = DisplayActionBuilder.Build(events, sortActions: false).Summary;
    Require(summary.KeyCount == 100_000, "A large recording must retain every key press.");
    Console.WriteLine($"200,000 events summarized in {clock.ElapsedMilliseconds} ms.");
    Console.WriteLine("ClickFlow regression checks passed.");
}
finally
{
    root.Delete(recursive: true);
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
