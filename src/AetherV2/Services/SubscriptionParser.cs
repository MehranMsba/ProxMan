using System.Text;
using System.Text.Json;
using System.Web;
using AetherV2.Models;

namespace AetherV2.Services;

public static class SubscriptionParser
{
    public static List<ProxyNode> ParseContent(string rawContent, string subscriptionId)
    {
        var results = new List<ProxyNode>();
        if (string.IsNullOrWhiteSpace(rawContent))
            return results;

        var content = rawContent.Trim();

        // Try Base64 decoding if it doesn't already look like proxy URIs
        if (!content.Contains("://"))
        {
            var decoded = TryDecodeBase64(content);
            if (!string.IsNullOrWhiteSpace(decoded) && decoded.Contains("://"))
                content = decoded;
        }

        var lines = content.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var line in lines)
        {
            var node = ParseUri(line, subscriptionId);
            if (node != null)
                results.Add(node);
        }

        return results;
    }

    public static ProxyNode? ParseUri(string uri, string subscriptionId)
    {
        if (string.IsNullOrWhiteSpace(uri)) return null;
        uri = uri.Trim();

        try
        {
            if (uri.StartsWith("vless://", StringComparison.OrdinalIgnoreCase))
                return ParseVless(uri, subscriptionId);
            if (uri.StartsWith("vmess://", StringComparison.OrdinalIgnoreCase))
                return ParseVmess(uri, subscriptionId);
            if (uri.StartsWith("trojan://", StringComparison.OrdinalIgnoreCase))
                return ParseTrojan(uri, subscriptionId);
            if (uri.StartsWith("ss://", StringComparison.OrdinalIgnoreCase))
                return ParseShadowsocks(uri, subscriptionId);
            if (uri.StartsWith("hysteria2://", StringComparison.OrdinalIgnoreCase) || uri.StartsWith("hy2://", StringComparison.OrdinalIgnoreCase))
                return ParseHysteria2(uri, subscriptionId);
            if (uri.StartsWith("tuic://", StringComparison.OrdinalIgnoreCase))
                return ParseTuic(uri, subscriptionId);
            if (uri.StartsWith("socks://", StringComparison.OrdinalIgnoreCase) || uri.StartsWith("socks5://", StringComparison.OrdinalIgnoreCase))
                return ParseSocksOrHttp(uri, subscriptionId, ProxyProtocol.Socks5);
            if (uri.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || uri.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                return ParseSocksOrHttp(uri, subscriptionId, ProxyProtocol.Http);
        }
        catch
        {
            return null;
        }

        return null;
    }

    private static ProxyNode? ParseVless(string raw, string subId)
    {
        var u = new Uri(raw);
        var q = HttpUtility.ParseQueryString(u.Query);
        var name = string.IsNullOrEmpty(u.Fragment) ? $"{u.Host}:{u.Port}" : Uri.UnescapeDataString(u.Fragment.TrimStart('#'));
        return new ProxyNode
        {
            SubscriptionId = subId,
            Protocol = ProxyProtocol.Vless,
            Name = name,
            Server = u.Host,
            Port = u.Port > 0 ? u.Port : 443,
            Uuid = Uri.UnescapeDataString(u.UserInfo),
            Network = q["type"] ?? "tcp",
            Security = q["security"] ?? "none",
            Sni = q["sni"],
            Fingerprint = q["fp"] ?? "chrome",
            PublicKey = q["pbk"],
            ShortId = q["sid"],
            Flow = q["flow"],
            Path = q["path"],
            Host = q["host"],
            ServiceName = q["serviceName"],
            Alpn = q["alpn"],
            AllowInsecure = q["allowInsecure"] == "1",
            RawUri = raw
        };
    }

    private static ProxyNode? ParseVmess(string raw, string subId)
    {
        var payload = raw["vmess://".Length..].Trim();
        var json = TryDecodeBase64(payload);
        if (string.IsNullOrWhiteSpace(json)) return null;

        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        string GetStr(string prop, string def = "") =>
            root.TryGetProperty(prop, out var el) ? (el.ValueKind == JsonValueKind.String ? el.GetString() ?? def : el.ToString()) : def;

        int GetInt(string prop, int def = 0)
        {
            if (!root.TryGetProperty(prop, out var el)) return def;
            if (el.ValueKind == JsonValueKind.Number && el.TryGetInt32(out var v)) return v;
            if (el.ValueKind == JsonValueKind.String && int.TryParse(el.GetString(), out var s)) return s;
            return def;
        }

        var server = GetStr("add");
        var port = GetInt("port", 443);
        var tls = GetStr("tls");

        return new ProxyNode
        {
            SubscriptionId = subId,
            Protocol = ProxyProtocol.Vmess,
            Name = string.IsNullOrWhiteSpace(GetStr("ps")) ? $"{server}:{port}" : GetStr("ps"),
            Server = server,
            Port = port,
            Uuid = GetStr("id"),
            AlterId = GetInt("aid", 0),
            Method = string.IsNullOrWhiteSpace(GetStr("scy")) ? "auto" : GetStr("scy"),
            Network = string.IsNullOrWhiteSpace(GetStr("net")) ? "tcp" : GetStr("net"),
            Security = string.IsNullOrWhiteSpace(tls) ? "none" : tls,
            Sni = GetStr("sni"),
            Host = GetStr("host"),
            Path = GetStr("path"),
            Fingerprint = GetStr("fp", "chrome"),
            Alpn = GetStr("alpn"),
            RawUri = raw
        };
    }

    private static ProxyNode? ParseTrojan(string raw, string subId)
    {
        var u = new Uri(raw);
        var q = HttpUtility.ParseQueryString(u.Query);
        var name = string.IsNullOrEmpty(u.Fragment) ? $"{u.Host}:{u.Port}" : Uri.UnescapeDataString(u.Fragment.TrimStart('#'));
        return new ProxyNode
        {
            SubscriptionId = subId,
            Protocol = ProxyProtocol.Trojan,
            Name = name,
            Server = u.Host,
            Port = u.Port > 0 ? u.Port : 443,
            Password = Uri.UnescapeDataString(u.UserInfo),
            Network = q["type"] ?? "tcp",
            Security = q["security"] ?? "tls",
            Sni = q["sni"] ?? q["peer"] ?? u.Host,
            Fingerprint = q["fp"] ?? "chrome",
            Path = q["path"],
            Host = q["host"],
            ServiceName = q["serviceName"],
            Alpn = q["alpn"],
            AllowInsecure = q["allowInsecure"] == "1",
            RawUri = raw
        };
    }

    private static ProxyNode? ParseShadowsocks(string raw, string subId)
    {
        var body = raw["ss://".Length..];
        string name = "Shadowsocks";
        var hashIdx = body.IndexOf('#');
        if (hashIdx >= 0)
        {
            name = Uri.UnescapeDataString(body[(hashIdx + 1)..]);
            body = body[..hashIdx];
        }

        var queryIdx = body.IndexOf('?');
        if (queryIdx >= 0) body = body[..queryIdx];

        string method = "aes-256-gcm", password = "", server = "";
        int port = 443;

        if (body.Contains('@'))
        {
            var parts = body.Split('@', 2);
            var creds = TryDecodeBase64(parts[0]) ?? parts[0];
            var credParts = creds.Split(':', 2);
            if (credParts.Length == 2)
            {
                method = credParts[0];
                password = credParts[1];
            }
            var hostPort = parts[1].TrimEnd('/').Split(':');
            if (hostPort.Length == 2)
            {
                server = hostPort[0];
                int.TryParse(hostPort[1], out port);
            }
        }
        else
        {
            var decoded = TryDecodeBase64(body);
            if (string.IsNullOrEmpty(decoded)) return null;
            var parts = decoded.Split('@', 2);
            if (parts.Length != 2) return null;
            var credParts = parts[0].Split(':', 2);
            if (credParts.Length == 2)
            {
                method = credParts[0];
                password = credParts[1];
            }
            var hostPort = parts[1].TrimEnd('/').Split(':');
            if (hostPort.Length == 2)
            {
                server = hostPort[0];
                int.TryParse(hostPort[1], out port);
            }
        }

        if (string.IsNullOrWhiteSpace(server) || port <= 0) return null;

        return new ProxyNode
        {
            SubscriptionId = subId,
            Protocol = ProxyProtocol.Shadowsocks,
            Name = string.IsNullOrWhiteSpace(name) ? $"{server}:{port}" : name,
            Server = server,
            Port = port,
            Method = method,
            Password = password,
            RawUri = raw
        };
    }

    private static ProxyNode? ParseHysteria2(string raw, string subId)
    {
        var normalized = raw.StartsWith("hy2://", StringComparison.OrdinalIgnoreCase)
            ? "hysteria2://" + raw["hy2://".Length..]
            : raw;
        var u = new Uri(normalized);
        var q = HttpUtility.ParseQueryString(u.Query);
        var name = string.IsNullOrEmpty(u.Fragment) ? $"{u.Host}:{u.Port}" : Uri.UnescapeDataString(u.Fragment.TrimStart('#'));
        return new ProxyNode
        {
            SubscriptionId = subId,
            Protocol = ProxyProtocol.Hysteria2,
            Name = name,
            Server = u.Host,
            Port = u.Port > 0 ? u.Port : 443,
            Password = Uri.UnescapeDataString(u.UserInfo),
            Security = "tls",
            Sni = q["sni"] ?? u.Host,
            Obfs = q["obfs"],
            ObfsPassword = q["obfs-password"],
            AllowInsecure = q["insecure"] == "1",
            RawUri = raw
        };
    }

    private static ProxyNode? ParseTuic(string raw, string subId)
    {
        var u = new Uri(raw);
        var q = HttpUtility.ParseQueryString(u.Query);
        var name = string.IsNullOrEmpty(u.Fragment) ? $"{u.Host}:{u.Port}" : Uri.UnescapeDataString(u.Fragment.TrimStart('#'));
        var userInfo = u.UserInfo.Split(':', 2);
        return new ProxyNode
        {
            SubscriptionId = subId,
            Protocol = ProxyProtocol.Tuic,
            Name = name,
            Server = u.Host,
            Port = u.Port > 0 ? u.Port : 443,
            Uuid = Uri.UnescapeDataString(userInfo[0]),
            Password = userInfo.Length > 1 ? Uri.UnescapeDataString(userInfo[1]) : "",
            Security = "tls",
            Sni = q["sni"] ?? u.Host,
            Alpn = q["alpn"] ?? "h3",
            AllowInsecure = q["allow_insecure"] == "1",
            RawUri = raw
        };
    }

    private static ProxyNode? ParseSocksOrHttp(string raw, string subId, ProxyProtocol protocol)
    {
        var u = new Uri(raw);
        var name = string.IsNullOrEmpty(u.Fragment) ? $"{u.Host}:{u.Port}" : Uri.UnescapeDataString(u.Fragment.TrimStart('#'));
        string? user = null, pass = null;
        if (!string.IsNullOrEmpty(u.UserInfo))
        {
            var decoded = TryDecodeBase64(u.UserInfo) ?? Uri.UnescapeDataString(u.UserInfo);
            var parts = decoded.Split(':', 2);
            user = parts[0];
            pass = parts.Length > 1 ? parts[1] : "";
        }
        return new ProxyNode
        {
            SubscriptionId = subId,
            Protocol = protocol,
            Name = name,
            Server = u.Host,
            Port = u.Port > 0 ? u.Port : 1080,
            Username = user,
            Password = pass,
            RawUri = raw
        };
    }

    private static string? TryDecodeBase64(string input)
    {
        try
        {
            var clean = input.Replace('-', '+').Replace('_', '/').Trim();
            while (clean.Length % 4 != 0)
                clean += "=";
            var bytes = Convert.FromBase64String(clean);
            return Encoding.UTF8.GetString(bytes);
        }
        catch
        {
            return null;
        }
    }
}
