using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http;
using System.Reflection.PortableExecutable;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using ClickFlow.UI;

namespace ClickFlow.Core;

internal sealed class StagedUpdate(string install, Guid id, string version, string hash)
{
    public string Install { get; } = install;
    public Guid Id { get; } = id;
    public string Version { get; } = version;
    public string Hash { get; } = hash;
    public string DirectoryPath => AppUpdate.StageDirectory(Install, Id);
    public string Candidate => Path.Combine(DirectoryPath, "candidate.exe");
    public string Helper => Path.Combine(DirectoryPath, "ClickFlow.Updater.exe");
    public string Backup => Path.Combine(DirectoryPath, "previous.exe");
}

internal static class AppUpdate
{
    internal const string ApplyArgument = "--apply-clickflow-update";
    internal const string ReadyArgument = "--clickflow-update-ready";
    internal const string RollbackArgument = "--clickflow-update-rollback";
    private const long MaxPackage = 160 * 1024 * 1024;
    private static readonly HttpClient DownloadClient = new() { Timeout = Timeout.InfiniteTimeSpan };

    public static bool CanUpdateInPlace =>
#if CLICKFLOW_PORTABLE_RELEASE
        Environment.ProcessPath is { } path &&
        RuntimeInformation.ProcessArchitecture == Architecture.X64 &&
        string.Equals(Path.GetFileName(path), "ClickFlow.exe", StringComparison.OrdinalIgnoreCase) &&
        string.Equals(Path.GetDirectoryName(path), Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory),
            StringComparison.OrdinalIgnoreCase);
#else
        false;
