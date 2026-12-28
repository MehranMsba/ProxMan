using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AetherV2.Services;

public class CoreUpdateStatus
{
    public string SingBoxInstalled { get; set; } = "Not installed";
    public string SingBoxLatest { get; set; } = "Unknown";
    public bool SingBoxUpdateAvailable { get; set; }
    public string TorInstalled { get; set; } = "Not installed";
    public string TorLatest { get; set; } = "Unknown";
    public string? TorDownloadUrl { get; set; }
    public bool TorUpdateAvailable { get; set; }
    public DateTime LastCheckedUtc { get; set; } = DateTime.MinValue;
}

public class CoreDownloader
{
    private readonly ConfigStore _store;
    public CoreUpdateStatus Status { get; } = new();
    public event Action? StatusUpdated;

    public CoreDownloader(ConfigStore store)
    {
        _store = store;
    }

    private HttpClient CreateClient(int timeoutSeconds = 180)
    {
        var handler = new HttpClientHandler
        {
            AllowAutoRedirect = true,
            AutomaticDecompression = System.Net.DecompressionMethods.All
        };

        if (_store.Config.UpdateViaProxy && App.Core != null && App.Core.IsCoreProcessRunning)
        {
            handler.Proxy = new System.Net.WebProxy($"http://127.0.0.1:{_store.Config.MixedPort}");
            handler.UseProxy = true;
        }
        else
        {
            handler.UseProxy = false;
        }

        var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(timeoutSeconds) };
        client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "ProxMan/2.3");
        return client;
    }

    public string GetInstalledSingBoxVersion()
    {
        var exe = App.Core?.ResolveSingBoxExecutable();
        if (string.IsNullOrEmpty(exe) || !File.Exists(exe)) return "Not installed";
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = exe,
                Arguments = "version",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            using var p = Process.Start(psi);
            if (p == null) return "Installed";
            var output = p.StandardOutput.ReadToEnd();
            p.WaitForExit(3000);
            var m = Regex.Match(output, @"version\s+([0-9]+\.[0-9]+\.[0-9]+[^\s]*)", RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value : "Installed";
        }
        catch
        {
            return "Installed";
        }
    }

    public string GetInstalledTorVersion()
    {
        var exe = App.Tor?.ResolveTorExecutable();
        if (string.IsNullOrEmpty(exe) || !File.Exists(exe)) return "Not installed";
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = exe,
                Arguments = "--version",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            using var p = Process.Start(psi);
            if (p == null) return "Installed";
            var output = p.StandardOutput.ReadToEnd();
            p.WaitForExit(3000);
            var m = Regex.Match(output, @"version\s+([0-9]+\.[0-9]+\.[0-9]+(?:\.[0-9]+)?)", RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value : "Installed";
        }
        catch
        {
            return "Installed";
        }
    }

    public async Task<CoreUpdateStatus> CheckForUpdatesAsync()
    {
        var mode = (_store.Config.UpdateViaProxy && App.Core != null && App.Core.IsCoreProcessRunning) ? "via Proxy" : "Direct";
        LogBus.Info("UPDATE", $"Checking sing-box & Tor versions ({mode})...");

        Status.SingBoxInstalled = GetInstalledSingBoxVersion();
        Status.TorInstalled = GetInstalledTorVersion();

        using var http = CreateClient(timeoutSeconds: 20);

        // 1. Check latest sing-box release
        try
        {
            var json = await http.GetStringAsync("https://api.github.com/repos/SagerNet/sing-box/releases/latest");
            using var doc = JsonDocument.Parse(json);
            var tag = doc.RootElement.GetProperty("tag_name").GetString() ?? "";
            var latest = tag.TrimStart('v', 'V');
            Status.SingBoxLatest = latest;
            Status.SingBoxUpdateAvailable = Status.SingBoxInstalled == "Not installed" ||
                                            (!string.IsNullOrEmpty(latest) && !string.Equals(Status.SingBoxInstalled, latest, StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception ex)
        {
            Status.SingBoxLatest = "Check failed";
            LogBus.Warn("UPDATE", $"sing-box update check failed: {ex.Message}");
        }

        // 2. Check latest Tor Expert Bundle release dynamically from Tor Project directory index
        try
        {
            var indexHtml = await http.GetStringAsync("https://dist.torproject.org/torbrowser/");
            var versions = Regex.Matches(indexHtml, @"href=""(\d+\.\d+(?:\.\d+)?)/""")
                .Select(m => m.Groups[1].Value)
                .Distinct()
                .OrderByDescending(v => Version.TryParse(v.Count(c => c == '.') == 1 ? v + ".0" : v, out var pv) ? pv : new Version(0, 0))
                .ToList();

            var latestBundle = versions.FirstOrDefault() ?? "14.0.7";
            Status.TorLatest = $"Bundle {latestBundle}";
            Status.TorDownloadUrl = $"https://dist.torproject.org/torbrowser/{latestBundle}/tor-expert-bundle-windows-x86_64-{latestBundle}.tar.gz";

            var markerFile = Path.Combine(_store.BinDirectory, "tor", ".bundle_version");
            var installedBundle = File.Exists(markerFile) ? File.ReadAllText(markerFile).Trim() : "";
            Status.TorUpdateAvailable = Status.TorInstalled == "Not installed" ||
                                        (!string.IsNullOrEmpty(installedBundle) && !string.Equals(installedBundle, latestBundle, StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception ex)
        {
            Status.TorLatest = "Check failed";
            LogBus.Warn("UPDATE", $"Tor update check failed: {ex.Message}");
        }

        Status.LastCheckedUtc = DateTime.UtcNow;
        if (Status.SingBoxUpdateAvailable && Status.SingBoxLatest != "Check failed")
            LogBus.Warn("UPDATE", $"sing-box update available: {Status.SingBoxInstalled} → {Status.SingBoxLatest}");
        else if (Status.SingBoxLatest != "Check failed")
            LogBus.Success("UPDATE", $"sing-box is up to date ({Status.SingBoxInstalled}).");

        if (Status.TorUpdateAvailable && Status.TorLatest != "Check failed")
            LogBus.Warn("UPDATE", $"Tor Expert Bundle update available: {Status.TorLatest}");

        StatusUpdated?.Invoke();
        return Status;
    }

    public async Task<(bool Ok, string Message)> DownloadSingBoxAsync(Action<string>? onStatus = null)
    {
        try
        {
            var wasConnected = App.Core?.IsCoreProcessRunning == true;
            using var http = CreateClient(timeoutSeconds: 180);

            onStatus?.Invoke("Checking latest sing-box release...");
            var apiJson = await http.GetStringAsync("https://api.github.com/repos/SagerNet/sing-box/releases/latest");
            using var doc = JsonDocument.Parse(apiJson);

            string? downloadUrl = null;
            string? assetName = null;
            foreach (var asset in doc.RootElement.GetProperty("assets").EnumerateArray())
            {
                var name = asset.GetProperty("name").GetString() ?? "";
                if (name.Contains("windows-amd64", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                {
                    downloadUrl = asset.GetProperty("browser_download_url").GetString();
                    assetName = name;
                    break;
                }
            }

            if (string.IsNullOrEmpty(downloadUrl))
                return (false, "Could not locate windows-amd64 release asset.");

            onStatus?.Invoke($"Downloading {assetName}...");
            var zipPath = Path.Combine(_store.BinDirectory, "sing-box-latest.zip");
            var bytes = await http.GetByteArrayAsync(downloadUrl);
            await File.WriteAllBytesAsync(zipPath, bytes);

            onStatus?.Invoke("Stopping sing-box & installing update...");
            if (wasConnected) App.Core?.Disconnect(quiet: true);
            await Task.Delay(500);

            var extractDir = Path.Combine(_store.BinDirectory, "_tmp_singbox");
            if (Directory.Exists(extractDir)) Directory.Delete(extractDir, true);
            ZipFile.ExtractToDirectory(zipPath, extractDir);

            var exePath = Directory.GetFiles(extractDir, "sing-box.exe", SearchOption.AllDirectories).FirstOrDefault();
            if (exePath == null)
                return (false, "sing-box.exe not found inside archive.");

            var destPath = Path.Combine(_store.BinDirectory, "sing-box.exe");
            File.Copy(exePath, destPath, overwrite: true);

            Directory.Delete(extractDir, true);
            File.Delete(zipPath);

            Status.SingBoxInstalled = GetInstalledSingBoxVersion();
            Status.SingBoxUpdateAvailable = false;
            StatusUpdated?.Invoke();

            if (wasConnected) App.Core?.Connect();

            LogBus.Success("DOWNLOAD", $"sing-box updated to {Status.SingBoxInstalled}");
            onStatus?.Invoke($"Installed v{Status.SingBoxInstalled}!");
            return (true, $"Updated to v{Status.SingBoxInstalled}");
        }
        catch (Exception ex)
        {
            LogBus.Error("DOWNLOAD", $"sing-box update failed: {ex.Message}");
            return (false, ex.Message);
        }
    }

    public async Task<(bool Ok, string Message)> DownloadTorBundleAsync(Action<string>? onStatus = null)
    {
        try
        {
            var wasRunning = App.Tor?.IsRunning == true;
            using var http = CreateClient(timeoutSeconds: 240);

            if (string.IsNullOrEmpty(Status.TorDownloadUrl))
                await CheckForUpdatesAsync();

            var url = Status.TorDownloadUrl ?? "https://archive.torproject.org/tor-package-archive/torbrowser/14.0.7/tor-expert-bundle-windows-x86_64-14.0.7.tar.gz";
            onStatus?.Invoke("Downloading Tor Expert Bundle...");
            LogBus.Info("DOWNLOAD", $"Downloading Tor Expert Bundle from {url}...");
            var archivePath = Path.Combine(_store.BinDirectory, "tor-expert-bundle.tar.gz");

            var bytes = await http.GetByteArrayAsync(url);
            await File.WriteAllBytesAsync(archivePath, bytes);

            onStatus?.Invoke("Stopping Tor & extracting bundle...");
            if (wasRunning) App.Tor?.Stop();
            await Task.Delay(600);

            var torDir = Path.Combine(_store.BinDirectory, "tor");
            Directory.CreateDirectory(torDir);

            var psi = new ProcessStartInfo
            {
                FileName = "tar",
                Arguments = $"-xzf \"{archivePath}\" -C \"{torDir}\"",
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var proc = Process.Start(psi);
            if (proc != null) await proc.WaitForExitAsync();

            if (File.Exists(archivePath)) File.Delete(archivePath);

            var foundTor = Directory.GetFiles(torDir, "tor.exe", SearchOption.AllDirectories).FirstOrDefault();
            if (foundTor != null)
            {
                var bundleVer = Regex.Match(url, @"(\d+\.\d+(?:\.\d+)?)").Groups[1].Value;
                if (!string.IsNullOrEmpty(bundleVer))
                    File.WriteAllText(Path.Combine(torDir, ".bundle_version"), bundleVer);

                Status.TorInstalled = GetInstalledTorVersion();
                Status.TorUpdateAvailable = false;
                StatusUpdated?.Invoke();

                if (wasRunning) App.Tor?.Start();

                LogBus.Success("DOWNLOAD", $"Tor Expert Bundle updated (tor {Status.TorInstalled}).");
                onStatus?.Invoke($"Tor {Status.TorInstalled} installed!");
                return (true, $"Installed tor {Status.TorInstalled}");
            }

            return (false, "Archive extracted, but tor.exe was not found.");
        }
        catch (Exception ex)
        {
            LogBus.Error("DOWNLOAD", $"Tor update failed: {ex.Message}");
            return (false, ex.Message);
        }
    }
}
