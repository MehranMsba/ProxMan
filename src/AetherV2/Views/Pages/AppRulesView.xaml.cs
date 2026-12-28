using System.IO;
using System.Windows;
using System.Windows.Controls;
using AetherV2.Models;
using AetherV2.Services;
using Microsoft.Win32;

namespace AetherV2.Views.Pages;

public partial class AppRulesView : System.Windows.Controls.UserControl
{
    public AppRulesView()
    {
        InitializeComponent();
        RefreshRules();
    }

    public void RefreshRules()
    {
        ChkSelectiveCapture.IsChecked = App.Store.Config.SelectiveAppCapture;
        ChkNotify.IsChecked = App.Store.Config.NotifyOnAppRuleMatch;
        GridRules.ItemsSource = App.Store.Config.AppRules.ToList();
        RefreshLiveConnections();
    }

    private void ChkSelectiveCapture_Click(object sender, RoutedEventArgs e)
    {
        App.Store.Config.SelectiveAppCapture = ChkSelectiveCapture.IsChecked == true;
        App.Store.Save();
        LogBus.Info("APPRULE", $"Selective App Capture (No Full TUN) {(App.Store.Config.SelectiveAppCapture ? "ENABLED" : "DISABLED")}.");
        App.Core.RestartIfConnected();
    }

    private void ChkNotify_Click(object sender, RoutedEventArgs e)
    {
        App.Store.Config.NotifyOnAppRuleMatch = ChkNotify.IsChecked == true;
        App.Store.Save();
        LogBus.Info("APPRULE", $"Windows Notifications {(App.Store.Config.NotifyOnAppRuleMatch ? "ENABLED (3s cooldown)" : "DISABLED")}.");
        if (App.Store.Config.NotifyOnAppRuleMatch)
        {
            App.Notifications.NotifyAppRule("ProxMan App Rules", "Windows notifications enabled (3s cooldown active).");
        }
    }

    private bool _isScanning;

    private async void RefreshLiveConnections()
    {
        if (_isScanning) return;
        _isScanning = true;
        LoadingOverlay.Visibility = Visibility.Visible;
        try
        {
            var rulesSnapshot = App.Store.Config.AppRules.ToList();
            var live = await Task.Run(() => ProcessMonitorService.GetActiveAppConnections(rulesSnapshot));
            GridLiveApps.ItemsSource = live;
            TxtConnCount.Text = $"  ({live.Count} active app{(live.Count == 1 ? "" : "s")})";
        }
        catch (Exception ex)
        {
            LogBus.Debug("MONITOR", $"Live refresh failed: {ex.Message}");
        }
        finally
        {
            LoadingOverlay.Visibility = Visibility.Collapsed;
            _isScanning = false;
        }
    }

