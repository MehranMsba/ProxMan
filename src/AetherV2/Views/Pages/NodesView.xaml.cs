using System.Windows;
using System.Windows.Controls;
using AetherV2.Models;
using AetherV2.Services;

namespace AetherV2.Views.Pages;

public partial class NodesView : System.Windows.Controls.UserControl
{
    public event Action? DataChanged;

    private class SubRow
    {
        public Subscription Model { get; set; } = null!;
        public string Name => Model.Name;
        public int NodeCount => Model.NodeCount;
        public string UsedDisplay => Model.UsedDisplay;
        public string LastUpdatedDisplay => Model.LastUpdatedDisplay;
        public string LastStatus => Model.LastStatus;
        public string ChainLabel
        {
            get
            {
                if (string.IsNullOrEmpty(Model.AppliedChainId)) return "None";
                var c = App.Store.Config.Chains.FirstOrDefault(x => x.Id == Model.AppliedChainId);
                return c != null ? $"{(Model.SubscriptionAsEntry ? "Sub→" : "Chain→")}{c.Name}" : "Missing";
            }
        }
    }

    public NodesView()
    {
        InitializeComponent();
        App.Subscriptions.SubscriptionsChanged += () => Dispatcher.BeginInvoke(RefreshLists);
        RefreshLists();
    }

    public void RefreshLists()
    {
        try
        {
            ChkUpdateViaProxy.IsChecked = App.Store.Config.UpdateViaProxy;
            CmbSubChain.Items.Clear();
            CmbSubChain.Items.Add(new ComboBoxItem { Content = "(No Chain - Clear)", Tag = "" });
            foreach (var c in App.Store.Config.Chains.ToList())
            {
                CmbSubChain.Items.Add(new ComboBoxItem { Content = c.Name, Tag = c.Id });
            }
            CmbSubChain.SelectedIndex = 0;

            GridSubs.ItemsSource = App.Store.Config.Subscriptions
                .ToList()
                .Select(s => new SubRow { Model = s })
                .ToList();

            FilterNodes();
        }
        catch (Exception ex)
        {
            LogBus.Error("NODES", $"UI refresh error: {ex.Message}");
        }
    }

    private void FilterNodes()
    {
        var q = (TxtNodeSearch.Text ?? "").Trim();
        var nodes = App.Store.Config.Nodes.ToList().AsEnumerable();
        if (!string.IsNullOrEmpty(q))
        {
            nodes = nodes.Where(n =>
                n.Name.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                n.Server.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                n.DisplayProtocol.Contains(q, StringComparison.OrdinalIgnoreCase));
        }
        GridNodes.ItemsSource = nodes.ToList();
    }

    private void ChkUpdateViaProxy_Click(object sender, RoutedEventArgs e)
    {
        App.Store.Config.UpdateViaProxy = ChkUpdateViaProxy.IsChecked == true;
        App.Store.Save();
        LogBus.Info("SUB", $"Updates mode set to: {(App.Store.Config.UpdateViaProxy ? "VIA PROXY" : "DIRECT")}");
    }

