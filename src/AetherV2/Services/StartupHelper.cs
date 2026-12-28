using System.Diagnostics;

namespace AetherV2.Services;

/// <summary>
/// Manages Windows Auto-Startup for ProxMan using Task Scheduler (/RL HIGHEST)
/// because Windows blocks HKCU\Run entries for executables with requireAdministrator manifest.
/// </summary>
public static class StartupHelper
{
    private const string TaskName = "ProxMan_AutoStart";

    public static bool IsEnabled()
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "schtasks.exe",
                Arguments = $"/Query /TN \"{TaskName}\"",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            using var p = Process.Start(psi);
            if (p == null) return false;
            p.WaitForExit(3000);
            return p.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }

    public static bool SetEnabled(bool enable)
    {
        try
        {
            var exePath = Environment.ProcessPath ?? System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ProxMan.exe");
            var args = enable
                ? $"/Create /F /TN \"{TaskName}\" /SC ONLOGON /RL HIGHEST /TR \"\\\"{exePath}\\\"\""
                : $"/Delete /F /TN \"{TaskName}\"";

            var psi = new ProcessStartInfo
            {
                FileName = "schtasks.exe",
                Arguments = args,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            using var p = Process.Start(psi);
            if (p == null) return false;
            p.WaitForExit(4000);

            if (p.ExitCode == 0)
            {
                LogBus.Success("STARTUP", enable
                    ? "Windows Auto-Startup ENABLED (Task Scheduler: ProxMan_AutoStart)."
                    : "Windows Auto-Startup DISABLED.");
                return true;
            }
            return !enable;
        }
        catch (Exception ex)
        {
            LogBus.Error("STARTUP", $"Failed to update Windows Auto-Startup: {ex.Message}");
            return false;
        }
    }
}
