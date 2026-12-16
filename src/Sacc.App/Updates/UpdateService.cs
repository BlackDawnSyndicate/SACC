using System.IO;
using System.Net.Http;
using Sacc.Core.Updates;

namespace Sacc.App.Updates;

/// <summary>
/// Talks to GitHub for the updater: reads the latest release and downloads its Windows zip. Requests carry only a
/// generic client name; nothing about the user or their machine is sent. The download goes to the user's Downloads
/// folder, never into the SACC install folder (S-009).
/// </summary>
public static class UpdateService
{
    private const string LatestUrl = "https://api.github.com/repos/BlackDawnSyndicate/SACC/releases/latest";
    private static readonly TimeSpan CheckTimeout = TimeSpan.FromSeconds(15);

    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        // No client-wide timeout: a 40 MB zip can take a while. The API check sets its own timeout instead.
        var client = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("SACC-update-check");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    /// <summary>Reads the latest published release from GitHub.</summary>
    /// <exception cref="HttpRequestException">GitHub could not be reached, or answered with an error.</exception>
    /// <exception cref="InvalidDataException">The answer had no usable version tag.</exception>
    public static async Task<ReleaseInfo> FetchLatestAsync(CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(CheckTimeout);
        using var response = await Http.GetAsync(LatestUrl, timeout.Token);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"GitHub answered {(int)response.StatusCode} {response.ReasonPhrase}.");

        await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
        return UpdateCheck.ParseLatest(stream)
               ?? throw new InvalidDataException("The latest release has no version tag.");
    }

    /// <summary>Downloads the release's Windows zip into the Downloads folder and returns its full path. Writes to a
    /// <c>.part</c> file first, so an interrupted download never looks complete.</summary>
    /// <param name="progress">Reports 0..1 when the server gives a length; not called otherwise.</param>
    /// <exception cref="InvalidOperationException">The release has no zip from the SACC repository.</exception>
    /// <exception cref="HttpRequestException">The download failed.</exception>
    /// <exception cref="IOException">The file could not be written.</exception>
    public static async Task<string> DownloadAsync(ReleaseInfo release, IProgress<double>? progress, CancellationToken ct)
    {
        if (release.AssetName is null || !UpdateCheck.IsTrustedDownload(release.AssetUrl))
            throw new InvalidOperationException("This release has no Windows download from the SACC repository.");

        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        Directory.CreateDirectory(dir);
        var dest = Path.Combine(dir, release.AssetName);
        var part = dest + ".part";

        try
        {
            using var response = await Http.GetAsync(release.AssetUrl!, HttpCompletionOption.ResponseHeadersRead, ct);
            response.EnsureSuccessStatusCode();
            var total = response.Content.Headers.ContentLength ?? -1;

            await using (var source = await response.Content.ReadAsStreamAsync(ct))
            await using (var target = File.Create(part))
            {
                var buffer = new byte[81920];
                long done = 0;
                int read;
                while ((read = await source.ReadAsync(buffer, ct)) > 0)
                {
                    await target.WriteAsync(buffer.AsMemory(0, read), ct);
                    done += read;
                    if (total > 0) progress?.Report((double)done / total);
                }
            }

            File.Move(part, dest, overwrite: true);
            return dest;
        }
        catch
        {
            TryDelete(part);
            throw;
        }
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (IOException) { /* a partial file left behind is harmless; the next download replaces it */ }
    }
}
