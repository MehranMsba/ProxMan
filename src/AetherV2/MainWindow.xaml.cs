using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using AetherV2.Services;
using AetherV2.Views.Pages;

namespace AetherV2;

public partial class MainWindow : Window
{
    private readonly DashboardView _dashboardView;
    private readonly NodesView _nodesView;
    private readonly ChainBuilderView _chainBuilderView;
    private readonly AppRulesView _appRulesView;
    private readonly TorView _torView;
    private readonly LogsView _logsView;
    private readonly SettingsView _settingsView;
    private readonly AboutView _aboutView;
    private System.Windows.Forms.NotifyIcon? _trayIcon;
    private System.Drawing.Icon? _iconBlue;
    private System.Drawing.Icon? _iconGreen;
    private bool _exiting;

    public MainWindow()
    {
        InitializeComponent();
        SetupTrayIcon();
        StateChanged += (_, _) =>
        {
            if (WindowState == WindowState.Minimized && App.Store.Config.MinimizeToTray)
            {
                Hide();
                ShowInTaskbar = false;
            }
        };

        _dashboardView = new DashboardView();
        _nodesView = new NodesView();
        _chainBuilderView = new ChainBuilderView();
        _appRulesView = new AppRulesView();
        _torView = new TorView();
        _logsView = new LogsView();
        _settingsView = new SettingsView();
        _aboutView = new AboutView();

        App.Core.ConnectionStateChanged += OnConnectionChanged;
        App.Core.TrafficUpdated += OnTrafficUpdated;
        App.Core.SplitTrafficUpdated += OnSplitTrafficUpdated;

        RefreshHeaderBadges();
        AdminBadge.Visibility = App.IsElevated ? Visibility.Visible : Visibility.Collapsed;

        // Wire cross-page refresh events
        _nodesView.DataChanged += () =>
        {
            _dashboardView.RefreshView();
            _chainBuilderView.RefreshNodePalette();
            RefreshHeaderBadges();
        };
        _chainBuilderView.ChainChanged += () =>
        {
            _dashboardView.RefreshView();
            _nodesView.RefreshLists();
            RefreshHeaderBadges();
        };
        _settingsView.SettingsChanged += () =>
        {
            _dashboardView.RefreshView();
            RefreshHeaderBadges();
        };
        _dashboardView.NavigateRequested += NavigateTo;

        PageHost.Content = _dashboardView;
    }

