using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using ClickFlow.UI;

namespace ClickFlow.Core;

public sealed class AppSettings
{
    public double PlaybackSpeed { get; set; } = 1.0;
    public int LoopCount { get; set; } = 1;
    public int StartDelaySeconds { get; set; } = 3;
    public bool RecordMouseMoves { get; set; } = true;
    public bool RestoreCursor { get; set; } = true;
    public string ThemeId { get; set; } = "deep-space";
    public int CustomThemeArgb { get; set; }
    public double UiScale { get; set; } = 1.0;
    public string Language { get; set; } = "zh-CN";
    public string StartupPage { get; set; } = "macro";
    public bool CheckUpdatesOnStartup { get; set; }
    public string? LastRecordingFile { get; set; }

    public bool AutoUseCurrentPosition { get; set; } = true;
    public int AutoX { get; set; }
    public int AutoY { get; set; }
    public MouseButtonKind AutoButton { get; set; } = MouseButtonKind.Left;
    public int AutoIntervalMs { get; set; } = 100;
    public int AutoCount { get; set; }
    public int AutoJitterPx { get; set; }
    public bool AutoDoubleClick { get; set; }
    public List<AutoClickPreset> AutoPresets { get; set; } = [];
    public Dictionary<HotkeyAction, HotkeyBinding> Hotkeys { get; set; } = [];

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? AdditionalSettings { get; set; }

    internal bool PreserveInvalidSettings { get; set; }
}

internal static class LocalMemory
{
    private static readonly string? DataOverride = Environment.GetEnvironmentVariable("CLICKFLOW_DATA_DIR");
    private static readonly string AdjacentData = Path.Combine(AppContext.BaseDirectory, "data");
    private static readonly JsonSerializerOptions SettingsOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static string DataDirectory { get; } = ResolveDataDirectory(
        AppContext.BaseDirectory,
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        DataOverride);
    private static string SettingsPath => Path.Combine(DataDirectory, "settings.json");

    public static AppSettings LoadSettings()
    {
        try
        {
            return File.Exists(SettingsPath) ? ReadSettings(SettingsPath) : new AppSettings();
        }
        catch (JsonException)
        {
            // Keep the original bytes for recovery before the next successful save.
            return new AppSettings { PreserveInvalidSettings = true };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new AppSettings();
        }
    }

