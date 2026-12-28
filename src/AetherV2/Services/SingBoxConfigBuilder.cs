using System.Text.Json;
using AetherV2.Models;

namespace AetherV2.Services;

public static class SingBoxConfigBuilder
{
    private static readonly string[] CommonIranDomains =
    {
        ".ir",
        "aparat.com",
        "digikala.com",
        "divar.ir",
        "snapp.ir",
        "tapsi.ir",
        "shaparak.ir",
        "bmi.ir",
        "mellat.ir",
        "varzesh3.com",
        "filimo.com",
        "namava.ir",
        "telewebion.com",
        "rubika.ir",
        "bale.ai",
        "eitaa.com",
        "neshan.org",
        "balad.ir",
        "torob.com",
        "emalls.ir",
        "cafebazaar.ir",
        "myket.ir",
        "irancell.ir",
        "mci.ir",
        "rightel.ir",
        "shatel.ir",
        "asiatech.ir",
        "parsonline.com",
        "iran.ir"
    };

    public static int GetTorUpstreamPort(AppConfig cfg) =>
        cfg.Tor.SocksPort + 2 <= 65535 ? cfg.Tor.SocksPort + 2 : 9152;

    public static bool ChainHasTorAfterProxy(AppConfig cfg)
    {
        if (cfg.ActiveMode != RoutingMode.Chain || string.IsNullOrEmpty(cfg.ActiveChainId))
            return false;
        var chain = cfg.Chains.FirstOrDefault(c => c.Id == cfg.ActiveChainId);
        if (chain == null || chain.Hops.Count <= 1) return false;
        return chain.Hops.FindIndex(h => h.NodeId == ConfigStore.BuiltInTorNodeId) > 0;
    }

