using System.Windows;
using System.Windows.Controls;
using AetherV2.Services;

namespace AetherV2.Views.Pages;

public partial class SettingsView : System.Windows.Controls.UserControl
{
    public event Action? SettingsChanged;

    private bool _loading;

    public SettingsView()
    {
        InitializeComponent();
        App.Downloader.StatusUpdated += () => Dispatcher.BeginInvoke(RefreshBinaryStatuses);
        foreach (var (key, label, _) in IranDomainsService.Sources)
        {
            CmbIrSource.Items.Add(new ComboBoxItem { Content = label, Tag = key });
        }
        LoadSettings();
    }

    public void LoadSettings()
    {
        _loading = true;
        var cfg = App.Store.Config;
        TxtMixedPort.Text = cfg.MixedPort.ToString();
        TxtClashPort.Text = cfg.ClashApiPort.ToString();
        ChkAllowLan.IsChecked = cfg.AllowLan;
        ChkIranDirect.IsChecked = cfg.IranDirectEnabled;
        ChkUpdateViaProxy.IsChecked = cfg.UpdateViaProxy;
        ChkAutoConnect.IsChecked = cfg.AutoConnectOnStartup;
        ChkStartWithWindows.IsChecked = StartupHelper.IsEnabled();
        ChkAutoUpdate.IsChecked = cfg.AutoUpdateSubscriptions;
        TxtUpdateHours.Text = cfg.SubscriptionUpdateIntervalHours.ToString();
        TxtDnsRemote.Text = cfg.DnsRemote;
        TxtDnsDirect.Text = cfg.DnsDirect;

        foreach (ComboBoxItem item in CmbTunStack.Items)
        {
            if (string.Equals(item.Tag?.ToString(), cfg.TunStack, StringComparison.OrdinalIgnoreCase))
            {
                CmbTunStack.SelectedItem = item;
                break;
            }
        }
        if (CmbTunStack.SelectedIndex < 0) CmbTunStack.SelectedIndex = 0;

        foreach (ComboBoxItem item in CmbIrSource.Items)
        {
            if (string.Equals(item.Tag?.ToString(), cfg.IranListSourceKey, StringComparison.OrdinalIgnoreCase))
            {
                CmbIrSource.SelectedItem = item;
                break;
            }
        }
        if (CmbIrSource.SelectedIndex < 0 && CmbIrSource.Items.Count > 0) CmbIrSource.SelectedIndex = 0;

        RefreshBinaryStatuses();
        _loading = false;
    }

