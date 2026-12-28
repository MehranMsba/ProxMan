using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using AetherV2.Models;

namespace AetherV2.Services;

public class CoreManager
{
    private readonly ConfigStore _store;
    private readonly TorManager _torManager;
    private readonly HttpClient _clashHttp = new() { Timeout = TimeSpan.FromSeconds(2) };
    private Process? _coreProcess;
    private System.Threading.Timer? _speedTimer;
    private long _lastUpBytes;
    private long _lastDownBytes;
    private long _lastProxyBytes;
    private long _lastDirectBytes;
    private bool _isSimulated;
    private readonly HashSet<string> _notifiedConnectionIds = new();

    public bool IsConnected => (IsCoreProcessRunning || _isSimulated);
    public bool IsCoreProcessRunning => _coreProcess != null && !_coreProcess.HasExited;
    public bool IsConnecting { get; private set; }
    public bool IsVerifiedConnected { get; private set; }
    private CancellationTokenSource? _verifyCts;
    public long DownloadBytesPerSec { get; private set; }
    public long UploadBytesPerSec { get; private set; }
    public long TotalDownloadBytes { get; private set; }
    public long TotalUploadBytes { get; private set; }
    public long ProxyBytesPerSec { get; private set; }
    public long DirectBytesPerSec { get; private set; }
    public long ProxyTotalBytes { get; private set; }
    public long DirectTotalBytes { get; private set; }
    public int ActiveProxyConnections { get; private set; }
    public int ActiveDirectConnections { get; private set; }
    public string ActiveSummary { get; private set; } = "Disconnected";

    public event Action<bool, string>? ConnectionStateChanged;
    public event Action<long, long, long, long>? TrafficUpdated;
    public event Action<long, long, long, long, int, int>? SplitTrafficUpdated;

    public CoreManager(ConfigStore store, TorManager torManager)
    {
        _store = store;
        _torManager = torManager;
    }

    public string? ResolveSingBoxExecutable()
    {
        var custom = _store.Config.CustomSingBoxPath;
        if (!string.IsNullOrWhiteSpace(custom) && File.Exists(custom))
            return custom;

        var candidates = new[]
        {
            Path.Combine(_store.BinDirectory, "sing-box.exe"),
            Path.Combine(_store.BaseDirectory, "sing-box.exe")
        };

        foreach (var c in candidates)
            if (File.Exists(c)) return c;

        var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var dir in pathEnv.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var full = Path.Combine(dir.Trim(), "sing-box.exe");
            if (File.Exists(full)) return full;
        }

