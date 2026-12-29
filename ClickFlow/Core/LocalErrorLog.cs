using System.Text;

namespace ClickFlow.Core;

internal static class LocalErrorLog
{
    internal const int MaxBytes = 1024 * 1024;
    private static readonly object Sync = new();

    public static bool TryWrite(Exception error)
    {
        try
        {
            lock (Sync)
            {
                var dir = LocalMemory.DataDirectory;
                Directory.CreateDirectory(dir);
                var path = Path.Combine(dir, "error.log");
                var detail = error.ToString();
                if (detail.Length > 16_384) detail = detail[..16_384] + "…";
                var line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {detail}\r\n\r\n";
                if (File.Exists(path) && new FileInfo(path).Length + Encoding.UTF8.GetByteCount(line) > MaxBytes)
                    File.Move(path, Path.Combine(dir, "error.previous.log"), overwrite: true);

                File.AppendAllText(path, line);
                return true;
            }
        }
        catch
        {
            // Never obscure the original exception if the profile is unavailable.
            return false;
        }
    }
}