    public static string BuildJson(AppConfig cfg)
    {
        var outbounds = new List<Dictionary<string, object?>>();
        var extraInbounds = new List<Dictionary<string, object?>>();
        var extraRules = new List<Dictionary<string, object?>>();
        var defaultOutboundTag = ResolveActiveOutbound(cfg, outbounds, extraInbounds, extraRules);

        // Built-in utility outbounds (sing-box 1.12+/1.14+ schema — no legacy dns-out)
        outbounds.Add(new Dictionary<string, object?> { ["type"] = "direct", ["tag"] = "direct" });
        outbounds.Add(new Dictionary<string, object?> { ["type"] = "block", ["tag"] = "block" });

        // Inbounds: Mixed Port always active (sniffing moved to route.rules action in sing-box 1.11+)
        var inbounds = new List<Dictionary<string, object?>>
        {
            new()
            {
                ["type"] = "mixed",
                ["tag"] = "mixed-in",
                ["listen"] = cfg.AllowLan ? "0.0.0.0" : "127.0.0.1",
                ["listen_port"] = cfg.MixedPort
            }
        };

        // Optional TUN inbound:
        // - Global TUN when cfg.TunEnabled is true (works on single proxy OR proxy chains!)
        // - Selective App Capture TUN when cfg.TunEnabled is false, cfg.SelectiveAppCapture is true,
        //   AND the user has enabled PROXY/BLOCK app rules (captures apps like winamp.exe without routing all of Windows!)
        var hasSelectiveAppRules = !cfg.TunEnabled && cfg.SelectiveAppCapture &&
                                   cfg.AppRules.Any(r => r.Enabled && (r.Action == AppRuleAction.Proxy || r.Action == AppRuleAction.Block));

        if (cfg.TunEnabled || hasSelectiveAppRules)
        {
            inbounds.Add(new Dictionary<string, object?>
            {
                ["type"] = "tun",
                ["tag"] = "tun-in",
                ["interface_name"] = "ProxManTUN",
                ["address"] = new[] { "172.19.0.1/30" },
                ["mtu"] = 1492,
                ["auto_route"] = true,
                ["strict_route"] = false,
                ["stack"] = string.IsNullOrWhiteSpace(cfg.TunStack) ? "mixed" : cfg.TunStack,
                // Exclude loopback & private subnets at the OS routing level so
                // Tor (127.0.0.1:9150), tor-upstream (127.0.0.1:9152), Mixed Port,
                // Clash API, and local LAN NEVER loop back into ProxManTUN!
                ["route_exclude_address"] = new[]
                {
                    "127.0.0.0/8",
                    "10.0.0.0/8",
                    "172.16.0.0/12",
                    "192.168.0.0/16",
                    "169.254.0.0/16"
                }
            });
        }

        // Optional extra internal inbounds (e.g. local SOCKS5 upstream for Tor when Tor sits behind another hop)
        inbounds.AddRange(extraInbounds);

        // Route rules (modern sing-box 1.12+/1.14+ action syntax)
        // Loop protection FIRST: core & Tor processes must always bypass TUN
        var rules = new List<Dictionary<string, object?>>
        {
            new() { ["action"] = "sniff" },
            new() { ["protocol"] = "dns", ["action"] = "hijack-dns" }
        };
        rules.AddRange(extraRules);
        rules.Add(new Dictionary<string, object?>
        {
            ["process_name"] = new[] { "sing-box.exe", "tor.exe", "lyrebird.exe", "snowflake-client.exe", "conjure-client.exe" },
            ["outbound"] = "direct"
        });
        rules.Add(new Dictionary<string, object?> { ["ip_is_private"] = true, ["outbound"] = "direct" });

        // Auto-route Iran domains/hosts to direct BEFORE fallback chain/proxy
        // (ensures Iranian sites go DIRECT even when a multi-hop chain is active!)
        var iranDomains = App.IranDomains?.Domains is { Count: > 0 } liveList
            ? liveList.ToArray()
            : CommonIranDomains;

        if (cfg.IranDirectEnabled)
        {
            rules.Add(new Dictionary<string, object?>
            {
                ["domain_suffix"] = iranDomains,
                ["outbound"] = "direct"
            });
            rules.Add(new Dictionary<string, object?>
            {
                ["domain_keyword"] = new[] { ".ir" },
                ["outbound"] = "direct"
            });
        }

        // Per-App Routing rules (ProxyBridge-style!)
        foreach (var appRule in cfg.AppRules.Where(r => r.Enabled && !string.IsNullOrWhiteSpace(r.ProcessName)))
        {
            var outTag = appRule.Action switch
            {
                AppRuleAction.Proxy => defaultOutboundTag,
                AppRuleAction.Direct => "direct",
                AppRuleAction.Block => "block",
                _ => defaultOutboundTag
            };

            var ruleObj = new Dictionary<string, object?>
            {
                ["process_name"] = new[] { appRule.ProcessName.Trim() },
                ["outbound"] = outTag
            };
            rules.Add(ruleObj);
        }

        // In Selective App Capture mode, traffic coming from Mixed Port (e.g. browsers using System Proxy)
        // still uses the active proxy/chain while unmatched TUN apps stay DIRECT.
        if (hasSelectiveAppRules)
        {
            rules.Add(new Dictionary<string, object?>
            {
                ["inbound"] = new[] { "mixed-in" },
                ["outbound"] = defaultOutboundTag
            });
        }

        // Modern sing-box 1.12+/1.14+ DNS server config (typed servers)
        var remoteServer = BuildDnsServer("dns-remote", cfg.DnsRemote, "https://1.1.1.1/dns-query", defaultOutboundTag);
        var directServer = BuildDnsServer("dns-direct", cfg.DnsDirect, "223.5.5.5", null);
        var dnsServers = new List<Dictionary<string, object?>> { remoteServer, directServer };

        var dnsRules = new List<Dictionary<string, object?>>();
        if (cfg.IranDirectEnabled)
        {
            dnsRules.Add(new Dictionary<string, object?>
            {
                ["domain_suffix"] = iranDomains,
                ["server"] = "dns-direct"
            });
        }

        var root = new Dictionary<string, object?>
        {
            ["log"] = new Dictionary<string, object?>
            {
                ["level"] = "info",
                ["timestamp"] = true
            },
            ["dns"] = new Dictionary<string, object?>
            {
                ["servers"] = dnsServers,
                ["rules"] = dnsRules,
                ["final"] = "dns-remote"
            },
            ["inbounds"] = inbounds,
            ["outbounds"] = outbounds,
            ["route"] = new Dictionary<string, object?>
            {
                ["rules"] = rules,
                ["final"] = hasSelectiveAppRules ? "direct" : defaultOutboundTag,
                ["auto_detect_interface"] = true,
                ["default_domain_resolver"] = "dns-direct"
            },
            ["experimental"] = new Dictionary<string, object?>
            {
                ["clash_api"] = new Dictionary<string, object?>
                {
                    ["external_controller"] = $"127.0.0.1:{cfg.ClashApiPort}",
                    ["default_mode"] = "rule"
                }
            }
        };

        return JsonSerializer.Serialize(root, new JsonSerializerOptions { WriteIndented = true });
    }

