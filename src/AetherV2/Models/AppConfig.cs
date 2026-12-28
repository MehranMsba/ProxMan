namespace AetherV2.Models;

public enum RoutingMode
{
    SingleNode,
    Chain
}

public class AppConfig
{
    public int MixedPort { get; set; } = 10808;
    public int ClashApiPort { get; set; } = 19090;
    public bool AllowLan { get; set; } = false;
    public bool SystemProxyEnabled { get; set; } = true;
    public bool TunEnabled { get; set; } = false;
    public string TunStack { get; set; } = "mixed"; // system, gvisor, mixed
    public bool IranDirectEnabled { get; set; } = true;
    public string IranListSourceKey { get; set; } = "bootmortis"; // bootmortis, chocolate4u, v2fly, merged
    public bool UpdateViaProxy { get; set; } = false;
    public bool SelectiveAppCapture { get; set; } = false;
    public bool NotifyOnAppRuleMatch { get; set; } = false;
    public bool BlockAds { get; set; } = false;
    public string DnsRemote { get; set; } = "https://1.1.1.1/dns-query";
    public string DnsDirect { get; set; } = "223.5.5.5";

    // Auto-update subscriptions
    public bool AutoUpdateSubscriptions { get; set; } = true;
    public int SubscriptionUpdateIntervalHours { get; set; } = 5;

    // Active selection
    public RoutingMode ActiveMode { get; set; } = RoutingMode.SingleNode;
    public string? ActiveNodeId { get; set; } = "tor-builtin";
    public string? ActiveChainId { get; set; }
    public bool StartMinimized { get; set; } = false;
    public bool AutoConnectOnStartup { get; set; } = false;
    public bool MinimizeToTray { get; set; } = true;
    public string CustomSingBoxPath { get; set; } = string.Empty;

    // Collections
    public List<Subscription> Subscriptions { get; set; } = new();
    public List<ProxyNode> Nodes { get; set; } = new();
    public List<ProxyChain> Chains { get; set; } = new();
    public List<AppRule> AppRules { get; set; } = new();
    public TorSettings Tor { get; set; } = new();
}
