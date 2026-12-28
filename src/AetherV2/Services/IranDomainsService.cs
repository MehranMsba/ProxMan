using System.IO;
using System.Net.Http;
using System.Text.Json;

namespace AetherV2.Services;

/// <summary>
/// Maintains an up-to-date list of Iranian domains and hosts fetched from top-starred,
/// actively maintained GitHub repositories, with user-selectable source and local cache.
/// IMPORTANT: sing-box domain_suffix matching requires bare domains (e.g. "downloadha.com",
/// NOT ".downloadha.com") so both the apex domain AND all subdomains match!
/// </summary>
public class IranDomainsService
{
    public static readonly (string Key, string Label, string Url)[] Sources =
    {
        ("bootmortis", "bootmortis/iran-hosted-domains (~57k hosted IR domains)", "https://github.com/bootmortis/iran-hosted-domains/releases/latest/download/clash_rules_other.txt"),
        ("chocolate4u", "Chocolate4U/Iran-v2ray-rules (direct & IR community)", "https://raw.githubusercontent.com/Chocolate4U/Iran-v2ray-rules/main/geosite/ir.txt"),
        ("v2fly", "v2fly/domain-list-community (official category-ir)", "https://raw.githubusercontent.com/v2fly/domain-list-community/master/data/category-ir"),
        ("merged", "Merged (bootmortis + v2fly combined)", "")
    };

    private static readonly string[] FallbackDomains =
    {
        "ir", "downloadha.com", "soft98.ir", "aparat.com", "digikala.com", "divar.ir", "snapp.ir", "tapsi.ir",
        "shaparak.ir", "bmi.ir", "mellat.ir", "varzesh3.com", "filimo.com",
        "namava.ir", "telewebion.com", "rubika.ir", "bale.ai", "eitaa.com",
        "neshan.org", "balad.ir", "torob.com", "emalls.ir", "cafebazaar.ir",
        "myket.ir", "irancell.ir", "mci.ir", "rightel.ir", "shatel.ir",
        "asiatech.ir", "parsonline.com", "iran.ir", "p30download.ir", "sarzamindownload.com"
    };

    private readonly ConfigStore _store;
    private readonly string _cachePath;
    private readonly HttpClient _http;
    private System.Threading.Timer? _autoTimer;

    public List<string> Domains { get; private set; } = new(FallbackDomains);
    public DateTime LastUpdatedUtc { get; private set; } = DateTime.MinValue;
    public string LastSource { get; private set; } = "Built-in fallback";

    public event Action? ListUpdated;

    private class CachePayload
    {
        public DateTime LastUpdatedUtc { get; set; }
        public string Source { get; set; } = "";
        public List<string> Domains { get; set; } = new();
    }

