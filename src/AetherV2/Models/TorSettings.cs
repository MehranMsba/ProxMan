namespace AetherV2.Models;

public class TorSettings
{
    public bool Enabled { get; set; } = false;
    public int SocksPort { get; set; } = 9150;
    public int ControlPort { get; set; } = 9151;
    public bool UseBridges { get; set; } = false;
    public bool BridgesRequiredAutoDetect { get; set; } = true;
    public string BridgeType { get; set; } = "obfs4"; // obfs4, snowflake, meek-azure, custom
    public string CustomBridges { get; set; } = string.Empty;
    public string ExitCountryCode { get; set; } = ""; // e.g., "de", "nl", "ch", "us" or "" for Auto
    public bool StrictExitNodes { get; set; } = true;
    public string ExcludeNodes { get; set; } = "{ir}";
    public string CustomTorPath { get; set; } = string.Empty;

    public static readonly (string Code, string Name)[] ExitCountries =
    {
        ("", "Automatic (Fastest Exit)"),
        ("de", "Germany (DE)"),
        ("nl", "Netherlands (NL)"),
        ("ch", "Switzerland (CH)"),
        ("se", "Sweden (SE)"),
        ("fi", "Finland (FI)"),
        ("no", "Norway (NO)"),
        ("fr", "France (FR)"),
        ("gb", "United Kingdom (GB)"),
        ("us", "United States (US)"),
        ("ca", "Canada (CA)"),
        ("jp", "Japan (JP)"),
        ("sg", "Singapore (SG)"),
        ("at", "Austria (AT)"),
        ("lu", "Luxembourg (LU)"),
        ("ro", "Romania (RO)"),
        ("pl", "Poland (PL)"),
        ("is", "Iceland (IS)"),
        ("cz", "Czechia (CZ)")
    };
}