        return null;
    }

    public bool Connect()
    {
        Disconnect(quiet: true);

        var cfg = _store.Config;
        // Generate sing-box runtime config
        var json = SingBoxConfigBuilder.BuildJson(cfg);
        var cfgPath = Path.Combine(_store.DataDirectory, "runtime_singbox.json");
        File.WriteAllText(cfgPath, json);

        ActiveSummary = BuildActiveSummary(cfg);

        // If active node or chain uses built-in Tor, automatically wire Tor's Socks5Proxy upstream when Tor is behind another hop!
        if (RequiresTor(cfg))
        {
            int? desiredUpstream = SingBoxConfigBuilder.ChainHasTorAfterProxy(cfg)
                ? SingBoxConfigBuilder.GetTorUpstreamPort(cfg)
                : null;

            var upstreamChanged = _torManager.UpstreamSocksPort != desiredUpstream;
            _torManager.UpstreamSocksPort = desiredUpstream;

            if (desiredUpstream.HasValue)
            {
                LogBus.Success("TOR", $"Chain mode: Tor configured with Socks5Proxy 127.0.0.1:{desiredUpstream.Value} (proxy → Tor tunneling enabled).");
            }

            if (!_torManager.IsRunning)
            {
                LogBus.Info("CORE", "Active profile uses Tor Network — starting Tor manager...");
                _torManager.Start();
            }
            else if (upstreamChanged)
            {
                LogBus.Info("TOR", "Restarting Tor to apply updated Socks5Proxy chain setting...");
                _torManager.Restart();
            }
        }
        else
        {
            _torManager.UpstreamSocksPort = null;
        }

        var exe = ResolveSingBoxExecutable();
        if (exe == null)
        {
            _isSimulated = true;
            LogBus.Warn("CORE", $"sing-box.exe not found in ./bin/. Generated valid config at '{cfgPath}'. Running UI in preview mode — click 'Download Core' in Settings to activate live tunneling.");
            if (cfg.SystemProxyEnabled)
                SystemProxyHelper.Enable(cfg.MixedPort, cfg.IranDirectEnabled);

            StartTrafficMonitor();
            ConnectionStateChanged?.Invoke(true, ActiveSummary + " (Preview)");
            return true;
        }

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = exe,
                Arguments = $"run -c \"{cfgPath}\"",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                WorkingDirectory = Path.GetDirectoryName(exe) ?? _store.BinDirectory
            };

            _coreProcess = new Process { StartInfo = psi, EnableRaisingEvents = true };
            _coreProcess.OutputDataReceived += (_, e) =>
            {
                if (!string.IsNullOrWhiteSpace(e.Data)) LogBus.Debug("SINGBOX", StripAnsi(e.Data));
            };
            _coreProcess.ErrorDataReceived += (_, e) =>
            {
                if (!string.IsNullOrWhiteSpace(e.Data))
                {
                    var clean = StripAnsi(e.Data);
                    if (clean.Contains("ERROR", StringComparison.OrdinalIgnoreCase) || clean.Contains("FATAL", StringComparison.OrdinalIgnoreCase))
                        LogBus.Error("SINGBOX", clean);
                    else if (clean.Contains("WARN", StringComparison.OrdinalIgnoreCase))
                        LogBus.Warn("SINGBOX", clean);
                    else
                        LogBus.Info("SINGBOX", clean);
                }
            };
            _coreProcess.Exited += (_, _) =>
            {
                StopTrafficMonitor();
                LogBus.Info("CORE", "sing-box core exited.");
                ConnectionStateChanged?.Invoke(false, "Disconnected");
            };

            _coreProcess.Start();
            _coreProcess.BeginOutputReadLine();
            _coreProcess.BeginErrorReadLine();
            _isSimulated = false;

            if (cfg.SystemProxyEnabled && !cfg.TunEnabled)
                SystemProxyHelper.Enable(cfg.MixedPort, cfg.IranDirectEnabled);

            StartTrafficMonitor();
            IsConnecting = true;
            IsVerifiedConnected = false;
            LogBus.Info("CORE", $"Connecting: {ActiveSummary} · Mixed :{cfg.MixedPort} · TUN {(cfg.TunEnabled ? "ON" : "OFF")} · IR Direct {(cfg.IranDirectEnabled ? "ON" : "OFF")}");
            ConnectionStateChanged?.Invoke(false, $"Connecting: {ActiveSummary}");
            StartRealConnectivityVerification();
            return true;
        }
        catch (Exception ex)
        {
            LogBus.Error("CORE", $"Failed to start sing-box core: {ex.Message}");
            ConnectionStateChanged?.Invoke(false, "Error");
            return false;
        }
    }

    public void Disconnect(bool quiet = false)
    {
        _verifyCts?.Cancel();
        _verifyCts?.Dispose();
        _verifyCts = null;
        IsConnecting = false;
        IsVerifiedConnected = false;
        StopTrafficMonitor();
        _isSimulated = false;

        try
        {
            if (_coreProcess != null && !_coreProcess.HasExited)
            {
                _coreProcess.Kill(entireProcessTree: true);
                _coreProcess.WaitForExit(2000);
            }
        }
        catch { }
        finally
        {
            _coreProcess?.Dispose();
            _coreProcess = null;
        }

        if (!quiet)
        {
            SystemProxyHelper.Disable();
            ActiveSummary = "Disconnected";
            LogBus.Info("CORE", "Disconnected cleanly.");
            ConnectionStateChanged?.Invoke(false, "Disconnected");
        }
    }

    public void RestartIfConnected()
    {
        if (IsConnected)
        {
            LogBus.Info("CORE", "Reloading active tunnel configuration...");
            Connect();
        }
    }

    private void StartRealConnectivityVerification()
    {
        _verifyCts?.Cancel();
        _verifyCts = new CancellationTokenSource();
        var ct = _verifyCts.Token;
        var mixedPort = _store.Config.MixedPort;
        var needsTor = RequiresTor(_store.Config);

        Task.Run(async () =>
        {
            var handler = new HttpClientHandler
            {
                Proxy = new System.Net.WebProxy($"http://127.0.0.1:{mixedPort}"),
                UseProxy = true,
                ServerCertificateCustomValidationCallback = (_, _, _, _) => true
            };
            using var probe = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(5) };

            var maxAttempts = needsTor ? 24 : 8; // Tor bootstrap can take longer
            for (int attempt = 1; attempt <= maxAttempts && !ct.IsCancellationRequested; attempt++)
            {
                if (!IsCoreProcessRunning) break;

                if (needsTor && _torManager.BootstrapProgress < 100)
                {
                    ConnectionStateChanged?.Invoke(false, $"Connecting (Tor {_torManager.BootstrapProgress}%)");
                    await Task.Delay(1800, ct);
                    continue;
                }

                try
                {
                    using var resp = await probe.GetAsync("https://www.google.com/generate_204", ct);
                    if ((int)resp.StatusCode is >= 200 and < 400)
                    {
                        IsConnecting = false;
                        IsVerifiedConnected = true;
                        LogBus.Success("CORE", $"Tunnel verified & CONNECTED: {ActiveSummary}");
                        ConnectionStateChanged?.Invoke(true, ActiveSummary);
                        return;
                    }
                }
                catch { }

                if (!ct.IsCancellationRequested)
                {
                    ConnectionStateChanged?.Invoke(false, $"Connecting ({attempt}/{maxAttempts})");
                    await Task.Delay(1500, ct);
                }
            }

            if (!ct.IsCancellationRequested && IsCoreProcessRunning)
            {
                IsConnecting = false;
                IsVerifiedConnected = false;
                LogBus.Warn("CORE", $"Core is running, but connectivity check to google.com did not succeed yet ({ActiveSummary}).");
                ConnectionStateChanged?.Invoke(false, "No response (check node/logs)");
            }
        }, ct);
    }

    private void StartTrafficMonitor()
    {
        StopTrafficMonitor();
        _lastDownBytes = 0;
        _lastUpBytes = 0;
        _lastProxyBytes = 0;
        _lastDirectBytes = 0;

        _speedTimer = new System.Threading.Timer(async _ =>
        {
            if (IsCoreProcessRunning)
            {
                try
                {
                    var url = $"http://127.0.0.1:{_store.Config.ClashApiPort}/connections";
                    var json = await _clashHttp.GetStringAsync(url);
                    using var doc = JsonDocument.Parse(json);
                    var dl = doc.RootElement.TryGetProperty("downloadTotal", out var dlEl) ? dlEl.GetInt64() : 0;
                    var ul = doc.RootElement.TryGetProperty("uploadTotal", out var ulEl) ? ulEl.GetInt64() : 0;

                    DownloadBytesPerSec = Math.Max(0, dl - _lastDownBytes);
                    UploadBytesPerSec = Math.Max(0, ul - _lastUpBytes);
                    TotalDownloadBytes = dl;
                    TotalUploadBytes = ul;
                    _lastDownBytes = dl;
                    _lastUpBytes = ul;

                    // Accumulate persistent usage onto ALL active nodes (single node OR EVERY hop in the active Chain — including SOCKS5, SSH & Tor!)
                    if (DownloadBytesPerSec > 0 || UploadBytesPerSec > 0)
                    {
                        var targetNodes = GetActiveUsageTargetNodes(_store.Config);
                        var countedSubs = new HashSet<string>();
                        foreach (var node in targetNodes)
                        {
                            node.UsedDownloadBytes += DownloadBytesPerSec;
                            node.UsedUploadBytes += UploadBytesPerSec;
                            if (!string.IsNullOrEmpty(node.SubscriptionId) && countedSubs.Add(node.SubscriptionId))
                            {
                                var pSub = _store.Config.Subscriptions.FirstOrDefault(s => s.Id == node.SubscriptionId);
                                if (pSub != null)
                                    pSub.LocalUsedBytes += DownloadBytesPerSec + UploadBytesPerSec;
                            }
                        }
                    }

                    // Compute live PROXY vs DIRECT split from active connections AND fire per-rule Windows notifications
                    long proxySum = 0, directSum = 0;
                    int proxyCount = 0, directCount = 0;
                    var notifyRules = _store.Config.NotifyOnAppRuleMatch
                        ? _store.Config.AppRules.Where(r => r.Enabled && r.NotifyEnabled).ToList()
                        : new List<AppRule>();

                    if (doc.RootElement.TryGetProperty("connections", out var conns) && conns.ValueKind == JsonValueKind.Array)
                    {
                        var liveConnIds = new HashSet<string>();
                        foreach (var c in conns.EnumerateArray())
                        {
                            var connId = c.TryGetProperty("id", out var cid) ? cid.GetString() ?? "" : "";
                            if (!string.IsNullOrEmpty(connId)) liveConnIds.Add(connId);

                            var cd = c.TryGetProperty("download", out var cdl) ? cdl.GetInt64() : 0;
                            var cu = c.TryGetProperty("upload", out var cul) ? cul.GetInt64() : 0;
                            var isDirect = false;
                            if (c.TryGetProperty("chains", out var ch) && ch.ValueKind == JsonValueKind.Array)
                            {
                                foreach (var item in ch.EnumerateArray())
                                {
                                    if (string.Equals(item.GetString(), "direct", StringComparison.OrdinalIgnoreCase))
                                    {
                                        isDirect = true;
                                        break;
                                    }
                                }
                            }

                            // Notify ONLY once per new connection ID (never repeat already-open connections every second!)
                            // plus NotificationService enforces the strict 3-second global cooldown if 10 connections open at once!
                            var isNewConn = !string.IsNullOrEmpty(connId) && _notifiedConnectionIds.Add(connId);
                            if (isNewConn && notifyRules.Count > 0 && c.TryGetProperty("metadata", out var meta))
                            {
                                var procPath = meta.TryGetProperty("processPath", out var pp) ? pp.GetString() ?? "" : "";
                                var procName = System.IO.Path.GetFileName(procPath);
                                if (!string.IsNullOrEmpty(procName))
                                {
                                    var matched = notifyRules.FirstOrDefault(r => string.Equals(r.ProcessName, procName, StringComparison.OrdinalIgnoreCase));
                                    if (matched != null)
                                    {
                                        var host = meta.TryGetProperty("host", out var mh) && !string.IsNullOrEmpty(mh.GetString())
                                            ? mh.GetString()
                                            : (meta.TryGetProperty("destinationIP", out var mip) ? mip.GetString() : "network");
                                        App.Notifications.NotifyAppRule(
                                            $"ProxMan · {matched.ActionDisplay}",
                                            $"{procName} → {host}",
                                            isBlock: matched.Action == AppRuleAction.Block,
                                            ruleNotifyEnabled: matched.NotifyEnabled);
                                    }
                                }
                            }

                            if (isDirect)
                            {
                                directSum += cd + cu;
                                directCount++;
                            }
                            else
                            {
                                proxySum += cd + cu;
                                proxyCount++;
                            }
                        }

                        // Prune closed connections so set never grows unbounded
                        _notifiedConnectionIds.IntersectWith(liveConnIds);
                    }

                    ProxyBytesPerSec = Math.Max(0, proxySum - _lastProxyBytes);
                    DirectBytesPerSec = Math.Max(0, directSum - _lastDirectBytes);
                    _lastProxyBytes = proxySum;
                    _lastDirectBytes = directSum;
                    ProxyTotalBytes = proxySum;
                    DirectTotalBytes = directSum;
                    ActiveProxyConnections = proxyCount;
                    ActiveDirectConnections = directCount;
                }
                catch
                {
                    DownloadBytesPerSec = 0;
                    UploadBytesPerSec = 0;
                    ProxyBytesPerSec = 0;
                    DirectBytesPerSec = 0;
                }
            }
            else if (_isSimulated)
            {
                DownloadBytesPerSec = 0;
                UploadBytesPerSec = 0;
                ProxyBytesPerSec = 0;
                DirectBytesPerSec = 0;
            }

            TrafficUpdated?.Invoke(DownloadBytesPerSec, UploadBytesPerSec, TotalDownloadBytes, TotalUploadBytes);
            SplitTrafficUpdated?.Invoke(ProxyBytesPerSec, DirectBytesPerSec, ProxyTotalBytes, DirectTotalBytes, ActiveProxyConnections, ActiveDirectConnections);
        }, null, 500, 1000);
    }

    private void StopTrafficMonitor()
    {
        _speedTimer?.Dispose();
        _speedTimer = null;
        DownloadBytesPerSec = 0;
        UploadBytesPerSec = 0;
    }

    private static List<ProxyNode> GetActiveUsageTargetNodes(AppConfig cfg)
    {
        var list = new List<ProxyNode>();
        if (cfg.ActiveMode == RoutingMode.Chain && !string.IsNullOrEmpty(cfg.ActiveChainId))
        {
            var chain = cfg.Chains.FirstOrDefault(c => c.Id == cfg.ActiveChainId);
            if (chain != null)
            {
                foreach (var hop in chain.Hops)
                {
                    var n = cfg.Nodes.FirstOrDefault(x => x.Id == hop.NodeId);
                    if (n != null && !list.Contains(n)) list.Add(n);
                }
            }
        }
        else
        {
            var single = cfg.Nodes.FirstOrDefault(n => n.Id == cfg.ActiveNodeId);
            if (single != null) list.Add(single);
        }
        return list;
    }

    private static bool RequiresTor(AppConfig cfg)
    {
        if (cfg.ActiveMode == RoutingMode.Chain && !string.IsNullOrEmpty(cfg.ActiveChainId))
        {
            var chain = cfg.Chains.FirstOrDefault(c => c.Id == cfg.ActiveChainId);
            if (chain != null && chain.Hops.Any(h => h.NodeId == ConfigStore.BuiltInTorNodeId))
                return true;
        }
        return cfg.ActiveNodeId == ConfigStore.BuiltInTorNodeId;
    }

    private static string BuildActiveSummary(AppConfig cfg)
    {
        if (cfg.ActiveMode == RoutingMode.Chain && !string.IsNullOrEmpty(cfg.ActiveChainId))
        {
            var chain = cfg.Chains.FirstOrDefault(c => c.Id == cfg.ActiveChainId);
            if (chain != null) return $"Chain: {chain.Name}";
        }

        var node = cfg.Nodes.FirstOrDefault(n => n.Id == cfg.ActiveNodeId);
        return node != null ? $"{node.Name} ({node.DisplayProtocol})" : "No Node Selected";
    }

    private static string StripAnsi(string input) =>
        System.Text.RegularExpressions.Regex.Replace(input, @"\x1B\[[0-9;]*[mK]", "");

    public static string FormatSpeed(long bytesPerSec)
    {
        if (bytesPerSec < 1024) return $"{bytesPerSec} B/s";
        if (bytesPerSec < 1024 * 1024) return $"{bytesPerSec / 1024.0:F1} KB/s";
        return $"{bytesPerSec / (1024.0 * 1024.0):F2} MB/s";
    }

    public static string FormatBytes(long bytes)
    {
        if (bytes < 1024) return $"{bytes} B";
        if (bytes < 1024 * 1024) return $"{bytes / 1024.0:F1} KB";
        if (bytes < 1024 * 1024 * 1024) return $"{bytes / (1024.0 * 1024.0):F1} MB";
        return $"{bytes / (1024.0 * 1024.0 * 1024.0):F2} GB";
    }
}