    public IranDomainsService(ConfigStore store)
    {
        _store = store;
        _cachePath = Path.Combine(store.DataDirectory, "iran_domains.json");
        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(25) };
        _http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "ProxMan/2.3");
        LoadCache();
    }

    private void LoadCache()
    {
        try
        {
            if (File.Exists(_cachePath))
            {
                var payload = JsonSerializer.Deserialize<CachePayload>(File.ReadAllText(_cachePath));
                if (payload?.Domains != null && payload.Domains.Count > 0)
                {
                    // Normalize legacy leading dots so bare apex domains like "downloadha.com" always match!
                    Domains = payload.Domains
                        .Select(NormalizeDomain)
                        .Where(d => !string.IsNullOrEmpty(d))
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .ToList();
                    LastUpdatedUtc = payload.LastUpdatedUtc;
                    LastSource = payload.Source;
                }
            }
        }
        catch { }
    }

    public void StartAutoUpdate()
    {
        _autoTimer?.Dispose();
        var initialDelay = (DateTime.UtcNow - LastUpdatedUtc) > TimeSpan.FromHours(24)
            ? TimeSpan.FromSeconds(6)
            : TimeSpan.FromHours(24);

        _autoTimer = new System.Threading.Timer(async _ =>
        {
            try { await UpdateFromGitHubAsync(); }
            catch { }
        }, null, initialDelay, TimeSpan.FromHours(24));
    }

    private HttpClient CreateClient()
    {
        var handler = new HttpClientHandler
        {
            AllowAutoRedirect = true,
            AutomaticDecompression = System.Net.DecompressionMethods.All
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
        client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "ProxMan/2.3");
        return client;
    }

    public async Task<(bool Ok, string Message)> UpdateFromGitHubAsync(string? overrideKey = null)
    {
        var key = (overrideKey ?? _store.Config.IranListSourceKey ?? "bootmortis").ToLowerInvariant();
        var mergedSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var usedLabels = new List<string>();
        using var client = CreateClient();

        var urlsToTry = key switch
        {
            "merged" => new[] { Sources[0], Sources[2] },
            "chocolate4u" => new[] { Sources[1], Sources[0], Sources[2] },
            "v2fly" => new[] { Sources[2], Sources[0] },
            _ => new[] { Sources[0], Sources[2] }
        };

        foreach (var src in urlsToTry)
        {
            try
            {
                var mode = (_store.Config.UpdateViaProxy && App.Core != null && App.Core.IsCoreProcessRunning) ? "via Proxy" : "Direct";
                LogBus.Info("IR-LIST", $"Fetching Iran domains from {src.Label} ({mode})...");
                var raw = await client.GetStringAsync(src.Url);
                var parsed = ParseDomainLines(raw);
                if (parsed.Count >= 10)
                {
                    foreach (var d in parsed) mergedSet.Add(d);
                    usedLabels.Add(src.Key);
                    if (key != "merged") break; // Single-source mode stops at first success
                }
            }
            catch (Exception ex)
            {
                LogBus.Warn("IR-LIST", $"Source '{src.Key}' unavailable: {ex.Message}");
            }
        }

        if (mergedSet.Count == 0)
            return (false, "Could not fetch Iran domain list from GitHub (keeping cached list).");

        foreach (var mustHave in FallbackDomains)
            mergedSet.Add(mustHave);

        Domains = mergedSet.ToList();
        LastUpdatedUtc = DateTime.UtcNow;
        LastSource = $"GitHub · {string.Join(" + ", usedLabels)}";

        var payload = new CachePayload
        {
            LastUpdatedUtc = LastUpdatedUtc,
            Source = LastSource,
            Domains = Domains
        };
        File.WriteAllText(_cachePath, JsonSerializer.Serialize(payload));
        LogBus.Success("IR-LIST", $"Updated {Domains.Count} normalized Iran domain rules from {LastSource}.");
        ListUpdated?.Invoke();
        return (true, $"{Domains.Count} domains · {LastSource}");
    }

    private static string NormalizeDomain(string raw)
    {
        var item = raw.Trim().ToLowerInvariant();
        if (item.StartsWith("- '") || item.StartsWith("- \""))
            item = item[3..].Trim('\'', '"', ' ');
        else if (item.StartsWith("- "))
            item = item[2..].Trim();

        if (item.StartsWith("domain:", StringComparison.OrdinalIgnoreCase))
            item = item["domain:".Length..];
        else if (item.StartsWith("full:", StringComparison.OrdinalIgnoreCase))
            item = item["full:".Length..];

        // Strip "+.", "*.", or leading "." so sing-box domain_suffix matches BOTH apex AND subdomains!
        while (item.StartsWith("+.") || item.StartsWith("*."))
            item = item[2..];
        item = item.TrimStart('.');

        if (item.StartsWith("regexp:", StringComparison.OrdinalIgnoreCase) || item.Contains(' ') || item.Length < 2)
            return string.Empty;

        return item;
    }

    private static List<string> ParseDomainLines(string raw)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var lines = raw.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        foreach (var line in lines)
        {
            if (line.StartsWith('#') || line.StartsWith("//") || line.StartsWith("payload:"))
                continue;

            var normalized = NormalizeDomain(line);
            if (!string.IsNullOrEmpty(normalized))
                set.Add(normalized);

            if (set.Count >= 60000) break;
        }

        return set.ToList();
    }

    /// <summary>
    /// Checks whether a given domain/URL matches the active Iran direct domain list.
    /// Returns (isDirect, matchedSuffix).
    /// </summary>
    public (bool IsDirect, string? MatchedRule) MatchDomain(string input)
    {
        if (string.IsNullOrWhiteSpace(input)) return (false, null);
        var host = input.Trim().ToLowerInvariant();
        if (Uri.TryCreate(host.Contains("://") ? host : "http://" + host, UriKind.Absolute, out var u))
            host = u.Host.ToLowerInvariant();

        host = host.Trim('.');
        if (host.EndsWith(".ir") || host == "ir")
            return (true, ".ir");

        foreach (var d in Domains)
        {
            var rule = d.TrimStart('.').ToLowerInvariant();
            if (string.IsNullOrEmpty(rule)) continue;
            if (host == rule || host.EndsWith("." + rule))
                return (true, rule);
        }

        return (false, null);
    }

    public string StatusSummary => LastUpdatedUtc == DateTime.MinValue
        ? $"{Domains.Count} built-in domains (auto-update queued)"
        : $"{Domains.Count} domains · Updated {LastUpdatedUtc.ToLocalTime():MMM dd, HH:mm} ({LastSource})";

    public void Stop() => _autoTimer?.Dispose();
}
