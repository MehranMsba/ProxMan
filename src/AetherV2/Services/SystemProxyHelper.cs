using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace AetherV2.Services;

public static class SystemProxyHelper
{
    private const string RegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Internet Settings";
    private const int InternetOptionSettingsChanged = 39;
    private const int InternetOptionRefresh = 37;

    [DllImport("wininet.dll", SetLastError = true)]
    private static extern bool InternetSetOption(IntPtr hInternet, int dwOption, IntPtr lpBuffer, int dwBufferLength);

    public static void Enable(int mixedPort, bool iranDirect = true)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RegistryPath, true);
            if (key == null) return;

            var targetServer = $"127.0.0.1:{mixedPort}";
            var bypass = "localhost;127.*;10.*;172.16.*;192.168.*;<local>";
            if (iranDirect)
                bypass += ";*.ir;*.iran.ir";

            // Avoid redundant registry writes & broadcasts (prevents unnecessary WSL/Windows notifications)
            var curEnable = key.GetValue("ProxyEnable") as int? ?? 0;
            var curServer = key.GetValue("ProxyServer") as string ?? "";
            var curBypass = key.GetValue("ProxyOverride") as string ?? "";
            if (curEnable == 1 && curServer == targetServer && curBypass == bypass)
                return;

            key.SetValue("ProxyEnable", 1, RegistryValueKind.DWord);
            key.SetValue("ProxyServer", targetServer, RegistryValueKind.String);
            key.SetValue("ProxyOverride", bypass, RegistryValueKind.String);
            NotifySystem();
            LogBus.Success("SYSPROXY", $"Windows System Proxy enabled → {targetServer}");
        }
        catch (Exception ex)
        {
            LogBus.Error("SYSPROXY", $"Failed to enable system proxy: {ex.Message}");
        }
    }

    public static void Disable()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RegistryPath, true);
            if (key == null) return;

            var curEnable = key.GetValue("ProxyEnable") as int? ?? 0;
            if (curEnable == 0) return;

            key.SetValue("ProxyEnable", 0, RegistryValueKind.DWord);
            NotifySystem();
            LogBus.Info("SYSPROXY", "Windows System Proxy disabled.");
        }
        catch (Exception ex)
        {
            LogBus.Error("SYSPROXY", $"Failed to disable system proxy: {ex.Message}");
        }
    }

    private static void NotifySystem()
    {
        InternetSetOption(IntPtr.Zero, InternetOptionSettingsChanged, IntPtr.Zero, 0);
        InternetSetOption(IntPtr.Zero, InternetOptionRefresh, IntPtr.Zero, 0);
    }
}
