using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using ClickFlow.UI;

namespace ClickFlow.Core;

internal readonly record struct RestoreResult(int Added, int Unreadable);

/// <summary>
/// Persistent recording library. The index caches metadata from the macro files.
/// </summary>
internal static class RecordingLibrary
{
    private static readonly object Sync = new();
    private static readonly List<RecordingEntry> Entries = new();
    private static bool _loaded;

    private static readonly JsonSerializerOptions IndexOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static string FolderPath { get; } = Path.Combine(LocalMemory.DataDirectory, "recordings");
    private static string IndexPath => Path.Combine(FolderPath, "library.json");

    public static IReadOnlyList<RecordingEntry> All
    {
        get
        {
            lock (Sync)
            {
                EnsureLoaded();
                return Entries.ToArray();
            }
        }
    }

    public static RecordingEntry Add(MacroDocument document)
    {
        lock (Sync)
        {
            EnsureLoaded();
            var fileName = $"rec-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}{MacroStore.Extension}";
            var entry = SaveEntry(document, fileName);
            Entries.Add(entry);
            SortAndSave();
            return entry;
        }
    }

    public static MacroDocument LoadDocument(RecordingEntry entry) => MacroStore.Load(entry.FilePath);

    public static Task<MacroDocument> LoadDocumentAsync(RecordingEntry entry, CancellationToken token) =>
        MacroStore.LoadAsync(entry.FilePath, token);

    public static RecordingEntry Update(RecordingEntry entry, MacroDocument document)
    {
        lock (Sync)
        {
            return ReplaceEntry(FindEntry(entry), document);
        }
    }

    public static RecordingEntry Rename(RecordingEntry entry, string name) =>
        ChangeMetadata(entry, document => document.Name = name);

    public static RecordingEntry SetPinned(RecordingEntry entry, bool pinned)
    {
        return ChangeMetadata(entry, document => document.Pinned = pinned);
    }

    private static RecordingEntry ChangeMetadata(RecordingEntry entry, Action<MacroDocument> change)
    {
        lock (Sync)
        {
            var index = FindEntry(entry);
            var document = LoadDocument(entry);
            change(document);
            return ReplaceEntry(index, document);
        }
    }

    private static RecordingEntry ReplaceEntry(int index, MacroDocument document)
    {
        var updated = SaveEntry(document, Entries[index].FileName);
        Entries[index] = updated;
        SortAndSave();
        return updated;
    }

