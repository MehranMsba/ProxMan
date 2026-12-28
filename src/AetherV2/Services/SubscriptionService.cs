using System.Net.Http;
using AetherV2.Models;

namespace AetherV2.Services;

public class SubscriptionService
{
    private readonly ConfigStore _store;
    private readonly HttpClient _http;
    private System.Threading.Timer? _autoTimer;
    public event Action? SubscriptionsChanged;

    public SubscriptionService(ConfigStore store)
    {
        _store = store;
        var handler = new HttpClientHandler
        {
            AllowAutoRedirect = true,
            AutomaticDecompression = System.Net.DecompressionMethods.All,
            ServerCertificateCustomValidationCallback = (_, _, _, _) => true
        };
        _http = new HttpClient(handler)
        {
            Timeout = TimeSpan.FromSeconds(25)
        };
        // Clean v2rayN User-Agent ensures Base64 URI list instead of raw JSON array from panels like rain.fail
        _http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "v2rayN/6.5");
    }

    public void RestartAutoUpdateTimer()
    {
        _autoTimer?.Dispose();
        if (!_store.Config.AutoUpdateSubscriptions)
        {
            LogBus.Info("SUB", "Automatic subscription updates disabled.");
            return;
        }

        var hours = Math.Max(1, _store.Config.SubscriptionUpdateIntervalHours);
        var interval = TimeSpan.FromHours(hours);
        _autoTimer = new System.Threading.Timer(async _ =>
        {
            try
            {
                LogBus.Info("SUB", $"Scheduled auto-update triggered (every {hours}h).");
                await UpdateAllAsync();
            }
            catch (Exception ex)
            {
                LogBus.Error("SUB", $"Auto-update error: {ex.Message}");
            }
        }, null, interval, interval);

        LogBus.Info("SUB", $"Auto-update scheduler armed: every {hours} hour(s).");
    }

    public async Task UpdateAllAsync()
    {
        var enabledSubs = _store.Config.Subscriptions.Where(s => s.Enabled && s.AutoUpdate).ToList();
        if (enabledSubs.Count == 0)
            return;

        foreach (var sub in enabledSubs)
        {
            await UpdateSubscriptionAsync(sub);
        }
    }

    private HttpClient CreateClient()
    {
        var handler = new HttpClientHandler
        {
            AllowAutoRedirect = true,
            AutomaticDecompression = System.Net.DecompressionMethods.All,
            ServerCertificateCustomValidationCallback = (_, _, _, _) => true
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

        var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(25) };
        client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "v2rayN/6.5");
        return client;
    }

    public async Task<(bool Ok, string Message)> UpdateSubscriptionAsync(Subscription sub)
    {
        if (string.IsNullOrWhiteSpace(sub.Url))
            return (false, "Subscription URL is empty.");

        var modeText = (_store.Config.UpdateViaProxy && App.Core.IsCoreProcessRunning) ? "via Proxy" : "Direct";
        LogBus.Info("SUB", $"Updating subscription '{sub.Name}' ({modeText})...");
        try
        {
            using var client = CreateClient();
            using var resp = await client.GetAsync(sub.Url.Trim());
            resp.EnsureSuccessStatusCode();
            var raw = await resp.Content.ReadAsStringAsync();

            // Parse optional "subscription-userinfo" header (upload=...; download=...; total=...; expire=...)
            if (resp.Headers.TryGetValues("subscription-userinfo", out var uiValues))
            {
                ParseSubscriptionUserInfo(sub, string.Join(";", uiValues));
            }

            var parsedNodes = SubscriptionParser.ParseContent(raw, sub.Id);
            if (parsedNodes.Count == 0)
            {
                sub.LastStatus = "Failed: no valid nodes found";
                _store.Save();
                LogBus.Warn("SUB", $"Subscription '{sub.Name}' returned 0 valid nodes.");
                SubscriptionsChanged?.Invoke();
                return (false, sub.LastStatus);
            }

            // Snapshot old nodes for chain resilience AND persistent data usage preservation!
            var oldNodes = _store.Config.Nodes.Where(n => n.SubscriptionId == sub.Id).ToList();
            var oldIdToFingerprint = oldNodes.ToDictionary(n => n.Id, n => n.FingerprintKey);
            var oldIdToName = oldNodes.ToDictionary(n => n.Id, n => n.Name);
            var usageByFp = oldNodes
                .GroupBy(n => n.FingerprintKey)
                .ToDictionary(g => g.Key, g => (Up: g.Sum(x => x.UsedUploadBytes), Down: g.Sum(x => x.UsedDownloadBytes)));

            // Carry over cumulative per-node data usage so updates NEVER wipe usage counters
            foreach (var n in parsedNodes)
            {
                if (usageByFp.TryGetValue(n.FingerprintKey, out var u))
                {
                    n.UsedUploadBytes = u.Up;
                    n.UsedDownloadBytes = u.Down;
                }
            }

            // Replace nodes belonging to this subscription
            _store.Config.Nodes.RemoveAll(n => n.SubscriptionId == sub.Id && !n.IsBuiltInTor);
            _store.Config.Nodes.AddRange(parsedNodes);

            sub.NodeCount = parsedNodes.Count;
            sub.LastUpdatedUtc = DateTime.UtcNow;
            sub.LastStatus = $"OK · {parsedNodes.Count} nodes";

            // Save immediately so UI updates cleanly even if latency probing takes a moment
            _store.Save();
            SubscriptionsChanged?.Invoke();

            // Probe latency (capped concurrency) so chain auto-heal chooses fastest healthy node
            LogBus.Info("SUB", $"Probing latency for '{sub.Name}' ({parsedNodes.Count} nodes)...");
            try
            {
                var probeList = parsedNodes.Take(40).ToList(); // Cap probe batch for instant responsiveness
                await LatencyTester.TestManyAsync(probeList, maxConcurrency: 10, timeoutMs: 1800);
            }
            catch { }

            var healedCount = HealAffectedChains(sub, parsedNodes, oldIdToFingerprint, oldIdToName);

            if (!string.IsNullOrEmpty(_store.Config.ActiveNodeId) &&
                oldIdToFingerprint.ContainsKey(_store.Config.ActiveNodeId) &&
                !_store.Config.Nodes.Any(n => n.Id == _store.Config.ActiveNodeId))
            {
                var replacement = LatencyTester.PickFastestHealthy(parsedNodes);
                if (replacement != null)
                {
                    _store.Config.ActiveNodeId = replacement.Id;
                    LogBus.Success("SUB", $"Active node auto-switched to fastest replacement: {replacement.Name} ({replacement.LatencyDisplay})");
                }
            }

            _store.Save();
            SubscriptionsChanged?.Invoke();

            var summary = healedCount > 0
                ? $"Updated {parsedNodes.Count} nodes · Auto-healed {healedCount} chain hop(s)"
                : $"Updated {parsedNodes.Count} nodes";
            LogBus.Success("SUB", $"'{sub.Name}': {summary}");
            return (true, summary);
        }
        catch (Exception ex)
        {
            sub.LastStatus = $"Error: {ex.Message}";
            _store.Save();
            LogBus.Error("SUB", $"Failed to update '{sub.Name}': {ex.Message}");
            SubscriptionsChanged?.Invoke();
            return (false, sub.LastStatus);
        }
    }

    private int HealAffectedChains(
        Subscription sub,
        List<ProxyNode> newNodes,
        Dictionary<string, string> oldIdToFingerprint,
        Dictionary<string, string> oldIdToName)
    {
        var healed = 0;

        foreach (var chain in _store.Config.Chains.ToList())
        {
            var usedNodeIds = new HashSet<string>(chain.Hops.Select(h => h.NodeId));

            foreach (var hop in chain.Hops.ToList())
            {
                if (hop.NodeId == ConfigStore.BuiltInTorNodeId)
                    continue;

                var stillExists = _store.Config.Nodes.FirstOrDefault(n => n.Id == hop.NodeId);
                if (stillExists != null)
                    continue;

                var belongedToSub = hop.FallbackSubscriptionId == sub.Id || oldIdToFingerprint.ContainsKey(hop.NodeId);
                if (!belongedToSub)
                    continue;

                var targetFp = !string.IsNullOrEmpty(hop.LastKnownFingerprint)
                    ? hop.LastKnownFingerprint
                    : (oldIdToFingerprint.TryGetValue(hop.NodeId, out var fp) ? fp : string.Empty);

                var exactMatch = !string.IsNullOrEmpty(targetFp)
                    ? newNodes.FirstOrDefault(n => n.FingerprintKey == targetFp)
                    : null;

                if (exactMatch != null)
                {
                    hop.NodeId = exactMatch.Id;
                    hop.FallbackSubscriptionId = sub.Id;
                    hop.LastKnownName = exactMatch.Name;
                    hop.LastKnownFingerprint = exactMatch.FingerprintKey;
                    hop.AutoReplaced = false;
                    hop.AutoReplaceNote = null;
                    usedNodeIds.Add(exactMatch.Id);
                    LogBus.Info("CHAIN-HEAL", $"Chain '{chain.Name}': preserved hop '{exactMatch.Name}' after ID refresh.");
                    continue;
                }

                var targetName = !string.IsNullOrEmpty(hop.LastKnownName)
                    ? hop.LastKnownName
                    : (oldIdToName.TryGetValue(hop.NodeId, out var nm) ? nm : string.Empty);

                var nameMatch = !string.IsNullOrEmpty(targetName)
                    ? newNodes.FirstOrDefault(n => string.Equals(n.Name, targetName, StringComparison.OrdinalIgnoreCase))
                    : null;

                if (nameMatch != null)
                {
                    hop.NodeId = nameMatch.Id;
                    hop.FallbackSubscriptionId = sub.Id;
                    hop.LastKnownName = nameMatch.Name;
                    hop.LastKnownFingerprint = nameMatch.FingerprintKey;
                    hop.AutoReplaced = false;
                    hop.AutoReplaceNote = null;
                    usedNodeIds.Add(nameMatch.Id);
                    LogBus.Info("CHAIN-HEAL", $"Chain '{chain.Name}': matched updated hop by name '{nameMatch.Name}'.");
                    continue;
                }

                if (!chain.AutoHealEnabled)
                {
                    LogBus.Warn("CHAIN-HEAL", $"Chain '{chain.Name}': hop '{targetName}' missing and Auto-Heal is disabled.");
                    continue;
                }

                var fastest = LatencyTester.PickFastestHealthy(newNodes, usedNodeIds)
                              ?? LatencyTester.PickFastestHealthy(newNodes);

                if (fastest != null)
                {
                    var oldName = string.IsNullOrWhiteSpace(targetName) ? hop.NodeId : targetName;
                    hop.NodeId = fastest.Id;
                    hop.FallbackSubscriptionId = sub.Id;
                    hop.LastKnownName = fastest.Name;
                    hop.LastKnownFingerprint = fastest.FingerprintKey;
                    hop.AutoReplaced = true;
                    hop.AutoReplaceNote = $"Auto-replaced '{oldName}' ({DateTime.Now:HH:mm}) · {fastest.LatencyDisplay}";
                    usedNodeIds.Add(fastest.Id);
                    healed++;
                    LogBus.Success("CHAIN-HEAL",
                        $"Chain '{chain.Name}': '{oldName}' removed in update → auto-substituted fastest node '{fastest.Name}' ({fastest.LatencyDisplay}).");
                }
            }
        }

        return healed;
    }

    private static void ParseSubscriptionUserInfo(Subscription sub, string header)
    {
        try
        {
            foreach (var part in header.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var kv = part.Split('=', 2);
                if (kv.Length != 2 || !long.TryParse(kv[1].Trim(), out var val)) continue;
                switch (kv[0].Trim().ToLowerInvariant())
                {
                    case "upload": sub.ServerUploadBytes = Math.Max(0, val); break;
                    case "download": sub.ServerDownloadBytes = Math.Max(0, val); break;
                    case "total": sub.ServerTotalBytes = Math.Max(0, val); break;
                    case "expire": sub.ServerExpireUnix = Math.Max(0, val); break;
                }
            }
        }
        catch { }
    }

    public void Stop()
    {
        _autoTimer?.Dispose();
    }
}