    public static void SaveSettings(AppSettings settings)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(settings, SettingsOptions);
        if (settings.PreserveInvalidSettings && File.Exists(SettingsPath))
        {
            File.Copy(SettingsPath, Path.Combine(DataDirectory, "settings.invalid.json"), overwrite: true);
        }
        WriteIfChanged(SettingsPath, bytes);
        settings.PreserveInvalidSettings = false;
    }

    public static string? RestoreAdjacentData()
    {
        return string.IsNullOrWhiteSpace(DataOverride) ? RestoreAdjacentData(AdjacentData) : null;
    }

    internal static string? RestoreAdjacentData(string adjacentData)
    {
        if (string.Equals(DataDirectory, adjacentData, StringComparison.OrdinalIgnoreCase) ||
            !IsMemoryDirectory(adjacentData))
        {
            return null;
        }

        var directoryKey = Convert.ToHexString(SHA256.HashData(
            Encoding.UTF8.GetBytes(adjacentData.ToUpperInvariant())));
        var marker = Path.Combine(DataDirectory, $"migrated-{directoryKey}.done");
        if (File.Exists(marker))
        {
            return null;
        }

        try
        {
            var legacySettings = Path.Combine(adjacentData, "settings.json");
            var invalidSettings = false;
            if (!File.Exists(SettingsPath) && File.Exists(legacySettings))
            {
                try
                {
                    SaveSettings(ReadSettings(legacySettings));
                }
                catch (JsonException)
                {
                    invalidSettings = true;
                }
            }

            var result = RecordingLibrary.RestoreFrom(adjacentData);
            WriteAtomically(marker, _ => { });
            return invalidSettings || result.Unreadable > 0
                ? L.T(
                    "部分旧版数据无法读取。原文件仍在旧版 data 文件夹。",
                    "Some previous data could not be read. The original files are in the old data folder.")
                : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return L.T(
                $"旧版数据恢复未完成。可在设置中重试找回录制。\n{ex.Message}",
                $"Previous data recovery did not finish. You can retry from Settings.\n{ex.Message}");
        }
    }

    public static bool IsMemoryDirectory(string directory) =>
        Directory.Exists(Path.Combine(directory, "recordings")) ||
        File.Exists(Path.Combine(directory, "last-session.cfmacro")) ||
        File.Exists(Path.Combine(directory, "settings.json"));

    public static void OpenDirectory(string? path = null)
    {
        path ??= DataDirectory;
        Directory.CreateDirectory(path);
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }

    internal static void WriteIfChanged(string path, byte[] bytes)
    {
        // Settings and diagnostics are small. Avoid a synced temp file + rename on every startup/exit.
        if (bytes.Length <= 64 * 1024 && File.Exists(path))
        {
            using var current = File.OpenRead(path);
            if (current.Length == bytes.Length)
            {
                var previous = new byte[bytes.Length];
                current.ReadExactly(previous);
                if (previous.AsSpan().SequenceEqual(bytes)) return;
            }
        }
        WriteAtomically(path, file => file.Write(bytes));
    }

    internal static void WriteAtomically(string path, Action<FileStream> write, bool overwrite = true)
    {
        path = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporaryPath = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            using (var file = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                write(file);
                file.Flush(flushToDisk: true);
            }

            File.Move(temporaryPath, path, overwrite);
        }
        finally
        {
            try
            {
                File.Delete(temporaryPath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Retain the exception from the original write, if any.
            }
        }
    }

    private static AppSettings ReadSettings(string path)
    {
        using var file = File.OpenRead(path);
        var settings = JsonSerializer.Deserialize<AppSettings>(file, SettingsOptions)
            ?? throw new JsonException("Empty ClickFlow settings.");
        // Keep the displayed values and execution plan identical, including older hand-edited profiles.
        settings.PlaybackSpeed = Math.Round(Math.Clamp(settings.PlaybackSpeed, 0.25, 4), 2);
        settings.LoopCount = Math.Clamp(settings.LoopCount, 1, 999);
        if (settings.StartDelaySeconds is not (0 or 3 or 5)) settings.StartDelaySeconds = 3;
        settings.UiScale = Math.Clamp(settings.UiScale, 0.9, 1.1);
        if (settings.AutoButton is < MouseButtonKind.Left or > MouseButtonKind.Middle)
            settings.AutoButton = MouseButtonKind.Left;
        settings.AutoIntervalMs = Math.Clamp(settings.AutoIntervalMs, 10, 60_000);
        settings.AutoCount = settings.AutoCount < 0 ? 1 : Math.Min(settings.AutoCount, 999_999);
        settings.AutoJitterPx = Math.Clamp(settings.AutoJitterPx, 0, 50);
        settings.AutoPresets ??= [];
        settings.Hotkeys ??= [];
        return settings;
    }

    internal static string ResolveDataDirectory(string executableDirectory, string localAppData, string? dataOverride)
    {
        if (!string.IsNullOrWhiteSpace(dataOverride))
        {
            return Path.GetFullPath(dataOverride);
        }

        var flag = Path.Combine(executableDirectory, "portable.flag");
        if (File.Exists(flag))
        {
            try
            {
                if (string.Equals(File.ReadAllText(flag).Trim(), "portable", StringComparison.OrdinalIgnoreCase))
                {
                    return Path.Combine(localAppData, "ClickFlow");
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Preserve the portable path if the marker cannot be read.
            }
            return Path.Combine(executableDirectory, "data");
        }

        return Path.Combine(localAppData, "ClickFlow");
    }
}