    private void BrowseExe_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Filter = "Executable files (*.exe)|*.exe|All files (*.*)|*.*",
            Title = "Select Application Executable"
        };
        if (dlg.ShowDialog() == true)
        {
            TxtProcName.Text = Path.GetFileName(dlg.FileName);
            TxtNote.Tag = dlg.FileName;
        }
    }

    private void AddRule_Click(object sender, RoutedEventArgs e)
    {
        var proc = TxtProcName.Text.Trim();
        if (string.IsNullOrEmpty(proc))
        {
            System.Windows.MessageBox.Show("Enter an executable name (e.g., chrome.exe) or browse for an .exe file.", "ProxMan");
            return;
        }
        if (!proc.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) proc += ".exe";

        var actionTag = (CmbAction.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "Proxy";
        var action = Enum.TryParse<AppRuleAction>(actionTag, out var a) ? a : AppRuleAction.Proxy;

        UpsertRule(proc, action, TxtNote.Tag as string, TxtNote.Text.Trim());
        TxtProcName.Clear();
        TxtNote.Clear();
        TxtNote.Tag = null;
    }

    private void UpsertRule(string processName, AppRuleAction action, string? fullPath, string note)
    {
        var existing = App.Store.Config.AppRules.FirstOrDefault(r =>
            string.Equals(r.ProcessName, processName, StringComparison.OrdinalIgnoreCase));

        if (existing != null)
        {
            existing.Action = action;
            existing.Enabled = true;
            if (!string.IsNullOrEmpty(fullPath)) existing.FullPath = fullPath;
            if (!string.IsNullOrEmpty(note)) existing.Note = note;
        }
        else
        {
            App.Store.Config.AppRules.Add(new AppRule
            {
                ProcessName = processName,
                FullPath = fullPath,
                Action = action,
                Note = note,
                Enabled = true
            });
        }

        App.Store.Save();
        LogBus.Success("APPRULE", $"Rule updated: {processName} → {action.ToString().ToUpperInvariant()}");
        var saved = App.Store.Config.AppRules.FirstOrDefault(r => string.Equals(r.ProcessName, processName, StringComparison.OrdinalIgnoreCase));
        if (saved != null && saved.NotifyEnabled && App.Store.Config.NotifyOnAppRuleMatch)
        {
            App.Notifications.NotifyAppRule("ProxMan App Rule", $"{processName} → {action.ToString().ToUpperInvariant()}", isBlock: action == AppRuleAction.Block, ruleNotifyEnabled: true);
        }
        App.Core.RestartIfConnected();
        RefreshRules();
    }

    private void EditRule_Click(object sender, RoutedEventArgs e)
    {
        if (GridRules.SelectedItem is not AppRule rule) return;
        TxtProcName.Text = rule.ProcessName;
        TxtNote.Text = rule.Note;
        TxtNote.Tag = rule.FullPath;
        CmbAction.SelectedIndex = rule.Action switch
        {
            AppRuleAction.Direct => 1,
            AppRuleAction.Block => 2,
            _ => 0
        };
        TxtProcName.Focus();
    }

    private void GridRules_DoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e) => EditRule_Click(sender, e);

    private void ToggleNotify_Click(object sender, RoutedEventArgs e)
    {
        if (GridRules.SelectedItem is AppRule rule)
        {
            rule.NotifyEnabled = !rule.NotifyEnabled;
            App.Store.Save();
            LogBus.Info("APPRULE", $"Notifications for '{rule.ProcessName}' {(rule.NotifyEnabled ? "ON" : "OFF")}.");
            if (rule.NotifyEnabled && App.Store.Config.NotifyOnAppRuleMatch)
                App.Notifications.NotifyAppRule("ProxMan Rule Alert", $"Notifications enabled for {rule.ProcessName}", ruleNotifyEnabled: true);
            RefreshRules();
        }
    }

    private void ToggleRule_Click(object sender, RoutedEventArgs e)
    {
        if (GridRules.SelectedItem is AppRule rule)
        {
            rule.Enabled = !rule.Enabled;
            App.Store.Save();
            App.Core.RestartIfConnected();
            RefreshRules();
        }
    }

    private void CycleAction_Click(object sender, RoutedEventArgs e)
    {
        if (GridRules.SelectedItem is AppRule rule)
        {
            rule.Action = rule.Action switch
            {
                AppRuleAction.Proxy => AppRuleAction.Direct,
                AppRuleAction.Direct => AppRuleAction.Block,
                _ => AppRuleAction.Proxy
            };
            App.Store.Save();
            LogBus.Info("APPRULE", $"Changed {rule.ProcessName} → {rule.ActionDisplay}");
            App.Core.RestartIfConnected();
            RefreshRules();
        }
    }

    private void GridRules_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Delete)
        {
            e.Handled = true;
            DeleteRule_Click(sender, e);
        }
    }

    private void DeleteRule_Click(object sender, RoutedEventArgs e)
    {
        if (GridRules.SelectedItem is AppRule rule)
        {
            App.Store.Config.AppRules.Remove(rule);
            App.Store.Save();
            App.Core.RestartIfConnected();
            RefreshRules();
        }
    }

    private void QuickProxy_Click(object sender, RoutedEventArgs e)
    {
        if (GridLiveApps.SelectedItem is ActiveProcessConnection app)
            UpsertRule(app.ProcessName, AppRuleAction.Proxy, app.FullPath, "Added from live monitor");
    }

    private void QuickDirect_Click(object sender, RoutedEventArgs e)
    {
        if (GridLiveApps.SelectedItem is ActiveProcessConnection app)
            UpsertRule(app.ProcessName, AppRuleAction.Direct, app.FullPath, "Added from live monitor");
    }

    private void QuickBlock_Click(object sender, RoutedEventArgs e)
    {
        if (GridLiveApps.SelectedItem is ActiveProcessConnection app)
            UpsertRule(app.ProcessName, AppRuleAction.Block, app.FullPath, "Blocked from live monitor");
    }

    private void RefreshLive_Click(object sender, RoutedEventArgs e) => RefreshLiveConnections();
}
