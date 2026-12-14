using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using Sacc.App.Infrastructure;
using Sacc.App.Updates;
using Sacc.Core.Updates;

namespace Sacc.App;

/// <summary>
/// The updater's window side. At startup (when the setting is on) SACC asks GitHub for the latest release and stays quiet
/// unless a newer one exists; then it asks before downloading anything. Help → Check for updates runs the same check
/// on demand and always reports the answer.
/// </summary>
public partial class MainWindow
{
    private bool _updateCheckBusy;

    /// <summary>The running build's version, as the assembly reports it (e.g. 0.8.92.0).</summary>
    private static Version CurrentVersion => typeof(App).Assembly.GetName().Version ?? new Version(0, 0, 0, 0);

    private async void CheckForUpdates_Click(object sender, RoutedEventArgs e) => await RunUpdateCheckAsync(manual: true);

    /// <summary>Help → About: the version and the SHA-256 of the running SACC.exe, for comparing with the published hash.</summary>
    private void About_Click(object sender, RoutedEventArgs e)
    {
        var hash = BuildIdentity.ExeHash;
        MessageBox.Show(this,
            $"SACC {BuildIdentity.Version}\n\n" +
            $"Build hash (SHA-256 of SACC.exe):\n{(hash.Length == 0 ? "unavailable" : hash)}\n\n" +
            $"Compare it with the hash published for {BuildIdentity.Version} on the release page. " +
            "A match means this file is the published build; a mismatch means it was changed or is not an official build.",
            "About SACC", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    /// <summary>Startup: runs once the window is shown, so it never delays the window. Quiet unless there is an update.</summary>
    private async Task CheckForUpdatesAtStartupAsync()
    {
        if (!_vm.CheckForUpdates) return;
        await RunUpdateCheckAsync(manual: false);
    }

    private async Task RunUpdateCheckAsync(bool manual)
    {
        if (_updateCheckBusy) return;
        _updateCheckBusy = true;
        try
        {
            ReleaseInfo release;
            try
            {
                _vm.Status = "Checking GitHub for a newer SACC…";
                release = await UpdateService.FetchLatestAsync(CancellationToken.None);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or OperationCanceledException
                                           or InvalidDataException or JsonException)
            {
                FileLog.Write("WARN", $"Update check failed: {ex.Message}");
                _vm.Status = "Couldn't check for updates.";
                if (manual)
                    MessageBox.Show(this, $"SACC couldn't check GitHub for a newer release.\n\n{ex.Message}",
                        "Check for updates", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var state = UpdateCheck.Evaluate(CurrentVersion, release);
            FileLog.Write("INFO", $"Update check: latest release {release.Tag}, this build {Shown(CurrentVersion)}, {state}.");
            if (state != UpdateState.Available)
            {
                _vm.Status = state == UpdateState.AheadOfRelease
                    ? $"This build is newer than the latest release ({release.Tag})."
                    : "SACC is up to date.";
                if (manual)
                    MessageBox.Show(this, state == UpdateState.AheadOfRelease
                            ? $"This build ({Shown(CurrentVersion)}) is newer than the latest published release ({release.Tag})."
                            : $"SACC {Shown(CurrentVersion)} is the latest release.",
                        "Check for updates", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            _vm.Status = $"SACC {release.Tag} is available.";
            var ask = MessageBox.Show(this,
                $"SACC {release.Tag} is out, and you have {Shown(CurrentVersion)}.\n\n" +
                "Download the Windows zip now? It goes to your Downloads folder. Close SACC, extract the zip, and " +
                "copy its contents over your SACC folder. Your settings are kept separately and survive the update.\n\n" +
                $"Release notes: {release.PageUrl}",
                "Update available", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (ask != MessageBoxResult.Yes) return;

            await DownloadUpdateAsync(release);
        }
        finally
        {
            _updateCheckBusy = false;
        }
    }

    private async Task DownloadUpdateAsync(ReleaseInfo release)
    {
        if (release.AssetName is null || !UpdateCheck.IsTrustedDownload(release.AssetUrl))
        {
            MessageBox.Show(this, $"The {release.Tag} release has no Windows download to fetch automatically.\n\n{release.PageUrl}",
                "Update", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        try
        {
            var progress = new Progress<double>(p => _vm.Status = $"Downloading {release.AssetName}: {p:P0}");
            _vm.Status = $"Downloading {release.AssetName}…";
            var path = await UpdateService.DownloadAsync(release, progress, CancellationToken.None);
            _vm.Status = $"Downloaded {release.AssetName} to your Downloads folder.";
            System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{path}\"");
            MessageBox.Show(this, $"Downloaded to:\n{path}\n\nClose SACC, extract the zip, and copy its contents over your SACC folder.",
                "Update downloaded", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or OperationCanceledException or IOException
                                       or InvalidOperationException)
        {
            FileLog.Write("WARN", $"Update download failed: {ex.Message}");
            _vm.Status = "The update download failed.";
            MessageBox.Show(this, $"The download didn't finish.\n\n{ex.Message}", "Update download failed",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    /// <summary>Major.minor.build, the way release tags are written (the assembly's revision is always 0).</summary>
    private static string Shown(Version v) => $"{v.Major}.{v.Minor}.{v.Build}";
}
