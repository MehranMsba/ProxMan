using System.Windows;
using System.Windows.Controls;
using AetherV2.Models;

namespace AetherV2.Views.Dialogs;

public partial class AddProxyDialog : Window
{
    public ProxyNode? ResultNode { get; private set; }

    public AddProxyDialog()
    {
        InitializeComponent();
    }

    private void CmbProtocol_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (PnlSshKey == null || TxtPort == null) return;
        var tag = (CmbProtocol.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "Socks5";
        PnlSshKey.Visibility = tag == "Ssh" ? Visibility.Visible : Visibility.Collapsed;
        TxtPort.Text = tag switch
        {
            "Ssh" => "22",
            "Http" => "8080",
            _ => "1080"
        };
    }

    private void BrowseKey_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Select SSH Private Key",
            Filter = "All files (*.*)|*.*"
        };
        if (dlg.ShowDialog() == true)
            TxtKeyPath.Text = dlg.FileName;
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var server = (TxtServer.Text ?? "").Trim();
        if (string.IsNullOrEmpty(server))
        {
            System.Windows.MessageBox.Show("Please enter a server IP or hostname.", "ProxMan");
            return;
        }
        if (!int.TryParse(TxtPort.Text, out var port) || port <= 0 || port > 65535)
        {
            System.Windows.MessageBox.Show("Please enter a valid port (1–65535).", "ProxMan");
            return;
        }

        var tag = (CmbProtocol.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "Socks5";
        var proto = tag switch
        {
            "Ssh" => ProxyProtocol.Ssh,
            "Http" => ProxyProtocol.Http,
            _ => ProxyProtocol.Socks5
        };

        var name = (TxtName.Text ?? "").Trim();
        if (string.IsNullOrEmpty(name)) name = $"{proto} {server}:{port}";

        ResultNode = new ProxyNode
        {
            SubscriptionId = "manual",
            Protocol = proto,
            Name = name,
            Server = server,
            Port = port,
            Username = string.IsNullOrWhiteSpace(TxtUser.Text) ? null : TxtUser.Text.Trim(),
            Password = string.IsNullOrEmpty(TxtPass.Password) ? null : TxtPass.Password,
            PrivateKeyPath = proto == ProxyProtocol.Ssh && !string.IsNullOrWhiteSpace(TxtKeyPath.Text)
                ? TxtKeyPath.Text.Trim()
                : null
        };

        DialogResult = true;
        Close();
    }

    private void TitleBar_MouseDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.LeftButton == System.Windows.Input.MouseButtonState.Pressed)
            DragMove();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
