using System.Windows;
using System.Windows.Controls;
using AetherV2.Models;
using AetherV2.Services;

namespace AetherV2.Views.Pages;

public partial class TorView : System.Windows.Controls.UserControl
{
    public TorView()
    {
        InitializeComponent();
        App.Tor.StatusChanged += (running, pct, status) =>
        {
            Dispatcher.BeginInvoke(() =>
            {
                TxtTorBadge.Text = running ? $"● {status.ToUpperInvariant()}" : "● STOPPED";
                TorProgress.Value = pct;
                BtnTorToggle.Content = running ? "■ Stop Tor" : "🧅 Start Tor";
            });
        };

        foreach (var (code, name) in TorSettings.ExitCountries)
        {
            CmbExitCountry.Items.Add(new ComboBoxItem { Content = name, Tag = code });
        }

        LoadSettings();
    }

    public void LoadSettings()
    {
        var tor = App.Store.Config.Tor;
        TxtTorSocksPort.Text = tor.SocksPort.ToString();
        TxtTorControlPort.Text = tor.ControlPort.ToString();
        TxtExcludeNodes.Text = tor.ExcludeNodes;
        ChkStrictExit.IsChecked = tor.StrictExitNodes;
        ChkUseBridges.IsChecked = tor.UseBridges;
        ChkAutoBridgeDetect.IsChecked = tor.BridgesRequiredAutoDetect;
        TxtBridges.Text = tor.CustomBridges;

        foreach (ComboBoxItem item in CmbExitCountry.Items)
        {
            if (string.Equals(item.Tag?.ToString(), tor.ExitCountryCode, StringComparison.OrdinalIgnoreCase))
            {
                CmbExitCountry.SelectedItem = item;
                break;
            }
        }
        if (CmbExitCountry.SelectedIndex < 0) CmbExitCountry.SelectedIndex = 0;

        foreach (ComboBoxItem item in CmbBridgeType.Items)
        {
            if (string.Equals(item.Tag?.ToString(), tor.BridgeType, StringComparison.OrdinalIgnoreCase))
            {
                CmbBridgeType.SelectedItem = item;
                break;
            }
        }
        if (CmbBridgeType.SelectedIndex < 0) CmbBridgeType.SelectedIndex = 0;

        TxtTorDetail.Text = $"SOCKS5 endpoint: 127.0.0.1:{tor.SocksPort} · Control Port: {tor.ControlPort}";
        TxtTorrcPreview.Text = App.Tor.GenerateTorrcContent(tor);
        BtnTorToggle.Content = App.Tor.IsRunning ? "■ Stop Tor" : "🧅 Start Tor";
    }

    private void SaveFromUi()
    {
        var tor = App.Store.Config.Tor;
        if (int.TryParse(TxtTorSocksPort.Text, out var sp) && sp is > 0 and < 65536) tor.SocksPort = sp;
        if (int.TryParse(TxtTorControlPort.Text, out var cp) && cp is > 0 and < 65536) tor.ControlPort = cp;
        tor.ExitCountryCode = (CmbExitCountry.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "";
        tor.StrictExitNodes = ChkStrictExit.IsChecked == true;
        tor.ExcludeNodes = TxtExcludeNodes.Text.Trim();
        tor.UseBridges = ChkUseBridges.IsChecked == true;
        tor.BridgesRequiredAutoDetect = ChkAutoBridgeDetect.IsChecked == true;
        tor.BridgeType = (CmbBridgeType.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "obfs4";
        tor.CustomBridges = TxtBridges.Text;

        App.Store.Save();
        TxtTorDetail.Text = $"SOCKS5 endpoint: 127.0.0.1:{tor.SocksPort} · Control Port: {tor.ControlPort}";
        TxtTorrcPreview.Text = App.Tor.GenerateTorrcContent(tor);
        LogBus.Success("TOR", $"Tor settings saved (Exit: {(tor.ExitCountryCode == "" ? "Auto" : tor.ExitCountryCode.ToUpper())}, Bridges: {(tor.UseBridges ? "ON" : "OFF")}).");
    }

    private void SaveTor_Click(object sender, RoutedEventArgs e)
    {
        SaveFromUi();
        if (App.Tor.IsRunning) App.Tor.Restart();
    }

    private void BtnTorToggle_Click(object sender, RoutedEventArgs e)
    {
        SaveFromUi();
        if (App.Tor.IsRunning) App.Tor.Stop();
        else App.Tor.Start();
    }

    private void BtnTorRestart_Click(object sender, RoutedEventArgs e)
    {
        SaveFromUi();
        App.Tor.Restart();
    }
}