#endif

    public static async Task<StagedUpdate> PrepareAsync(
        UpdateAssets assets, IProgress<int> progress, CancellationToken token)
    {
        if (!CanUpdateInPlace || assets.Size is <= 0 or > MaxPackage)
        {
            throw new InvalidOperationException(L.T("当前安装无法原地更新。", "This installation cannot be updated in place."));
        }
        var install = Environment.ProcessPath!;
        var id = Guid.NewGuid();
        var stage = StageDirectory(install, id);
        Directory.CreateDirectory(stage);
        try
        {
            if (!SafeStage(install, stage))
            {
                throw new IOException("Unexpected ClickFlow update directory.");
            }
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromMinutes(6));
            var zip = Path.Combine(stage, "update.zip");
            var checksum = Path.Combine(stage, "update.sha256");
            await DownloadAsync(assets.Checksum, checksum, 2048, null, timeout.Token).ConfigureAwait(false);
            await DownloadAsync(assets.Package, zip, assets.Size, progress, timeout.Token).ConfigureAwait(false);
            if (new FileInfo(zip).Length != assets.Size)
            {
                throw new InvalidDataException(L.T("下载的程序包不完整。", "The downloaded package is incomplete."));
            }
            var expected = ReadChecksum(await File.ReadAllTextAsync(checksum, timeout.Token).ConfigureAwait(false),
                Path.GetFileName(assets.Package.AbsolutePath), assets.Digest);

            var candidate = Path.Combine(stage, "candidate.exe");
            var hash = await Task.Run(() => VerifyPackage(zip, expected, candidate, assets.Version, timeout.Token),
                timeout.Token).ConfigureAwait(false);
            File.Delete(zip);
            File.Delete(checksum);
            return new StagedUpdate(install, id, assets.Version, hash);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            Cleanup(install, id);
            throw new TimeoutException(L.T("下载更新超时，请重试。", "The update download timed out. Try again."));
        }
        catch
        {
            Cleanup(install, id);
            throw;
        }
    }

    private static async Task DownloadAsync(Uri source, string path, long limit, IProgress<int>? progress, CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, source);
        request.Headers.UserAgent.ParseAdd($"ClickFlow/{UpdateChecker.CurrentVersion}");
        using var response = await DownloadClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token)
            .ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var destination = response.RequestMessage?.RequestUri;
        if (destination is not { Scheme: "https", Host: "github.com" or "release-assets.githubusercontent.com" } ||
            response.Content.Headers.ContentLength > limit)
        {
            throw new InvalidDataException("Unexpected ClickFlow release download.");
        }
        await using var input = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        await using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 64 * 1024, true);
        var buffer = new byte[64 * 1024];
        var total = 0L;
        var shown = -1;
        int count;
        while ((count = await input.ReadAsync(buffer, token).ConfigureAwait(false)) != 0)
        {
            total += count;
            if (total > limit)
            {
                throw new InvalidDataException("The ClickFlow download exceeds its declared size.");
            }
            await output.WriteAsync(buffer.AsMemory(0, count), token).ConfigureAwait(false);
            var percent = (int)(total * 100 / limit);
            if (progress != null && percent != shown)
            {
                shown = percent;
                progress.Report(percent);
            }
        }
    }

    internal static string ReadChecksum(string text, string packageName, string? releaseDigest)
    {
        var fields = text.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (fields is not [var digest, var filename] || filename != packageName || !IsSha256(digest) ||
            (releaseDigest != null && !string.Equals(releaseDigest, $"sha256:{digest}", StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidDataException(L.T("发布包校验信息不一致。", "The release checksums do not agree."));
        }
        return digest;
    }

    internal static string VerifyPackage(string zip, string checksum, string candidate, string version, CancellationToken token)
    {
        if (!string.Equals(HashFile(zip), checksum, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException(L.T("程序包 SHA-256 校验失败。", "The package failed its SHA-256 check."));
        }
        using var archive = ZipFile.OpenRead(zip);
        var entries = archive.Entries.Where(entry => entry.FullName.Replace('\\', '/') == "ClickFlow/ClickFlow.exe").ToArray();
        if (entries is not [var executable] || executable.Length is <= 0 or > MaxPackage)
        {
            throw new InvalidDataException(L.T("发布包内没有唯一的 ClickFlow 程序。", "The release must contain exactly one ClickFlow executable."));
        }
        token.ThrowIfCancellationRequested();
        executable.ExtractToFile(candidate);
        token.ThrowIfCancellationRequested();
        VerifyExecutable(candidate, version);
        return HashFile(candidate);
    }

    private static void VerifyExecutable(string path, string version)
    {
        using (var file = File.OpenRead(path))
        using (var pe = new PEReader(file))
        {
            if (pe.PEHeaders.CoffHeader.Machine != Machine.Amd64 ||
                (pe.PEHeaders.CoffHeader.Characteristics & Characteristics.Dll) != 0 ||
                pe.PEHeaders.PEHeader?.Subsystem != Subsystem.WindowsGui)
            {
                throw new InvalidDataException(L.T("更新包缺少 Windows x64 程序。", "The update package lacks a Windows x64 executable."));
            }
        }
        var metadata = FileVersionInfo.GetVersionInfo(path);
        if (metadata.FileVersion != $"{version}.0" || metadata.ProductVersion?.Split('+')[0] != version ||
            metadata.ProductName != "轻录 ClickFlow")
        {
            throw new InvalidDataException(L.T("程序文件版本与发布版本不符。", "The executable version does not match the release."));
        }
    }

    public static void StartHelper(StagedUpdate update)
    {
        File.Copy(update.Install, update.Helper, overwrite: false);
        using var current = Process.GetCurrentProcess();
        using var helper = Launch(update.Helper, ApplyArgument, update.Id.ToString("N"),
            current.Id.ToString(), [current.StartTime.ToUniversalTime().Ticks.ToString(), update.Version, update.Hash], hidden: true);
    }

    public static void Apply(string[] args)
    {
        if (args is not [ApplyArgument, var token, var pidText, var startedText, var version, var hash] ||
            !Guid.TryParseExact(token, "N", out var id) || !int.TryParse(pidText, out var pid) ||
            !long.TryParse(startedText, out var started) || !IsSha256(hash) ||
            !Version.TryParse(version, out var parsed) || parsed.Build < 0 || parsed.Revision >= 0 ||
            Environment.ProcessPath is not { } path || Path.GetDirectoryName(path) is not { } stage ||
            Path.GetDirectoryName(stage) is not { } parent)
        {
            return;
        }

        var update = new StagedUpdate(Path.Combine(parent, "ClickFlow.exe"), id, version, hash);
        if (!string.Equals(path, update.Helper, StringComparison.OrdinalIgnoreCase) ||
            !SafeStage(update.Install, update.DirectoryPath))
        {
            return;
        }

        var replaced = false;
        Process? candidate = null;
        try
        {
            WaitForOldInstance(update.Install, pid, started);
            if (!string.Equals(HashFile(update.Candidate), update.Hash, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException("The staged ClickFlow executable changed.");
            }
            VerifyExecutable(update.Candidate, update.Version);
            var installedVersion = FileVersionInfo.GetVersionInfo(update.Install).ProductVersion?.Split('+')[0];
            if (!Version.TryParse(installedVersion, out var current) || parsed <= current ||
                !string.Equals(HashFile(path), HashFile(update.Install), StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("The installed ClickFlow executable no longer matches the update source.");
            }

            using var ready = new EventWaitHandle(false, EventResetMode.ManualReset, ReadyEvent(id), out var created);
            if (!created)
            {
                throw new InvalidOperationException("The update readiness event already exists.");
            }
            File.Replace(update.Candidate, update.Install, update.Backup);
            replaced = true;
            candidate = Launch(update.Install, ReadyArgument, token, Environment.ProcessId.ToString());
            var timer = Stopwatch.StartNew();
            while (!candidate.HasExited && timer.Elapsed < TimeSpan.FromSeconds(35))
            {
                if (ready.WaitOne(120) && !candidate.WaitForExit(550))
                {
                    return;
                }
            }
            throw new InvalidOperationException("The new ClickFlow executable did not finish startup.");
        }
        catch (Exception ex)
        {
            try
            {
                if (candidate is { HasExited: false })
                {
                    candidate.Kill();
                    if (!candidate.WaitForExit(3500))
                    {
                        throw new IOException("The new ClickFlow process could not be closed.");
                    }
                }
                if (replaced || File.Exists(update.Backup))
                {
                    if (File.Exists(update.Install))
                    {
                        if (!string.Equals(HashFile(update.Install), update.Hash, StringComparison.OrdinalIgnoreCase))
                        {
                            throw new IOException("Another operation changed ClickFlow during the update.");
                        }
                        File.Replace(update.Backup, update.Install, null);
                    }
                    else
                    {
                        File.Move(update.Backup, update.Install);
                    }
                    using var restored = Launch(update.Install, RollbackArgument, token, Environment.ProcessId.ToString());
                }
                else if (!HasRunningInstance(update.Install))
                {
                    using var original = Launch(update.Install, RollbackArgument, token, Environment.ProcessId.ToString());
                }
            }
            catch (Exception rollbackError)
            {
                MessageBox.Show($"{ex.Message}\n\n{rollbackError.Message}\n\n{update.Backup}", "ClickFlow",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
        finally
        {
            candidate?.Dispose();
        }
    }

    private static void WaitForOldInstance(string install, int pid, long started)
    {
        Process? process;
        try { process = Process.GetProcessById(pid); }
        catch (ArgumentException) { return; }
        using (process)
        {
            if (process.HasExited || process.StartTime.ToUniversalTime().Ticks != started)
            {
                return;
            }
            if (!string.Equals(process.MainModule?.FileName, install, StringComparison.OrdinalIgnoreCase) ||
                !process.WaitForExit(25_000))
            {
                throw new IOException("ClickFlow is still open.");
            }
        }
    }

    private static bool HasRunningInstance(string install)
    {
        var processes = Process.GetProcessesByName("ClickFlow");
        try
        {
            foreach (var process in processes)
            {
                try
                {
                    if (string.Equals(process.MainModule?.FileName, install, StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
                catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
                {
                    // The process may have already exited.
                }
            }
            return false;
        }
        finally
        {
            foreach (var process in processes)
            {
                process.Dispose();
            }
        }
    }

    public static void SignalReady(Guid id)
    {
        if (EventWaitHandle.TryOpenExisting(ReadyEvent(id), out var signal))
        {
            using (signal) signal.Set();
        }
    }

    public static void CleanupAfterHelper(Guid id, int pid)
    {
        _ = Task.Run(() =>
        {
            if (Environment.ProcessPath is not { } install)
            {
                return;
            }
            try
            {
                using var helper = Process.GetProcessById(pid);
                var path = Path.Combine(StageDirectory(install, id), "ClickFlow.Updater.exe");
                if (string.Equals(helper.MainModule?.FileName, path, StringComparison.OrdinalIgnoreCase) &&
                    !helper.WaitForExit(10_000))
                {
                    return;
                }
            }
            catch (ArgumentException)
            {
                // The updater has already exited.
            }
            catch (InvalidOperationException)
            {
                // The updater exited while its process details were being read.
            }
            catch (System.ComponentModel.Win32Exception)
            {
                // No safe cleanup while the updater's state is unknown.
                return;
            }
            Cleanup(install, id);
        });
    }

    public static void Cleanup(string install, Guid id)
    {
        var stage = StageDirectory(install, id);
        try
        {
            if (!SafeStage(install, stage))
            {
                return;
            }
            foreach (var file in new[] { "candidate.exe", "update.zip", "update.sha256", "previous.exe", "ClickFlow.Updater.exe" })
            {
                File.Delete(Path.Combine(stage, file));
            }
            Directory.Delete(stage);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A locked file can be retained without affecting the running program.
        }
    }

    private static bool SafeStage(string install, string stage) => Directory.Exists(stage) &&
        (File.GetAttributes(stage) & FileAttributes.ReparsePoint) == 0 &&
        (File.GetAttributes(Path.GetDirectoryName(install)!) & FileAttributes.ReparsePoint) == 0;

    internal static string StageDirectory(string install, Guid id) =>
        Path.Combine(Path.GetDirectoryName(install)!, $".clickflow-update-{id:N}");

    private static string ReadyEvent(Guid id) => $@"Local\ClickFlow.Update.{id:N}";

    internal static string HashFile(string path)
    {
        using var file = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(file));
    }

    private static bool IsSha256(string value) => value.Length == 64 && value.All(Uri.IsHexDigit);

    private static Process Launch(string exe, string flag, string token, string pid,
        string[]? extra = null, bool hidden = false)
    {
        var info = new ProcessStartInfo(exe)
        {
            WorkingDirectory = Path.GetDirectoryName(exe)!,
            UseShellExecute = false, CreateNoWindow = hidden,
            WindowStyle = hidden ? ProcessWindowStyle.Hidden : ProcessWindowStyle.Normal
        };
        info.ArgumentList.Add(flag);
        info.ArgumentList.Add(token);
        info.ArgumentList.Add(pid);
        foreach (var argument in extra ?? [])
        {
            info.ArgumentList.Add(argument);
        }
        return Process.Start(info) ?? throw new IOException("Could not start ClickFlow.");
    }
}
