using System.Diagnostics;
using System.Net.Http;
using System.Text.Json;

namespace ClickFlow.Core;

internal sealed record UpdateCheckResult(
    bool HasUpdate,
    string CurrentVersion,
    string LatestVersion,
    string ReleaseUrl,
    string? Error,
    UpdateAssets? Assets = null);

internal sealed record UpdateAssets(string Version, Uri Package, Uri Checksum, string? Digest, long Size);

internal static class UpdateChecker
{
    public const string ReleasePage = "https://github.com/yinyouxie/ClickFlow/releases";
    private const string LatestReleaseApi =
        "https://api.github.com/repos/yinyouxie/ClickFlow/releases/latest";

    private static readonly HttpClient Client = CreateClient();

    public static string CurrentVersion
    {
        get
        {
            var raw = Application.ProductVersion.Split('+')[0];
            if (Version.TryParse(raw, out var version))
            {
                return new Version(
                    version.Major,
                    version.Minor,
                    Math.Max(0, version.Build)).ToString();
            }

            return Normalize(raw);
        }
    }

    public static async Task<UpdateCheckResult> CheckAsync(CancellationToken token = default)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, LatestReleaseApi);
            request.Headers.UserAgent.ParseAdd("ClickFlow/" + CurrentVersion);
            request.Headers.Accept.ParseAdd("application/vnd.github+json");

            using var response = await Client.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                token);
            response.EnsureSuccessStatusCode();

            using var stream = await response.Content.ReadAsStreamAsync(token);
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: token);
            return ReadRelease(document.RootElement, CurrentVersion);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return new UpdateCheckResult(
                false,
                CurrentVersion,
                CurrentVersion,
                ReleasePage,
                ex.Message);
        }
    }

    internal static UpdateCheckResult ReadRelease(JsonElement release, string currentVersion)
    {
        var tag = release.GetProperty("tag_name").GetString() ?? "";
        var latest = Normalize(tag);
        if (!Version.TryParse(latest, out var latestVersion) || !Version.TryParse(currentVersion, out var current) ||
            tag != $"v{latestVersion}" || latestVersion.Build < 0 || latestVersion.Revision >= 0)
        {
            throw new InvalidDataException("Unexpected ClickFlow release tag.");
        }

        UpdateAssets? assets = null;
        var hasUpdate = latestVersion > current;
        if (hasUpdate && release.TryGetProperty("assets", out var list) && list.ValueKind == JsonValueKind.Array)
        {
            var fileName = $"ClickFlow-{tag}-win-x64.zip";
            var packageUrl = new Uri($"{ReleasePage}/download/{tag}/{fileName}");
            var checksumUrl = new Uri(packageUrl.AbsoluteUri + ".sha256");
            var package = default(JsonElement);
            var hasChecksum = false;
            foreach (var item in list.EnumerateArray())
            {
                if (item.GetProperty("browser_download_url").GetString() == packageUrl.AbsoluteUri)
                {
                    package = item;
                }
                hasChecksum |= item.GetProperty("browser_download_url").GetString() == checksumUrl.AbsoluteUri;
            }
            if (package.ValueKind == JsonValueKind.Object && hasChecksum)
            {
                var digest = package.TryGetProperty("digest", out var value) ? value.GetString() : null;
                assets = new UpdateAssets(latest, packageUrl, checksumUrl, digest, package.GetProperty("size").GetInt64());
            }
        }

        return new UpdateCheckResult(hasUpdate, currentVersion, latest, $"{ReleasePage}/tag/{tag}", null, assets);
    }

    public static void OpenReleasePage(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            url = ReleasePage;
        }

        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch
        {
            // Opening a browser is best effort.
        }
    }

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("ClickFlow");
        return client;
    }

    private static string Normalize(string value)
    {
        var text = (value ?? string.Empty).Trim();
        if (text.StartsWith('v') || text.StartsWith('V'))
        {
            text = text[1..];
        }

        var dash = text.IndexOf('-');
        if (dash > 0)
        {
            text = text[..dash];
        }

        return text;
    }

}