    private void CmbIrSource_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        if (CmbIrSource.SelectedItem is ComboBoxItem item && item.Tag is string key)
        {
            App.Store.Config.IranListSourceKey = key;
            App.Store.Save();
            LogBus.Info("IR-LIST", $"Selected Iran domains GitHub source: {key}");
        }
    }

    private void RefreshBinaryStatuses()
    {
        var st = App.Downloader.Status;
        var sbInstalled = st.SingBoxInstalled == "Not installed" ? App.Downloader.GetInstalledSingBoxVersion() : st.SingBoxInstalled;
        var sbLatest = st.SingBoxLatest == "Unknown" ? "" : $" · Latest: {st.SingBoxLatest}" + (st.SingBoxUpdateAvailable ? " (Update Available!)" : " (Up to date)");
        TxtSingBoxStatus.Text = $"Installed: {sbInstalled}{sbLatest}";

        var torInstalled = st.TorInstalled == "Not installed" ? App.Downloader.GetInstalledTorVersion() : st.TorInstalled;
        var torLatest = st.TorLatest == "Unknown" ? "" : $" · Latest: {st.TorLatest}" + (st.TorUpdateAvailable ? " (Update Available!)" : " (Up to date)");
        TxtTorBinStatus.Text = $"Installed: tor {torInstalled}{torLatest}";

        TxtIrListStatus.Text = App.IranDomains.StatusSummary;
    }

    private async void CheckCoreUpdates_Click(object sender, RoutedEventArgs e)
    {
        BtnCheckCoreUpdates.IsEnabled = false;
        BtnCheckCoreUpdates.Content = "Checking...";
        await App.Downloader.CheckForUpdatesAsync();
        RefreshBinaryStatuses();
        BtnCheckCoreUpdates.Content = "↻ Check Updates";
        BtnCheckCoreUpdates.IsEnabled = true;
    }

    private void CheckDomainRoute_Click(object sender, RoutedEventArgs e)
    {
        var input = (TxtTestDomain.Text ?? "").Trim();
        if (string.IsNullOrEmpty(input)) return;

        if (!App.Store.Config.IranDirectEnabled)
        {
            TxtDomainTestResult.Text = "PROXY (Iran Direct is currently OFF)";
            TxtDomainTestResult.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(251, 191, 36));
            return;
        }

        var (isDirect, rule) = App.IranDomains.MatchDomain(input);
        if (isDirect)
        {
            TxtDomainTestResult.Text = $"✔ DIRECT  (matched '{rule}')";
            TxtDomainTestResult.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(52, 211, 153));
            LogBus.Success("ROUTE-TEST", $"{input} → DIRECT (matched rule '{rule}')");
        }
        else
        {
            TxtDomainTestResult.Text = "→ PROXY  (no Iran direct match)";
            TxtDomainTestResult.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(251, 191, 36));
            LogBus.Info("ROUTE-TEST", $"{input} → PROXY (no Iran direct match)");
        }
    }

    private async void UpdateIrList_Click(object sender, RoutedEventArgs e)
    {
        BtnUpdateIrList.IsEnabled = false;
        BtnUpdateIrList.Content = "Updating...";
        var (ok, msg) = await App.IranDomains.UpdateFromGitHubAsync();
        TxtIrListStatus.Text = ok ? msg : $"Warning: {msg}";
        BtnUpdateIrList.Content = "↻ Update IR List";
        BtnUpdateIrList.IsEnabled = true;
        App.Core.RestartIfConnected();
    }

    private void SaveSettings_Click(object sender, RoutedEventArgs e)
    {
        var cfg = App.Store.Config;
        if (int.TryParse(TxtMixedPort.Text, out var mp) && mp is > 0 and < 65536) cfg.MixedPort = mp;
        if (int.TryParse(TxtClashPort.Text, out var cp) && cp is > 0 and < 65536) cfg.ClashApiPort = cp;
        if (int.TryParse(TxtUpdateHours.Text, out var hrs) && hrs >= 1) cfg.SubscriptionUpdateIntervalHours = hrs;

        cfg.TunStack = (CmbTunStack.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "mixed";
        cfg.AllowLan = ChkAllowLan.IsChecked == true;
        cfg.IranDirectEnabled = ChkIranDirect.IsChecked == true;
        cfg.UpdateViaProxy = ChkUpdateViaProxy.IsChecked == true;
        cfg.AutoConnectOnStartup = ChkAutoConnect.IsChecked == true;
        StartupHelper.SetEnabled(ChkStartWithWindows.IsChecked == true);
        cfg.AutoUpdateSubscriptions = ChkAutoUpdate.IsChecked == true;
        cfg.DnsRemote = TxtDnsRemote.Text.Trim();
        cfg.DnsDirect = TxtDnsDirect.Text.Trim();

        App.Store.Save();
        App.Subscriptions.RestartAutoUpdateTimer();
        App.Core.RestartIfConnected();

        LogBus.Success("SETTINGS", $"Settings saved · Mixed :{cfg.MixedPort} · Auto-Update: every {cfg.SubscriptionUpdateIntervalHours}h");
        SettingsChanged?.Invoke();
    }

    private async void DownloadSingBox_Click(object sender, RoutedEventArgs e)
    {
        BtnDownloadSingBox.IsEnabled = false;
        BtnDownloadSingBox.Content = "Downloading...";
        var (ok, msg) = await App.Downloader.DownloadSingBoxAsync(s => Dispatcher.BeginInvoke(() => TxtSingBoxStatus.Text = s));
        TxtSingBoxStatus.Text = ok ? msg : $"Failed: {msg}";
        BtnDownloadSingBox.Content = "⬇ Download sing-box";
        BtnDownloadSingBox.IsEnabled = true;
        RefreshBinaryStatuses();
    }

    private async void DownloadTor_Click(object sender, RoutedEventArgs e)
    {
        BtnDownloadTor.IsEnabled = false;
        BtnDownloadTor.Content = "Downloading...";
        var (ok, msg) = await App.Downloader.DownloadTorBundleAsync(s => Dispatcher.BeginInvoke(() => TxtTorBinStatus.Text = s));
        TxtTorBinStatus.Text = ok ? msg : $"Failed: {msg}";
        BtnDownloadTor.Content = "⬇ Download Tor";
        BtnDownloadTor.IsEnabled = true;
        RefreshBinaryStatuses();
    }
}