    public static void Export(RecordingEntry entry, string destination)
    {
        var path = Path.GetFullPath(destination);
        var relative = Path.GetRelativePath(LocalMemory.DataDirectory, path);
        if (!Path.IsPathRooted(relative) && relative != ".." &&
            !relative.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
        {
            throw new IOException(L.T("请选择本地记忆目录以外的位置。", "Choose a location outside the local memory folder."));
        }

        lock (Sync)
        {
            FindEntry(entry);
            using var source = File.OpenRead(entry.FilePath);
            LocalMemory.WriteAtomically(path, source.CopyTo);
        }
    }

    private static int FindEntry(RecordingEntry entry)
    {
        EnsureLoaded();
        var index = Entries.FindIndex(item => SamePath(item.FileName, entry.FileName));
        return index >= 0 ? index : throw new FileNotFoundException(
            L.T("这条录制已不在历史里。", "This recording is no longer in History."));
    }

    private static RecordingEntry SaveEntry(MacroDocument document, string fileName)
    {
        var path = Path.Combine(FolderPath, fileName);
        MacroStore.Save(path, document);
        return BuildEntry(document, new FileInfo(path));
    }

    public static void Delete(RecordingEntry entry)
    {
        lock (Sync)
        {
            EnsureLoaded();
            File.Delete(entry.FilePath);
            Entries.RemoveAll(item => SamePath(item.FileName, entry.FileName));
            SaveIndex();
        }
    }

    public static RecordingEntry Import(string path)
    {
        var fullPath = Path.GetFullPath(path);
        var document = MacroStore.Load(fullPath);
        var fileName = Path.GetFileName(fullPath);
        if (!IsRecordingFileName(fileName) ||
            !SamePath(Path.GetDirectoryName(fullPath)!, FolderPath))
        {
            document.CreatedUtc = DateTime.UtcNow;
            return Add(document);
        }

        lock (Sync)
        {
            EnsureLoaded();
            var existing = Entries.Find(entry => SamePath(entry.FileName, fileName));
            if (existing != null)
            {
                return existing;
            }

            var entry = BuildEntry(document, new FileInfo(fullPath));
            Entries.Add(entry);
            SortAndSave();
            return entry;
        }
    }

    public static RestoreResult RestoreFrom(string dataDirectory)
    {
        lock (Sync)
        {
            EnsureLoaded();
            if (SamePath(dataDirectory, LocalMemory.DataDirectory))
            {
                return default;
            }

            var added = 0;
            var unreadable = 0;
            try
            {
                foreach (var path in EnumerateLegacyRecordings(dataDirectory))
                {
                    try
                    {
                        if (RestoreFile(path))
                        {
                            added++;
                        }
                    }
                    catch (Exception ex) when (ex is JsonException or InvalidDataException)
                    {
                        unreadable++;
                    }
                }
            }
            finally
            {
                if (added > 0)
                {
                    SortAndSave();
                }
            }

            return new RestoreResult(added, unreadable);
        }
    }

    public static void OpenFolder() => LocalMemory.OpenDirectory(FolderPath);

    private static IEnumerable<string> EnumerateLegacyRecordings(string dataDirectory)
    {
        var recordings = Path.Combine(dataDirectory, "recordings");
        if (Directory.Exists(recordings))
        {
            foreach (var path in Directory.EnumerateFiles(recordings, "*" + MacroStore.Extension))
            {
                yield return path;
            }
        }

        var lastSession = Path.Combine(dataDirectory, "last-session.cfmacro");
        if (File.Exists(lastSession))
        {
            yield return lastSession;
        }
    }

    private static bool RestoreFile(string path)
    {
        using var source = File.OpenRead(path);
        var fileName = Path.GetFileName(path);
        var destination = Path.Combine(FolderPath, fileName);
        if (File.Exists(destination))
        {
            var sourceHash = Convert.ToHexString(SHA256.HashData(source));
            if (sourceHash == HashFile(destination))
            {
                return false;
            }

            fileName = $"restored-{sourceHash}{MacroStore.Extension}";
            destination = Path.Combine(FolderPath, fileName);
            if (File.Exists(destination) && sourceHash == HashFile(destination))
            {
                return false;
            }
        }

        source.Position = 0;
        var document = MacroStore.Read(source, path);
        source.Position = 0;
        LocalMemory.WriteAtomically(destination, source.CopyTo, overwrite: false);
        Entries.Add(BuildEntry(document, new FileInfo(destination)));
        return true;
    }

    private static string HashFile(string path)
    {
        using var file = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(file));
    }

    private static void EnsureLoaded()
    {
        if (_loaded)
        {
            return;
        }

        Directory.CreateDirectory(FolderPath);
        var indexRead = LoadIndex();
        var changed = Entries.RemoveAll(entry => !File.Exists(entry.FilePath)) > 0;
        changed |= MigrateLegacySession();
        changed |= ScanForNewFiles();

        SortEntries();
        if (changed || !indexRead)
        {
            SaveIndex();
        }
        _loaded = true;
    }

    private static bool LoadIndex()
    {
        Entries.Clear();
        try
        {
            using var file = File.OpenRead(IndexPath);
            var index = JsonSerializer.Deserialize<RecordingIndex>(file, IndexOptions);
            if (index?.Entries == null)
            {
                return false;
            }

            var knownNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Entries.AddRange(index.Entries.Where(entry => entry != null &&
                IsRecordingFileName(entry.FileName) &&
                !string.IsNullOrWhiteSpace(entry.Name) &&
                entry.DurationMs is >= 0 and <= long.MaxValue / TimeSpan.TicksPerMillisecond &&
                knownNames.Add(entry.FileName)));
            return Entries.Count == index.Entries.Count;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return false;
        }
    }