    private static Dictionary<string, object?> BuildDnsServer(string tag, string? rawAddress, string fallback, string? detour)
    {
        var addr = string.IsNullOrWhiteSpace(rawAddress) ? fallback : rawAddress.Trim();
        var d = new Dictionary<string, object?> { ["tag"] = tag };

        if (Uri.TryCreate(addr, UriKind.Absolute, out var uri) &&
            (uri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase) ||
             uri.Scheme.Equals("tls", StringComparison.OrdinalIgnoreCase) ||
             uri.Scheme.Equals("quic", StringComparison.OrdinalIgnoreCase) ||
             uri.Scheme.Equals("h3", StringComparison.OrdinalIgnoreCase)))
        {
            d["type"] = uri.Scheme.ToLowerInvariant();
            d["server"] = uri.Host;
            if (uri.Port > 0 && !uri.IsDefaultPort) d["server_port"] = uri.Port;
            if (uri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(uri.AbsolutePath) && uri.AbsolutePath != "/")
                d["path"] = uri.AbsolutePath;
        }
        else if (addr.StartsWith("udp://", StringComparison.OrdinalIgnoreCase))
        {
            d["type"] = "udp";
            d["server"] = addr["udp://".Length..].TrimEnd('/');
        }
        else
        {
            d["type"] = "udp";
            d["server"] = addr;
        }

        if (!string.IsNullOrEmpty(detour))
            d["detour"] = detour;

