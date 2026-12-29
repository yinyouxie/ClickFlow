using System.Text.Json;
using System.Text.Json.Serialization;
using ClickFlow.UI;

namespace ClickFlow.Core;

internal static class MacroStore
{
    public const string Extension = ".cfmacro";
    internal const long MaxTimestamp = long.MaxValue / TimeSpan.TicksPerMillisecond;

    private static readonly JsonSerializerOptions FileOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault
    };

    public static void Save(string path, MacroDocument document)
    {
        Validate(document, path);
        LocalMemory.WriteAtomically(path, file => JsonSerializer.Serialize(file, document, FileOptions));
    }

    public static MacroDocument Load(string path)
    {
        using var file = File.OpenRead(path);
        return Read(file, path);
    }

    internal static async Task<MacroDocument> LoadAsync(string path, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        await using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            64 * 1024, System.IO.FileOptions.Asynchronous | System.IO.FileOptions.SequentialScan);
        var document = await JsonSerializer.DeserializeAsync<MacroDocument>(file, FileOptions, token)
            .ConfigureAwait(false) ?? throw new InvalidDataException(L.T("这不是有效的轻录宏。", "This is not a valid ClickFlow macro."));
        token.ThrowIfCancellationRequested();
        return Validate(document, path, token);
    }

    internal static MacroDocument Read(Stream file, string path)
    {
        var document = JsonSerializer.Deserialize<MacroDocument>(file, FileOptions)
            ?? throw new InvalidDataException(L.T("这不是有效的轻录宏。", "This is not a valid ClickFlow macro."));
        return Validate(document, path);
    }

    private static MacroDocument Validate(MacroDocument document, string path, CancellationToken token = default)
    {
        if (document.Version is < 1 or > MacroDocument.CurrentVersion)
        {
            throw new InvalidDataException(L.T(
                $"不支持的宏文件版本：{document.Version}。",
                $"Unsupported macro file version: {document.Version}."));
        }

        if (document.TargetWindow is { } binding && (document.Version < 2 || !binding.IsValid))
        {
            throw new InvalidDataException(L.T("宏的目标窗口信息无效。", "The macro's target window is invalid."));
        }

        if (document.RecordedWindow is { IsValid: false })
        {
            document.RecordedWindow = null;
        }

        document.Events ??= new List<MacroEvent>();
        document.Events.RemoveAll(evt => evt is null);
        if (document.IsEmpty)
        {
            throw new InvalidDataException(L.T("这个宏里没有任何操作。", "This macro contains no actions."));
        }

        var previousTime = 0L;
        var isOrdered = true;
        for (var i = 0; i < document.Events.Count; i++)
        {
            if ((i & 255) == 0) token.ThrowIfCancellationRequested();
            var evt = document.Events[i];
            if (!IsValid(evt, document.Version) || (evt.Wait != null && evt.Kind != MacroEventKind.WaitForWindow))
            {
                throw new InvalidDataException(L.T(
                    $"宏文件中的第 {i + 1} 个事件无效。",
                    $"Event {i + 1} in the macro file is invalid."));
            }

            isOrdered &= evt.T >= previousTime;
            previousTime = evt.T;
        }

        if (!isOrdered)
        {
            document.Events = document.Events.OrderBy(evt => evt.T).ToList();
        }

        if (document.TargetWindow is { } target)
        {
            WindowPlayback.ValidateBinding(target, document.Events);
        }

        if (string.IsNullOrWhiteSpace(document.Name))
        {
            document.Name = Path.GetFileNameWithoutExtension(path);
        }

        return document;
    }

    private static bool IsValid(MacroEvent evt, int version)
    {
        if (evt.T < 0 || evt.T > MaxTimestamp)
        {
            return false;
        }

        return evt.Kind switch
        {
            MacroEventKind.Move or MacroEventKind.Wheel => true,
            MacroEventKind.Down or MacroEventKind.Up => Enum.IsDefined(evt.Button),
            MacroEventKind.KeyDown or MacroEventKind.KeyUp =>
                evt.Data is >= 1 and <= 254 && evt.Scan is >= 0 and <= ushort.MaxValue,
            MacroEventKind.WaitForWindow => version >= 2 && evt.Wait is { IsValid: true },
            _ => false
        };
    }
}
