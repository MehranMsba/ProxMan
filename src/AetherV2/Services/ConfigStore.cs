using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using AetherV2.Models;

namespace AetherV2.Services;

public class ConfigStore
{
    public const string BuiltInTorNodeId = "tor-builtin";
    private readonly object _saveLock = new();

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public string BaseDirectory { get; }
    public string DataDirectory { get; }
    public string BinDirectory { get; }
    public string ConfigPath { get; }

    public AppConfig Config { get; private set; } = new();

    public ConfigStore()
    {
        BaseDirectory = AppDomain.CurrentDomain.BaseDirectory;
        DataDirectory = Path.Combine(BaseDirectory, "data");
        BinDirectory = Path.Combine(BaseDirectory, "bin");
        ConfigPath = Path.Combine(DataDirectory, "config.json");
        Directory.CreateDirectory(DataDirectory);
        Directory.CreateDirectory(BinDirectory);
    }

    public AppConfig Load()
    {
        try
        {
            if (File.Exists(ConfigPath))
            {
                var json = File.ReadAllText(ConfigPath);
                var loaded = JsonSerializer.Deserialize<AppConfig>(json, JsonOptions);
                if (loaded != null)
                {
                    DecryptSecrets(loaded);
                    Config = loaded;
                }
            }
            else
            {
                Config = CreateDefaultConfig();
                Save();
            }
        }
        catch (Exception ex)
        {
            LogBus.Error("CONFIG", $"Failed to load config: {ex.Message}. Using defaults.");
            Config = CreateDefaultConfig();
        }

        EnsureBuiltInTorNode();
        return Config;
    }

    public void Save()
    {
        lock (_saveLock)
        {
            try
            {
                EnsureBuiltInTorNode();
                // Serialize a cloned copy with DPAPI-encrypted secrets so in-memory values remain decrypted
                var cloneJson = JsonSerializer.Serialize(Config, JsonOptions);
                var diskCopy = JsonSerializer.Deserialize<AppConfig>(cloneJson, JsonOptions)!;
                EncryptSecrets(diskCopy);

                var encryptedJson = JsonSerializer.Serialize(diskCopy, JsonOptions);
                var tmpPath = ConfigPath + ".tmp";
                File.WriteAllText(tmpPath, encryptedJson);
                File.Move(tmpPath, ConfigPath, overwrite: true);
            }
            catch (Exception ex)
            {
                LogBus.Error("CONFIG", $"Failed to save config: {ex.Message}");
            }
        }
    }

    private static void EncryptSecrets(AppConfig cfg)
    {
        foreach (var n in cfg.Nodes)
        {
            n.Password = SecretVault.Protect(n.Password);
            n.Uuid = SecretVault.Protect(n.Uuid);
            n.ObfsPassword = SecretVault.Protect(n.ObfsPassword);
            n.RawUri = SecretVault.Protect(n.RawUri) ?? string.Empty;
        }
        foreach (var s in cfg.Subscriptions)
        {
            s.Url = SecretVault.Protect(s.Url) ?? string.Empty;
        }
        cfg.Tor.CustomBridges = SecretVault.Protect(cfg.Tor.CustomBridges) ?? string.Empty;
    }

    private static void DecryptSecrets(AppConfig cfg)
    {
        foreach (var n in cfg.Nodes)
        {
            n.Password = SecretVault.Unprotect(n.Password);
            n.Uuid = SecretVault.Unprotect(n.Uuid);
            n.ObfsPassword = SecretVault.Unprotect(n.ObfsPassword);
            n.RawUri = SecretVault.Unprotect(n.RawUri) ?? string.Empty;
        }
        foreach (var s in cfg.Subscriptions)
        {
            s.Url = SecretVault.Unprotect(s.Url) ?? string.Empty;
        }
        cfg.Tor.CustomBridges = SecretVault.Unprotect(cfg.Tor.CustomBridges) ?? string.Empty;
    }

    public void EnsureBuiltInTorNode()
    {
        var torNode = Config.Nodes.FirstOrDefault(n => n.Id == BuiltInTorNodeId || n.IsBuiltInTor);
        if (torNode == null)
        {
            torNode = new ProxyNode
            {
                Id = BuiltInTorNodeId,
                SubscriptionId = "builtin",
                Name = "Tor Network (Built-in)",
                Protocol = ProxyProtocol.Tor,
                Server = "127.0.0.1",
                Port = Config.Tor.SocksPort,
                IsBuiltInTor = true,
                IsHealthy = true
            };
            Config.Nodes.Insert(0, torNode);
        }
        else
        {
            torNode.Id = BuiltInTorNodeId;
            torNode.IsBuiltInTor = true;
            torNode.Protocol = ProxyProtocol.Tor;
            torNode.Server = "127.0.0.1";
            torNode.Port = Config.Tor.SocksPort;
        }
    }

    private static AppConfig CreateDefaultConfig()
    {
        var cfg = new AppConfig
        {
            MixedPort = 10808,
            ClashApiPort = 19090,
            IranDirectEnabled = true,
            AutoUpdateSubscriptions = true,
            SubscriptionUpdateIntervalHours = 5,
            SystemProxyEnabled = true,
            TunEnabled = false,
            ActiveMode = RoutingMode.SingleNode,
            ActiveNodeId = BuiltInTorNodeId
        };

        cfg.AppRules.Add(new AppRule
        {
            ProcessName = "irancell.exe",
            Action = AppRuleAction.Direct,
            Enabled = true,
            Note = "Sample direct rule"
        });

        cfg.Chains.Add(new ProxyChain
        {
            Id = "default-chain",
            Name = "Stealth Chain → Tor",
            Description = "Example multi-hop chain routing traffic through the built-in Tor node.",
            AutoHealEnabled = true,
            Hops = new List<ChainHop>
            {
                new()
                {
                    NodeId = BuiltInTorNodeId,
                    LastKnownName = "Tor Network (Built-in)",
                    CanvasX = 280,
                    CanvasY = 120
                }
            }
        });

        return cfg;
    }
}
