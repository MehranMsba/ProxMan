using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AetherV2.Models;
using AetherV2.Services;

namespace AetherV2.Views.Pages;

public partial class DashboardView : System.Windows.Controls.UserControl
{
    private readonly List<long> _dlHistory = new();
    private readonly List<long> _ulHistory = new();
    private readonly List<long> _proxyHistory = new();
    private readonly List<long> _directHistory = new();
    private const int MaxSamples = 48;
    private bool _loading;

    public event Action<string>? NavigateRequested;

    public DashboardView()
    {
        InitializeComponent();
        for (int i = 0; i < MaxSamples; i++)
        {
            _dlHistory.Add(0);
            _ulHistory.Add(0);
            _proxyHistory.Add(0);
            _directHistory.Add(0);
        }
        RefreshView();
    }

    public void RefreshView()
    {
        _loading = true;
        var cfg = App.Store.Config;
        var isVerified = App.Core.IsVerifiedConnected;
        var isConnecting = App.Core.IsConnecting;
        var isRunning = App.Core.IsConnected;

        if (isVerified)
        {
            HeroPillText.Text = "● CONNECTED";
            HeroPillText.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(52, 211, 153));
            HeroPill.Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(11, 46, 34));
        }
        else if (isConnecting)
        {
            HeroPillText.Text = "● CONNECTING...";
            HeroPillText.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(251, 191, 36));
            HeroPill.Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(69, 44, 12));
        }
        else if (isRunning)
        {
            HeroPillText.Text = "● UNVERIFIED (NO RESPONSE)";
            HeroPillText.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(251, 113, 133));
            HeroPill.Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(59, 14, 29));
        }
        else
        {
            HeroPillText.Text = "● DISCONNECTED";
            HeroPillText.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(148, 163, 184));
            HeroPill.Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(30, 41, 59));
        }

        BtnConnect.Content = isRunning ? "■  DISCONNECT" : "⚡  CONNECT";
        BtnConnect.Background = isRunning
            ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(190, 18, 60))
            : (System.Windows.Media.Brush)FindResource("AccentGradient");

        HeroModeText.Text = cfg.ActiveMode == RoutingMode.Chain ? "PROXY CHAIN" : "SINGLE NODE";
        ChkTun.IsChecked = cfg.TunEnabled;
        ChkSysProxy.IsChecked = cfg.SystemProxyEnabled;
        ChkIranDirect.IsChecked = cfg.IranDirectEnabled;
        TxtMixedPort.Text = cfg.MixedPort.ToString();
        TxtCounts.Text = $"{cfg.Nodes.Count} / {cfg.Chains.Count}";
        TxtSubCount.Text = $"{cfg.Subscriptions.Count} subscription(s)";

        if (cfg.ActiveMode == RoutingMode.Chain)
        {
            var chain = cfg.Chains.FirstOrDefault(c => c.Id == cfg.ActiveChainId) ?? cfg.Chains.FirstOrDefault();
            HeroActiveTitle.Text = chain?.Name ?? "No Chain Selected";
            HeroActiveSub.Text = chain != null
                ? $"{chain.Summary} · TUN {(cfg.TunEnabled ? "ON" : "OFF")}"
                : "Open Chain Builder to create a multi-hop proxy chain.";
        }
        else
        {
            var node = cfg.Nodes.FirstOrDefault(n => n.Id == cfg.ActiveNodeId) ?? cfg.Nodes.FirstOrDefault();
            HeroActiveTitle.Text = node?.Name ?? "No Node Selected";
            HeroActiveSub.Text = node != null
                ? $"{node.DisplayProtocol} · {node.EndpointDisplay} · Mixed :{cfg.MixedPort}"
                : "Add a subscription or select built-in Tor.";
        }

        CmbMode.SelectedIndex = cfg.ActiveMode == RoutingMode.Chain ? 1 : 0;
        PopulateTargetCombo();
        _loading = false;
    }

    private void PopulateTargetCombo()
    {
        var cfg = App.Store.Config;
        CmbTarget.Items.Clear();

        if (cfg.ActiveMode == RoutingMode.Chain)
        {
            foreach (var c in cfg.Chains)
            {
                var item = new ComboBoxItem { Content = $"{c.Name} ({c.Hops.Count} hops)", Tag = c.Id };
                CmbTarget.Items.Add(item);
                if (c.Id == cfg.ActiveChainId) CmbTarget.SelectedItem = item;
            }
        }
        else
        {
            foreach (var n in cfg.Nodes)
            {
                var item = new ComboBoxItem { Content = $"[{n.DisplayProtocol}] {n.Name}  ({n.LatencyDisplay})", Tag = n.Id };
                CmbTarget.Items.Add(item);
                if (n.Id == cfg.ActiveNodeId) CmbTarget.SelectedItem = item;
            }
        }

        if (CmbTarget.SelectedIndex < 0 && CmbTarget.Items.Count > 0)
            CmbTarget.SelectedIndex = 0;
    }

    public void PushSpeedSample(long dlSpeed, long ulSpeed, long dlTotal, long ulTotal)
    {
        TxtDlSpeed.Text = CoreManager.FormatSpeed(dlSpeed);
        TxtUlSpeed.Text = CoreManager.FormatSpeed(ulSpeed);
        TxtDlTotal.Text = $"Total: {CoreManager.FormatBytes(dlTotal)}";
        TxtUlTotal.Text = $"Total: {CoreManager.FormatBytes(ulTotal)}";

        _dlHistory.Add(dlSpeed);
        _ulHistory.Add(ulSpeed);
        while (_dlHistory.Count > MaxSamples) _dlHistory.RemoveAt(0);
        while (_ulHistory.Count > MaxSamples) _ulHistory.RemoveAt(0);

        RenderSparkline();
    }

    public void PushSplitSample(long proxyBps, long directBps, long proxyTotal, long directTotal, int proxyConns, int directConns)
    {
        TxtProxySplit.Text = $"Proxy: {CoreManager.FormatSpeed(proxyBps)} ({proxyConns})";
        TxtDirectSplit.Text = $"Direct: {CoreManager.FormatSpeed(directBps)} ({directConns})";

        _proxyHistory.Add(proxyBps);
        _directHistory.Add(directBps);
        while (_proxyHistory.Count > MaxSamples) _proxyHistory.RemoveAt(0);
        while (_directHistory.Count > MaxSamples) _directHistory.RemoveAt(0);

        RenderSplitSparkline();
    }

    private void RenderSplitSparkline()
    {
        var w = SplitCanvas.ActualWidth;
        var h = SplitCanvas.ActualHeight;
        if (w <= 10 || h <= 10) return;

        var maxVal = Math.Max(1024L, _proxyHistory.Concat(_directHistory).Max());
        var pPts = new PointCollection();
        var dPts = new PointCollection();
        var stepX = w / (MaxSamples - 1);

        for (int i = 0; i < MaxSamples; i++)
        {
            var x = i * stepX;
            var yP = h - 6 - ((_proxyHistory[i] / (double)maxVal) * (h - 14));
            var yD = h - 6 - ((_directHistory[i] / (double)maxVal) * (h - 14));
            pPts.Add(new System.Windows.Point(x, yP));
            dPts.Add(new System.Windows.Point(x, yD));
        }

        ProxyLine.Points = pPts;
        DirectLine.Points = dPts;
    }

    private void RenderSparkline()
    {
        var w = SpeedCanvas.ActualWidth;
        var h = SpeedCanvas.ActualHeight;
        if (w <= 10 || h <= 10) return;

        var maxVal = Math.Max(1024L, _dlHistory.Concat(_ulHistory).Max());
        var dlPts = new PointCollection();
        var ulPts = new PointCollection();
        var stepX = w / (MaxSamples - 1);

        for (int i = 0; i < MaxSamples; i++)
        {
            var x = i * stepX;
            var yDl = h - 6 - ((_dlHistory[i] / (double)maxVal) * (h - 14));
            var yUl = h - 6 - ((_ulHistory[i] / (double)maxVal) * (h - 14));
            dlPts.Add(new System.Windows.Point(x, yDl));
            ulPts.Add(new System.Windows.Point(x, yUl));
        }

        DlLine.Points = dlPts;
        UlLine.Points = ulPts;
    }

    private void BtnConnect_Click(object sender, RoutedEventArgs e)
    {
        if (App.Core.IsConnected) App.Core.Disconnect();
        else App.Core.Connect();
        RefreshView();
    }

    private void QuickToggle_Click(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        var cfg = App.Store.Config;
        cfg.TunEnabled = ChkTun.IsChecked == true;
        cfg.SystemProxyEnabled = ChkSysProxy.IsChecked == true;
        cfg.IranDirectEnabled = ChkIranDirect.IsChecked == true;
        App.Store.Save();

        if (Window.GetWindow(this) is MainWindow mw) mw.RefreshHeaderBadges();
        App.Core.RestartIfConnected();
        RefreshView();
    }

    private void CmbMode_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        if (CmbMode.SelectedItem is ComboBoxItem item)
        {
            App.Store.Config.ActiveMode = item.Tag?.ToString() == "Chain" ? RoutingMode.Chain : RoutingMode.SingleNode;
            App.Store.Save();
            _loading = true;
            PopulateTargetCombo();
            _loading = false;
            App.Core.RestartIfConnected();
            RefreshView();
        }
    }

    private void CmbTarget_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        if (CmbTarget.SelectedItem is ComboBoxItem item && item.Tag is string id)
        {
            if (App.Store.Config.ActiveMode == RoutingMode.Chain)
                App.Store.Config.ActiveChainId = id;
            else
                App.Store.Config.ActiveNodeId = id;

            App.Store.Save();
            App.Core.RestartIfConnected();
            RefreshView();
        }
    }

    private void GoChains_Click(object sender, RoutedEventArgs e) => NavigateRequested?.Invoke("chains");
    private void GoApps_Click(object sender, RoutedEventArgs e) => NavigateRequested?.Invoke("apps");
    private void GoTor_Click(object sender, RoutedEventArgs e) => NavigateRequested?.Invoke("tor");

    private async void QuickUpdateSubs_Click(object sender, RoutedEventArgs e)
    {
        await App.Subscriptions.UpdateAllAsync();
        RefreshView();
    }
}
