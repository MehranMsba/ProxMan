using System.Text.Json.Serialization;

namespace AetherV2.Models;

public class ChainHop
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..10];
    public string NodeId { get; set; } = string.Empty;
    public string FallbackSubscriptionId { get; set; } = string.Empty;
    public string LastKnownName { get; set; } = string.Empty;
    public string LastKnownFingerprint { get; set; } = string.Empty;
    public bool AutoReplaced { get; set; }
    public string? AutoReplaceNote { get; set; }

    // Visual graph coordinates on the Chain Builder canvas
    public double CanvasX { get; set; }
    public double CanvasY { get; set; }
}

public class ProxyChain
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..12];
    public string Name { get; set; } = "New Chain";
    public string Description { get; set; } = string.Empty;
    public bool AutoHealEnabled { get; set; } = true;
    public List<ChainHop> Hops { get; set; } = new();

    /// <summary>
    /// Optional: bind this chain to wrap an entire subscription automatically.
    /// </summary>
    public string? TargetSubscriptionId { get; set; }

    [JsonIgnore]
    public string Summary => Hops.Count == 0
        ? "Empty chain"
        : $"{Hops.Count} hop{(Hops.Count > 1 ? "s" : "")} · " + string.Join(" → ", Hops.Select(h => string.IsNullOrWhiteSpace(h.LastKnownName) ? h.NodeId : h.LastKnownName));
}
