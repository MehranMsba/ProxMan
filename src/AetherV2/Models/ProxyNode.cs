using System.Text.Json.Serialization;

namespace AetherV2.Models;

public enum ProxyProtocol
{
    Vless,
    Vmess,
    Trojan,
    Shadowsocks,
    Hysteria2,
    Tuic,
    Socks5,
    Http,
    Ssh,
    Tor
}

public class ProxyNode
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..12];
    public string SubscriptionId { get; set; } = string.Empty;
    public string Name { get; set; } = "Unnamed Node";
    public ProxyProtocol Protocol { get; set; } = ProxyProtocol.Vless;
    public string Server { get; set; } = string.Empty;
    public int Port { get; set; }
    public string RawUri { get; set; } = string.Empty;

    // Common transport / security properties
    public string? Uuid { get; set; }
    public string? Password { get; set; }
    public string? Username { get; set; }
    public string? Method { get; set; }
    public string? Network { get; set; } = "tcp"; // tcp, ws, grpc, h2
    public string? Security { get; set; } = "none"; // none, tls, reality
    public string? Sni { get; set; }
    public string? Fingerprint { get; set; } = "chrome";
    public string? PublicKey { get; set; }
    public string? ShortId { get; set; }
    public string? Flow { get; set; }
    public string? Path { get; set; }
    public string? Host { get; set; }
    public string? ServiceName { get; set; }
    public bool AllowInsecure { get; set; }
    public int? AlterId { get; set; }
    public string? Alpn { get; set; }
    public string? Obfs { get; set; }
    public string? ObfsPassword { get; set; }
    public string? PrivateKeyPath { get; set; }

    // Persistent cumulative data usage (never wiped by subscription updates)
    public long UsedUploadBytes { get; set; }
    public long UsedDownloadBytes { get; set; }

    [JsonIgnore]
    public string UsedDisplay
    {
        get
        {
            var total = UsedUploadBytes + UsedDownloadBytes;
            return total <= 0 ? "0 B" : Services.CoreManager.FormatBytes(total);
        }
    }

    // Runtime state (not persisted critically, updated by latency tester)
    public int LatencyMs { get; set; } = -1; // -1 = untested, -2 = timeout
    public bool IsHealthy { get; set; } = true;
    public bool IsBuiltInTor { get; set; }
    public DateTime LastTestedUtc { get; set; } = DateTime.MinValue;

    [JsonIgnore]
    public string DisplayProtocol => Protocol switch
    {
        ProxyProtocol.Vless => "VLESS",
        ProxyProtocol.Vmess => "VMess",
        ProxyProtocol.Trojan => "Trojan",
        ProxyProtocol.Shadowsocks => "SS",
        ProxyProtocol.Hysteria2 => "Hy2",
        ProxyProtocol.Tuic => "TUIC",
        ProxyProtocol.Socks5 => "SOCKS5",
        ProxyProtocol.Http => "HTTP",
        ProxyProtocol.Ssh => "SSH",
        ProxyProtocol.Tor => "TOR",
        _ => Protocol.ToString().ToUpperInvariant()
    };

    [JsonIgnore]
    public string EndpointDisplay => IsBuiltInTor ? "127.0.0.1 (Local Tor)" : $"{Server}:{Port}";

    [JsonIgnore]
    public string LatencyDisplay => LatencyMs switch
    {
        -1 => "--",
        -2 => "Timeout",
        _ => $"{LatencyMs} ms"
    };

    [JsonIgnore]
    public string FingerprintKey => $"{Protocol}|{Server}|{Port}|{Uuid ?? Password ?? Username}";
}