    public void RefreshHeaderBadges()
    {
        var cfg = App.Store.Config;
        HeaderMixedPort.Text = $"Mixed :{cfg.MixedPort}";
        HeaderTunText.Text = cfg.TunEnabled ? "TUN ON" : "TUN OFF";
        HeaderTunBadge.Background = cfg.TunEnabled
            ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(12, 46, 70))
            : new SolidColorBrush(System.Windows.Media.Color.FromRgb(22, 33, 55));
        HeaderTunText.Foreground = cfg.TunEnabled
            ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(56, 189, 248))
            : new SolidColorBrush(System.Windows.Media.Color.FromRgb(100, 116, 139));

        HeaderIrText.Text = cfg.IranDirectEnabled ? "IR Direct ON" : "IR Direct OFF";
        HeaderIrBadge.Background = cfg.IranDirectEnabled
            ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(13, 40, 36))
            : new SolidColorBrush(System.Windows.Media.Color.FromRgb(22, 33, 55));
        HeaderIrText.Foreground = cfg.IranDirectEnabled
            ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(52, 211, 153))
            : new SolidColorBrush(System.Windows.Media.Color.FromRgb(100, 116, 139));
    }

    private void OnConnectionChanged(bool connected, string summary)
    {
        Dispatcher.BeginInvoke(() =>
        {
            var isConnecting = App.Core.IsConnecting;
            if (connected)
            {
                StatusDot.Fill = new SolidColorBrush(System.Windows.Media.Color.FromRgb(16, 185, 129));
                SidebarStatusText.Text = "Connected";
                SidebarStatusText.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(52, 211, 153));
            }
            else if (isConnecting)
            {
                StatusDot.Fill = new SolidColorBrush(System.Windows.Media.Color.FromRgb(245, 158, 11));
                SidebarStatusText.Text = "Connecting...";
                SidebarStatusText.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(251, 191, 36));
            }
            else
            {
                StatusDot.Fill = new SolidColorBrush(System.Windows.Media.Color.FromRgb(100, 116, 139));
                SidebarStatusText.Text = "Disconnected";
                SidebarStatusText.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(148, 163, 184));
            }

            if (_trayIcon != null)
            {
                _trayIcon.Icon = connected ? (_iconGreen ?? _iconBlue) : _iconBlue;
                _trayIcon.Text = connected
                    ? "ProxMan · Connected"
                    : (isConnecting ? "ProxMan · Connecting..." : "ProxMan · Disconnected");
            }

            _dashboardView.RefreshView();
        });
    }

    private void OnTrafficUpdated(long dlSpeed, long ulSpeed, long dlTotal, long ulTotal)
    {
        Dispatcher.BeginInvoke(() =>
        {
            SidebarDownSpeed.Text = CoreManager.FormatSpeed(dlSpeed);
            SidebarUpSpeed.Text = CoreManager.FormatSpeed(ulSpeed);
            _dashboardView.PushSpeedSample(dlSpeed, ulSpeed, dlTotal, ulTotal);
        });
    }

    private void OnSplitTrafficUpdated(long proxyBps, long directBps, long proxyTotal, long directTotal, int proxyConns, int directConns)
    {
        Dispatcher.BeginInvoke(() =>
        {
            _dashboardView.PushSplitSample(proxyBps, directBps, proxyTotal, directTotal, proxyConns, directConns);
        });
    }

    public void NavigateTo(string pageKey)
    {
        switch (pageKey)
        {
            case "dashboard": NavDashboard.IsChecked = true; break;
            case "nodes": NavNodes.IsChecked = true; break;
            case "chains": NavChains.IsChecked = true; break;
            case "apps": NavApps.IsChecked = true; break;
            case "tor": NavTor.IsChecked = true; break;
            case "logs": NavLogs.IsChecked = true; break;
            case "settings": NavSettings.IsChecked = true; break;
            case "about": NavAbout.IsChecked = true; break;
        }
    }

    private void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (PageHost == null) return;
        if (sender == NavDashboard)
        {
            HeaderPageTitle.Text = "Dashboard";
            _dashboardView.RefreshView();
            PageHost.Content = _dashboardView;
        }
        else if (sender == NavNodes)
        {
            HeaderPageTitle.Text = "Nodes & Subscriptions";
            _nodesView.RefreshLists();
            PageHost.Content = _nodesView;
        }
        else if (sender == NavChains)
        {
            HeaderPageTitle.Text = "Graphical Chain Builder";
            _chainBuilderView.RefreshNodePalette();
            PageHost.Content = _chainBuilderView;
        }
        else if (sender == NavApps)
        {
            HeaderPageTitle.Text = "Per-App Routing Rules";
            _appRulesView.RefreshRules();
            PageHost.Content = _appRulesView;
        }
        else if (sender == NavTor)
        {
            HeaderPageTitle.Text = "Tor Network Manager";
            _torView.LoadSettings();
            PageHost.Content = _torView;
        }
        else if (sender == NavLogs)
        {
            HeaderPageTitle.Text = "Live System & Core Logs";
            PageHost.Content = _logsView;
        }
        else if (sender == NavSettings)
        {
            HeaderPageTitle.Text = "Settings & Core Binaries";
            _settingsView.LoadSettings();
            PageHost.Content = _settingsView;
        }
        else if (sender == NavAbout)
        {
            HeaderPageTitle.Text = "About ProxMan";
            PageHost.Content = _aboutView;
        }
    }

    private void TitleBar_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
        {
            if (e.ClickCount == 2) Maximize_Click(sender, e);
            else DragMove();
        }
    }

    private void SetupTrayIcon()
    {
        try
        {
            var resBlue = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/Assets/proxman.ico"));
            if (resBlue?.Stream != null)
                _iconBlue = new System.Drawing.Icon(resBlue.Stream);

            var resGreen = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/Assets/proxman_connected.ico"));
            if (resGreen?.Stream != null)
                _iconGreen = new System.Drawing.Icon(resGreen.Stream);

            var menu = new System.Windows.Forms.ContextMenuStrip();
            menu.Items.Add("Open ProxMan", null, (_, _) => Dispatcher.Invoke(RestoreFromTray));
            menu.Items.Add("Connect / Disconnect", null, (_, _) => Dispatcher.Invoke(() =>
            {
                if (App.Core.IsConnected) App.Core.Disconnect();
                else App.Core.Connect();
            }));
            menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
            menu.Items.Add("Exit", null, (_, _) => Dispatcher.Invoke(() =>
            {
                _exiting = true;
                _trayIcon?.Dispose();
                Close();
            }));

            _trayIcon = new System.Windows.Forms.NotifyIcon
            {
                Icon = _iconBlue ?? System.Drawing.SystemIcons.Application,
                Text = "ProxMan · Disconnected",
                ContextMenuStrip = menu,
                Visible = true
            };
            _trayIcon.DoubleClick += (_, _) => Dispatcher.Invoke(RestoreFromTray);
            _trayIcon.MouseClick += (_, e) =>
            {
                if (e.Button == System.Windows.Forms.MouseButtons.Left)
                    Dispatcher.Invoke(RestoreFromTray);
            };

            // Share this SINGLE tray icon with NotificationService (eliminates duplicate icon!)
            App.Notifications.AttachTrayIcon(_trayIcon);
        }
        catch { }
    }

    public void RestoreFromTray()
    {
        ShowInTaskbar = true;
        Show();
        WindowState = WindowState.Normal;
        Activate();
    }

    private void Minimize_Click(object sender, RoutedEventArgs e)
    {
        Hide();
        ShowInTaskbar = false;
    }

    private void Maximize_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        // Clicking X only hides to the System Tray; exit is strictly via Tray menu -> Exit.
        Hide();
        ShowInTaskbar = false;
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (!_exiting)
        {
            e.Cancel = true;
            Hide();
            ShowInTaskbar = false;
            return;
        }
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        if (!_exiting) _trayIcon?.Dispose();
        base.OnClosed(e);
    }
}
