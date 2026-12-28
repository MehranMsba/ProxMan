using System.Diagnostics;
using System.Net.Sockets;
using AetherV2.Models;

namespace AetherV2.Services;

public static class LatencyTester
{
    public static async Task<int> TestTcpPingAsync(ProxyNode node, int timeoutMs = 2500, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(node.Server) || node.Port <= 0)
        {
            node.LatencyMs = -2;
            node.IsHealthy = false;
            return -2;
        }

        var sw = Stopwatch.StartNew();
        try
        {
            using var client = new TcpClient();
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(timeoutMs);

            await client.ConnectAsync(node.Server, node.Port, cts.Token);
            sw.Stop();
            var ms = Math.Max(1, (int)sw.ElapsedMilliseconds);
            node.LatencyMs = ms;
            node.IsHealthy = true;
            node.LastTestedUtc = DateTime.UtcNow;
            return ms;
        }
        catch
        {
            node.LatencyMs = -2;
            node.IsHealthy = false;
            node.LastTestedUtc = DateTime.UtcNow;
            return -2;
        }
    }

    public static async Task TestManyAsync(IEnumerable<ProxyNode> nodes, int maxConcurrency = 12, int timeoutMs = 2500, Action? onProgress = null)
    {
        using var sem = new SemaphoreSlim(maxConcurrency);
        var tasks = nodes.Select(async node =>
        {
            await sem.WaitAsync();
            try
            {
                await TestTcpPingAsync(node, timeoutMs);
                onProgress?.Invoke();
            }
            finally
            {
                sem.Release();
            }
        });

        await Task.WhenAll(tasks);
    }

    public static ProxyNode? PickFastestHealthy(IEnumerable<ProxyNode> candidates, HashSet<string>? excludeIds = null)
    {
        return candidates
            .Where(n => !n.IsBuiltInTor && (excludeIds == null || !excludeIds.Contains(n.Id)))
            .OrderBy(n => n.LatencyMs > 0 ? 0 : (n.LatencyMs == -1 ? 1 : 2))
            .ThenBy(n => n.LatencyMs > 0 ? n.LatencyMs : int.MaxValue)
            .FirstOrDefault();
    }
}