        return d;
    }

    private static string ResolveActiveOutbound(
        AppConfig cfg,
        List<Dictionary<string, object?>> outbounds,
        List<Dictionary<string, object?>> extraInbounds,
        List<Dictionary<string, object?>> extraRules)
    {
        if (cfg.ActiveMode == RoutingMode.Chain && !string.IsNullOrEmpty(cfg.ActiveChainId))
        {
            var chain = cfg.Chains.FirstOrDefault(c => c.Id == cfg.ActiveChainId);
            if (chain != null && chain.Hops.Count > 0)
            {
                return BuildChainOutbounds(cfg, chain, outbounds, extraInbounds, extraRules);
            }
        }

        // Single node mode (check if node belongs to a subscription that has an AppliedChainId!)
        var node = cfg.Nodes.FirstOrDefault(n => n.Id == cfg.ActiveNodeId)
                   ?? cfg.Nodes.FirstOrDefault();

        if (node == null)
        {
            // Fallback to built-in Tor
            outbounds.Add(BuildTorOutbound(cfg.Tor, "proxy-main", null));
            return "proxy-main";
        }

        var parentSub = cfg.Subscriptions.FirstOrDefault(s => s.Id == node.SubscriptionId);
        if (parentSub != null && !string.IsNullOrEmpty(parentSub.AppliedChainId))
        {
            var subChain = cfg.Chains.FirstOrDefault(c => c.Id == parentSub.AppliedChainId);
            if (subChain != null && subChain.Hops.Count > 0)
            {
                return BuildSubscriptionWrappedChain(cfg, node, subChain, parentSub.SubscriptionAsEntry, outbounds);
            }
        }

        outbounds.Add(BuildNodeOutbound(node, cfg.Tor, "proxy-main", null));
        return "proxy-main";
    }

    private static string BuildChainOutbounds(
        AppConfig cfg,
        ProxyChain chain,
        List<Dictionary<string, object?>> outbounds,
        List<Dictionary<string, object?>> extraInbounds,
        List<Dictionary<string, object?>> extraRules)
    {
        var resolvedNodes = new List<ProxyNode>();
        foreach (var hop in chain.Hops)
        {
            var n = cfg.Nodes.FirstOrDefault(x => x.Id == hop.NodeId);
            if (n != null) resolvedNodes.Add(n);
        }

        if (resolvedNodes.Count == 0)
        {
            outbounds.Add(BuildTorOutbound(cfg.Tor, "proxy-main", null));
            return "proxy-main";
        }

        // Special support: when Tor sits AFTER one or more upstream proxy hops (torIdx > 0),
        // Tor cannot be dialed by a remote server via detour because it listens on 127.0.0.1.
        // Instead, we expose a local sing-box SOCKS5 inbound routed to the upstream hops,
        // and configure torrc with "Socks5Proxy 127.0.0.1:<port>"!
        var torIdx = resolvedNodes.FindIndex(n => n.IsBuiltInTor || n.Protocol == ProxyProtocol.Tor);
        if (torIdx > 0)
        {
            // Build upstream hops (0 .. torIdx - 1)
            string? upPrevTag = null;
            for (int i = 0; i < torIdx; i++)
            {
                var upTag = i == torIdx - 1 ? "tor-upstream-out" : $"chain-up-{i}";
                outbounds.Add(BuildNodeOutbound(resolvedNodes[i], cfg.Tor, upTag, upPrevTag));
                upPrevTag = upTag;
            }

            var torUpPort = GetTorUpstreamPort(cfg);
            extraInbounds.Add(new Dictionary<string, object?>
            {
                ["type"] = "socks",
                ["tag"] = "tor-upstream-in",
                ["listen"] = "127.0.0.1",
                ["listen_port"] = torUpPort
            });
            extraRules.Add(new Dictionary<string, object?>
            {
                ["inbound"] = new[] { "tor-upstream-in" },
                ["outbound"] = "tor-upstream-out"
            });

            // Build Tor outbound (no detour — Tor itself tunnels via Socks5Proxy 127.0.0.1:torUpPort!)
            // and any downstream hops AFTER Tor (torIdx + 1 .. end)
            string? prevTag = null;
            for (int i = torIdx; i < resolvedNodes.Count; i++)
            {
                var tag = i == resolvedNodes.Count - 1 ? "proxy-main" : $"chain-hop-{i}";
                outbounds.Add(BuildNodeOutbound(resolvedNodes[i], cfg.Tor, tag, prevTag));
                prevTag = tag;
            }

            return "proxy-main";
        }

        // Standard detour chain (including Tor as Hop 0 / Entry or no Tor at all)
        string? stdPrevTag = null;
        for (int i = 0; i < resolvedNodes.Count; i++)
        {
            var tag = i == resolvedNodes.Count - 1 ? "proxy-main" : $"chain-hop-{i}";
            outbounds.Add(BuildNodeOutbound(resolvedNodes[i], cfg.Tor, tag, stdPrevTag));
            stdPrevTag = tag;
        }

        return "proxy-main";
    }

    private static string BuildSubscriptionWrappedChain(
        AppConfig cfg,
        ProxyNode subNode,
        ProxyChain chain,
        bool subscriptionAsEntry,
        List<Dictionary<string, object?>> outbounds)
    {
        var ordered = new List<ProxyNode>();
        var chainNodes = chain.Hops
            .Select(h => cfg.Nodes.FirstOrDefault(x => x.Id == h.NodeId))
            .Where(x => x != null)
            .Cast<ProxyNode>()
            .ToList();

        if (subscriptionAsEntry)
        {
            ordered.Add(subNode);
            ordered.AddRange(chainNodes);
        }
        else
        {
            ordered.AddRange(chainNodes);
            ordered.Add(subNode);
        }

        string? prevTag = null;
        for (int i = 0; i < ordered.Count; i++)
        {
            var tag = i == ordered.Count - 1 ? "proxy-main" : $"subchain-hop-{i}";
            outbounds.Add(BuildNodeOutbound(ordered[i], cfg.Tor, tag, prevTag));
            prevTag = tag;
        }

        return "proxy-main";
    }

    private static Dictionary<string, object?> BuildTorOutbound(TorSettings tor, string tag, string? detour)
    {
        var d = new Dictionary<string, object?>
        {
            ["type"] = "socks",
            ["tag"] = tag,
            ["server"] = "127.0.0.1",
            ["server_port"] = tor.SocksPort,
            ["version"] = "5"
        };
        if (!string.IsNullOrEmpty(detour))
            d["detour"] = detour;
        return d;
    }

    private static Dictionary<string, object?> BuildNodeOutbound(ProxyNode node, TorSettings tor, string tag, string? detour)
    {
        if (node.IsBuiltInTor || node.Protocol == ProxyProtocol.Tor)
            return BuildTorOutbound(tor, tag, detour);

        var d = new Dictionary<string, object?> { ["tag"] = tag };
        if (!string.IsNullOrEmpty(detour))
            d["detour"] = detour;

        switch (node.Protocol)
        {
            case ProxyProtocol.Vless:
                d["type"] = "vless";
                d["server"] = node.Server;
                d["server_port"] = node.Port;
                d["uuid"] = node.Uuid ?? "";
                if (!string.IsNullOrEmpty(node.Flow)) d["flow"] = node.Flow;
                ApplyTlsAndTransport(d, node);
                break;

            case ProxyProtocol.Vmess:
                d["type"] = "vmess";
                d["server"] = node.Server;
                d["server_port"] = node.Port;
                d["uuid"] = node.Uuid ?? "";
                d["security"] = string.IsNullOrEmpty(node.Method) ? "auto" : node.Method;
                d["alter_id"] = node.AlterId ?? 0;
                ApplyTlsAndTransport(d, node);
                break;

            case ProxyProtocol.Trojan:
                d["type"] = "trojan";
                d["server"] = node.Server;
                d["server_port"] = node.Port;
                d["password"] = node.Password ?? "";
                ApplyTlsAndTransport(d, node);
                break;

            case ProxyProtocol.Shadowsocks:
                d["type"] = "shadowsocks";
                d["server"] = node.Server;
                d["server_port"] = node.Port;
                d["method"] = node.Method ?? "aes-256-gcm";
                d["password"] = node.Password ?? "";
                break;

            case ProxyProtocol.Hysteria2:
                d["type"] = "hysteria2";
                d["server"] = node.Server;
                d["server_port"] = node.Port;
                d["password"] = node.Password ?? "";
                if (!string.IsNullOrEmpty(node.Obfs))
                {
                    d["obfs"] = new Dictionary<string, object?>
                    {
                        ["type"] = node.Obfs,
                        ["password"] = node.ObfsPassword ?? ""
                    };
                }
                d["tls"] = new Dictionary<string, object?>
                {
                    ["enabled"] = true,
                    ["server_name"] = node.Sni ?? node.Server,
                    ["insecure"] = node.AllowInsecure
                };
                break;

            case ProxyProtocol.Tuic:
                d["type"] = "tuic";
                d["server"] = node.Server;
                d["server_port"] = node.Port;
                d["uuid"] = node.Uuid ?? "";
                d["password"] = node.Password ?? "";
                d["congestion_control"] = "bbr";
                d["tls"] = new Dictionary<string, object?>
                {
                    ["enabled"] = true,
                    ["server_name"] = node.Sni ?? node.Server,
                    ["insecure"] = node.AllowInsecure,
                    ["alpn"] = new[] { "h3" }
                };
                break;

            case ProxyProtocol.Socks5:
                d["type"] = "socks";
                d["server"] = node.Server;
                d["server_port"] = node.Port;
                d["version"] = "5";
                if (!string.IsNullOrEmpty(node.Username)) d["username"] = node.Username;
                if (!string.IsNullOrEmpty(node.Password)) d["password"] = node.Password;
                break;

            case ProxyProtocol.Http:
                d["type"] = "http";
                d["server"] = node.Server;
                d["server_port"] = node.Port;
                if (!string.IsNullOrEmpty(node.Username)) d["username"] = node.Username;
                if (!string.IsNullOrEmpty(node.Password)) d["password"] = node.Password;
                break;

            case ProxyProtocol.Ssh:
                d["type"] = "ssh";
                d["server"] = node.Server;
                d["server_port"] = node.Port > 0 ? node.Port : 22;
                d["user"] = string.IsNullOrEmpty(node.Username) ? "root" : node.Username;
                if (!string.IsNullOrEmpty(node.PrivateKeyPath))
                    d["private_key_path"] = node.PrivateKeyPath;
                else if (!string.IsNullOrEmpty(node.Password))
                    d["password"] = node.Password;
                break;
        }

        return d;
    }

    private static void ApplyTlsAndTransport(Dictionary<string, object?> d, ProxyNode node)
    {
        if (string.Equals(node.Security, "tls", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(node.Security, "reality", StringComparison.OrdinalIgnoreCase))
        {
            var tls = new Dictionary<string, object?>
            {
                ["enabled"] = true,
                ["server_name"] = string.IsNullOrEmpty(node.Sni) ? node.Server : node.Sni,
                ["insecure"] = node.AllowInsecure,
                ["utls"] = new Dictionary<string, object?>
                {
                    ["enabled"] = true,
                    ["fingerprint"] = string.IsNullOrEmpty(node.Fingerprint) ? "chrome" : node.Fingerprint
                }
            };

            if (string.Equals(node.Security, "reality", StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrEmpty(node.PublicKey))
            {
                tls["reality"] = new Dictionary<string, object?>
                {
                    ["enabled"] = true,
                    ["public_key"] = node.PublicKey,
                    ["short_id"] = node.ShortId ?? ""
                };
            }

            d["tls"] = tls;
        }

        var net = (node.Network ?? "tcp").ToLowerInvariant();
        if (net == "ws")
        {
            var ws = new Dictionary<string, object?>
            {
                ["type"] = "ws",
                ["path"] = string.IsNullOrEmpty(node.Path) ? "/" : node.Path
            };
            if (!string.IsNullOrEmpty(node.Host))
            {
                ws["headers"] = new Dictionary<string, object?> { ["Host"] = node.Host };
            }
            d["transport"] = ws;
        }
        else if (net == "grpc")
        {
            d["transport"] = new Dictionary<string, object?>
            {
                ["type"] = "grpc",
                ["service_name"] = node.ServiceName ?? ""
            };
        }
        else if (net == "h2" || net == "http")
        {
            d["transport"] = new Dictionary<string, object?>
            {
                ["type"] = "http",
                ["path"] = node.Path ?? "/"
            };
        }
    }
}
