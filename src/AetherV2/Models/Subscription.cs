namespace AetherV2.Models;

public class Subscription
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..12];
    public string Name { get; set; } = "New Subscription";
    public string Url { get; set; } = string.Empty;
    public bool Enabled { get; set; } = true;
    public bool AutoUpdate { get; set; } = true;
    public DateTime LastUpdatedUtc { get; set; } = DateTime.MinValue;
    public string LastStatus { get; set; } = "Never updated";
    public int NodeCount { get; set; }

    /// <summary>
    /// Optional chain applied across the ENTIRE subscription.
    /// When set, every node from this subscription is routed through/after the selected chain template.
    /// </summary>
    public string? AppliedChainId { get; set; }

    /// <summary>
    /// If true, nodes in this subscription act as Entry (pre-hop) before the AppliedChainId.
    /// If false, AppliedChainId acts as Entry (relay) before each node in this subscription.
    /// </summary>
    public bool SubscriptionAsEntry { get; set; } = false;

    // Persistent cumulative local usage (never wiped by subscription updates)
    public long LocalUsedBytes { get; set; }

    // Server-reported quota parsed from "subscription-userinfo" HTTP header
    public long ServerUploadBytes { get; set; }
    public long ServerDownloadBytes { get; set; }
    public long ServerTotalBytes { get; set; }
    public long ServerExpireUnix { get; set; }

    public string UsedDisplay
    {
        get
        {
            var serverUsed = ServerUploadBytes + ServerDownloadBytes;
            if (ServerTotalBytes > 0)
            {
                var rem = Math.Max(0, ServerTotalBytes - serverUsed);
                return $"{Services.CoreManager.FormatBytes(serverUsed)} / {Services.CoreManager.FormatBytes(ServerTotalBytes)} (Rem: {Services.CoreManager.FormatBytes(rem)})";
            }
            if (serverUsed > 0)
            {
                return $"{Services.CoreManager.FormatBytes(serverUsed)} (Server)";
            }
            return LocalUsedBytes > 0 ? $"{Services.CoreManager.FormatBytes(LocalUsedBytes)} (Local)" : "0 B";
        }
    }

    public string LastUpdatedDisplay => LastUpdatedUtc == DateTime.MinValue
        ? "Never"
        : LastUpdatedUtc.ToLocalTime().ToString("MMM dd, HH:mm");
}