    private static bool MigrateLegacySession()
    {
        var path = Path.Combine(LocalMemory.DataDirectory, "last-session.cfmacro");
        if (!File.Exists(path))
        {
            return false;
        }

        try
        {
            var added = RestoreFile(path);
            File.Delete(path);
            return added;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            // Keep an unreadable or inaccessible legacy file for manual recovery.
            return false;
        }
    }

    private static bool ScanForNewFiles()
    {
        var changed = false;
        var known = Entries.ToDictionary(entry => entry.FileName, StringComparer.OrdinalIgnoreCase);
        foreach (var path in Directory.EnumerateFiles(FolderPath, "*" + MacroStore.Extension))
        {
            var fileName = Path.GetFileName(path);
            var info = new FileInfo(path);
            try
            {
                // A file may disappear or become unavailable during enumeration.
                known.TryGetValue(fileName, out var previous);
                if (previous != null && previous.FileSize == info.Length &&
                    previous.FileWriteTimeUtcTicks == info.LastWriteTimeUtc.Ticks)
                {
                    continue;
                }

                var entry = BuildEntry(MacroStore.Load(path), info);
                if (previous != null)
                {
                    Entries.Remove(previous);
                }
                Entries.Add(entry);
                changed = true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
            {
                // Other recordings remain available when one file cannot be read.
            }
        }

        return changed;
    }

    private static RecordingEntry BuildEntry(MacroDocument document, FileInfo file)
    {
        var name = string.IsNullOrWhiteSpace(document.Name)
            ? L.T($"录制 {DateTime.Now:MM-dd HH:mm}", $"Recording {DateTime.Now:MM-dd HH:mm}")
            : document.Name.Trim();
        if (name.Length > 80)
        {
            name = name[..77] + "…";
        }

        var summary = DisplayActionBuilder.Summarize(document.Events);
        return new RecordingEntry
        {
            Id = Path.GetFileNameWithoutExtension(file.Name),
            FileName = file.Name,
            Name = name,
            CreatedUtc = document.CreatedUtc,
            DurationMs = document.DurationMs,
            ActionCount = summary.ActionCount,
            ClickCount = summary.ClickCount,
            DragCount = summary.DragCount,
            KeyCount = summary.KeyCount,
            ScrollCount = summary.ScrollCount,
            EventCount = document.Events.Count,
            Pinned = document.Pinned,
            FileSize = file.Length,
            FileWriteTimeUtcTicks = file.LastWriteTimeUtc.Ticks
        };
    }

    private static bool IsRecordingFileName(string? name) =>
        !string.IsNullOrWhiteSpace(name) &&
        name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 &&
        string.Equals(Path.GetExtension(name), MacroStore.Extension, StringComparison.OrdinalIgnoreCase);

    private static bool SamePath(string left, string right) =>
        string.Equals(Path.TrimEndingDirectorySeparator(left), Path.TrimEndingDirectorySeparator(right),
            StringComparison.OrdinalIgnoreCase);

    private static void SortAndSave()
    {
        SortEntries();
        SaveIndex();
    }

    private static void SortEntries()
    {
        Entries.Sort((first, second) =>
        {
            var pins = second.Pinned.CompareTo(first.Pinned);
            if (pins != 0)
            {
                return pins;
            }

            var times = second.CreatedUtc.CompareTo(first.CreatedUtc);
            return times != 0 ? times : StringComparer.OrdinalIgnoreCase.Compare(first.FileName, second.FileName);
        });
    }

    private static void SaveIndex()
    {
        try
        {
            LocalMemory.WriteAtomically(IndexPath, file =>
                JsonSerializer.Serialize(file, new RecordingIndex { Entries = Entries }, IndexOptions));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A later startup can rebuild the index from the durable macro files.
        }
    }
}
