using System.Windows.Forms;

namespace AetherV2.Services;

/// <summary>
/// Shows native Windows tray balloon notifications for App Rule events
/// using the SINGLE shared NotifyIcon owned by MainWindow (no duplicate tray icons!).
/// Uses a strict GLOBAL 3-second cooldown so if 10 connections fire at once,
/// only ONE notification is shown until 3 seconds have elapsed.
/// </summary>
public class NotificationService : IDisposable
{
    private NotifyIcon? _sharedIcon;
    private readonly TimeSpan _cooldown = TimeSpan.FromSeconds(3);
    private DateTime _lastShownUtc = DateTime.MinValue;
    private readonly object _lock = new();

    public void AttachTrayIcon(NotifyIcon icon)
    {
        _sharedIcon = icon;
    }

    public void NotifyAppRule(string title, string message, bool isBlock = false, bool ruleNotifyEnabled = true)
    {
        // Global Notifications acts as a MASTER MASK:
        // - If Global is OFF -> NO notifications are shown at all (even for rules with NOTIFY checked).
        // - If Global is ON  -> ONLY rules with NOTIFY checked can trigger notifications.
        if (!App.Store.Config.NotifyOnAppRuleMatch || !ruleNotifyEnabled)
            return;

        lock (_lock)
        {
            var now = DateTime.UtcNow;
            if ((now - _lastShownUtc) < _cooldown)
                return; // Strict global 3-second cooldown gate

            _lastShownUtc = now;
        }

        try
        {
            _sharedIcon?.ShowBalloonTip(
                2500,
                title,
                message,
                isBlock ? ToolTipIcon.Warning : ToolTipIcon.Info);
        }
        catch { }
    }

    public void Dispose()
    {
        _sharedIcon = null;
    }
}
