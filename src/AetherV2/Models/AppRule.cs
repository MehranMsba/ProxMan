namespace AetherV2.Models;

public enum AppRuleAction
{
    Proxy,
    Direct,
    Block
}

public class AppRule
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..12];
    public string ProcessName { get; set; } = string.Empty; // e.g., chrome.exe
    public string? FullPath { get; set; }
    public AppRuleAction Action { get; set; } = AppRuleAction.Proxy;
    public bool Enabled { get; set; } = true;
    public bool NotifyEnabled { get; set; } = false;
    public string Note { get; set; } = string.Empty;
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;

    public string ActionDisplay => Action switch
    {
        AppRuleAction.Proxy => "PROXY",
        AppRuleAction.Direct => "DIRECT",
        AppRuleAction.Block => "BLOCK",
        _ => Action.ToString().ToUpperInvariant()
    };
}

public class ActiveProcessConnection
{
    public int ProcessId { get; set; }
    public string ProcessName { get; set; } = string.Empty;
    public string FullPath { get; set; } = string.Empty;
    public string RemoteEndpoint { get; set; } = string.Empty;
    public string Protocol { get; set; } = "TCP";
    public string State { get; set; } = string.Empty;
    public int ConnectionCount { get; set; }
    public string EffectiveRule { get; set; } = "DEFAULT";
}