    private async void AddSub_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var name = (TxtSubName.Text ?? "").Trim();
            var url = (TxtSubUrl.Text ?? "").Trim();
            if (string.IsNullOrEmpty(url))
            {
                System.Windows.MessageBox.Show("Please enter a subscription URL (e.g. https://example.com/sub).", "ProxMan", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            // If user accidentally pasted a raw proxy URI into Add Subscription, handle gracefully
            if (url.StartsWith("vless://", StringComparison.OrdinalIgnoreCase) ||
                url.StartsWith("vmess://", StringComparison.OrdinalIgnoreCase) ||
                url.StartsWith("trojan://", StringComparison.OrdinalIgnoreCase) ||
                url.StartsWith("ss://", StringComparison.OrdinalIgnoreCase) ||
                url.StartsWith("hysteria2://", StringComparison.OrdinalIgnoreCase) ||
                url.StartsWith("hy2://", StringComparison.OrdinalIgnoreCase) ||
                url.StartsWith("tuic://", StringComparison.OrdinalIgnoreCase))
            {
                ImportUri_Click(sender, e);
                return;
            }

            if (!Uri.TryCreate(url, UriKind.Absolute, out var parsedUri) ||
                (parsedUri.Scheme != "http" && parsedUri.Scheme != "https"))
            {
                System.Windows.MessageBox.Show("Please enter a valid http:// or https:// subscription URL.\nTo import a single node URI, click '+ Import URI'.", "ProxMan", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (string.IsNullOrEmpty(name)) name = $"Sub {App.Store.Config.Subscriptions.Count + 1}";

            var sub = new Subscription
            {
                Name = name,
                Url = url,
                Enabled = true,
                AutoUpdate = true,
                LastStatus = "Fetching..."
            };
            App.Store.Config.Subscriptions.Add(sub);
            App.Store.Save();
            TxtSubName.Clear();
            TxtSubUrl.Clear();

            BtnAddSub.IsEnabled = false;
            BtnAddSub.Content = "Fetching...";
            RefreshLists();

            var (ok, msg) = await App.Subscriptions.UpdateSubscriptionAsync(sub);
            if (!ok)
            {
                LogBus.Warn("SUB", $"Subscription '{sub.Name}' fetch issue: {msg}");
            }

            RefreshLists();
            DataChanged?.Invoke();
        }
        catch (Exception ex)
        {
            LogBus.Error("SUB", $"Failed to add subscription: {ex.Message}");
            System.Windows.MessageBox.Show($"Could not add subscription:\n{ex.Message}", "ProxMan", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            BtnAddSub.Content = "+ Add Subscription";
            BtnAddSub.IsEnabled = true;
        }
    }

    private void AddManualProxy_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new AetherV2.Views.Dialogs.AddProxyDialog { Owner = Window.GetWindow(this) };
        if (dlg.ShowDialog() == true && dlg.ResultNode != null)
        {
            App.Store.Config.Nodes.Add(dlg.ResultNode);
            App.Store.Save();
            LogBus.Success("NODES", $"Added manual {dlg.ResultNode.DisplayProtocol} node: {dlg.ResultNode.Name}");
            RefreshLists();
            DataChanged?.Invoke();
        }
    }

    private void ImportUri_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var raw = (TxtSubUrl.Text ?? "").Trim();
            if (string.IsNullOrEmpty(raw))
            {
                System.Windows.MessageBox.Show("Paste a vless://, vmess://, trojan://, ss://, hysteria2://, tuic://, or socks5:// URI into the URL box.", "ProxMan");
                return;
            }

            var parsed = SubscriptionParser.ParseContent(raw, "manual");
            if (parsed.Count == 0)
            {
                System.Windows.MessageBox.Show("Could not parse any valid proxy node from the provided text.", "ProxMan", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            App.Store.Config.Nodes.AddRange(parsed);
            App.Store.Save();
            TxtSubUrl.Clear();
            LogBus.Success("NODES", $"Imported {parsed.Count} manual proxy node(s).");
            RefreshLists();
            DataChanged?.Invoke();
        }
        catch (Exception ex)
        {
            LogBus.Error("NODES", $"Import URI error: {ex.Message}");
            System.Windows.MessageBox.Show($"Import failed:\n{ex.Message}", "ProxMan", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void UpdateAll_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            BtnUpdateAll.IsEnabled = false;
            BtnUpdateAll.Content = "Updating...";
            await App.Subscriptions.UpdateAllAsync();
            RefreshLists();
            DataChanged?.Invoke();
        }
        catch (Exception ex)
        {
            LogBus.Error("SUB", $"Update all error: {ex.Message}");
        }
        finally
        {
            BtnUpdateAll.Content = "↻ Update All Subs";
            BtnUpdateAll.IsEnabled = true;
        }
    }

    private async void UpdateSelectedSub_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (GridSubs.SelectedItem is SubRow row)
            {
                await App.Subscriptions.UpdateSubscriptionAsync(row.Model);
                RefreshLists();
                DataChanged?.Invoke();
            }
        }
        catch (Exception ex)
        {
            LogBus.Error("SUB", $"Update selected error: {ex.Message}");
        }
    }

    private void ApplyChainToSub_Click(object sender, RoutedEventArgs e)
    {
        if (GridSubs.SelectedItem is not SubRow row)
        {
            System.Windows.MessageBox.Show("Select a subscription first.", "ProxMan");
            return;
        }

        var chainId = (CmbSubChain.SelectedItem as ComboBoxItem)?.Tag?.ToString();
        row.Model.AppliedChainId = string.IsNullOrEmpty(chainId) ? null : chainId;
        row.Model.SubscriptionAsEntry = ChkSubAsEntry.IsChecked == true;
        App.Store.Save();

        LogBus.Success("SUB", string.IsNullOrEmpty(chainId)
            ? $"Cleared subscription-wide chain from '{row.Model.Name}'."
            : $"Applied chain across entire subscription '{row.Model.Name}' (Sub as Entry: {row.Model.SubscriptionAsEntry}).");

        RefreshLists();
        App.Core.RestartIfConnected();
        DataChanged?.Invoke();
    }

    private void ResetSubUsage_Click(object sender, RoutedEventArgs e)
    {
        if (GridSubs.SelectedItem is SubRow row)
        {
            row.Model.LocalUsedBytes = 0;
            foreach (var n in App.Store.Config.Nodes.Where(n => n.SubscriptionId == row.Model.Id))
            {
                n.UsedDownloadBytes = 0;
                n.UsedUploadBytes = 0;
            }
            App.Store.Save();
            LogBus.Info("SUB", $"Reset local usage counters for subscription '{row.Model.Name}'.");
            RefreshLists();
        }
    }

    private void ResetNodeUsage_Click(object sender, RoutedEventArgs e)
    {
        if (GridNodes.SelectedItem is ProxyNode node)
        {
            node.UsedDownloadBytes = 0;
            node.UsedUploadBytes = 0;
            App.Store.Save();
            LogBus.Info("NODES", $"Reset usage counter for node '{node.Name}'.");
            FilterNodes();
        }
    }

    private void DeleteSub_Click(object sender, RoutedEventArgs e)
    {
        if (GridSubs.SelectedItem is SubRow row)
        {
            App.Store.Config.Nodes.RemoveAll(n => n.SubscriptionId == row.Model.Id && !n.IsBuiltInTor);
            App.Store.Config.Subscriptions.Remove(row.Model);
            App.Store.Save();
            LogBus.Info("SUB", $"Deleted subscription '{row.Model.Name}'.");
            RefreshLists();
            DataChanged?.Invoke();
        }
    }

    private async void TestAllLatency_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var nodes = App.Store.Config.Nodes.Where(n => !n.IsBuiltInTor).ToList();
            if (nodes.Count == 0)
            {
                LogBus.Info("PING", "No remote nodes to probe.");
                return;
            }
            LogBus.Info("PING", $"Testing TCP latency for {nodes.Count} node(s)...");
            await LatencyTester.TestManyAsync(nodes, maxConcurrency: 12, timeoutMs: 2500);
            App.Store.Save();
            FilterNodes();
            LogBus.Success("PING", "Latency test completed.");
        }
        catch (Exception ex)
        {
            LogBus.Error("PING", $"Latency test error: {ex.Message}");
        }
    }

    private void UseSelectedNode_Click(object sender, RoutedEventArgs e)
    {
        if (GridNodes.SelectedItem is ProxyNode node)
        {
            App.Store.Config.ActiveMode = RoutingMode.SingleNode;
            App.Store.Config.ActiveNodeId = node.Id;
            App.Store.Save();
            LogBus.Success("NODES", $"Activated single node: {node.Name} ({node.DisplayProtocol})");
            App.Core.Connect();
            DataChanged?.Invoke();
        }
    }

    private void DeleteNode_Click(object sender, RoutedEventArgs e)
    {
        if (GridNodes.SelectedItem is ProxyNode node)
        {
            if (node.IsBuiltInTor)
            {
                System.Windows.MessageBox.Show("The built-in Tor Network node cannot be deleted. Manage it in the Tor Network tab.", "ProxMan");
                return;
            }
            App.Store.Config.Nodes.Remove(node);
            App.Store.Save();
            RefreshLists();
            DataChanged?.Invoke();
        }
    }

    private void GridSubs_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Delete)
        {
            e.Handled = true;
            DeleteSub_Click(sender, e);
        }
    }

    private void GridNodes_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Delete)
        {
            e.Handled = true;
            DeleteNode_Click(sender, e);
        }
    }

    private void GridNodes_DoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e) => UseSelectedNode_Click(sender, e);
    private void TxtNodeSearch_TextChanged(object sender, TextChangedEventArgs e) => FilterNodes();
}
