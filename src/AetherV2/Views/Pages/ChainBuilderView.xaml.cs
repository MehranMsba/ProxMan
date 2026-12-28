using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using AetherV2.Models;
using AetherV2.Services;

namespace AetherV2.Views.Pages;

public partial class ChainBuilderView : System.Windows.Controls.UserControl
{
    private ProxyChain? _currentChain;
    private bool _loading;

    // Drag state for visual graph nodes
    private FrameworkElement? _draggingEl;
    private ChainHop? _draggingHop;
    private System.Windows.Point _dragOffset;
    private System.Windows.Point _paletteDragStart;
    private ProxyNode? _paletteDragNode;

    public event Action? ChainChanged;

    private const double NodeWidth = 178;
    private const double NodeHeight = 96;

    public ChainBuilderView()
    {
        InitializeComponent();
        RefreshNodePalette();
    }

    public void RefreshNodePalette()
    {
        _loading = true;
        LstPalette.ItemsSource = App.Store.Config.Nodes.ToList();

        var prevId = _currentChain?.Id ?? App.Store.Config.ActiveChainId;
        CmbChains.Items.Clear();
        foreach (var c in App.Store.Config.Chains)
        {
            var item = new ComboBoxItem { Content = c.Name, Tag = c.Id };
            CmbChains.Items.Add(item);
            if (c.Id == prevId) CmbChains.SelectedItem = item;
        }

        if (CmbChains.SelectedIndex < 0 && CmbChains.Items.Count > 0)
            CmbChains.SelectedIndex = 0;

        _currentChain = (CmbChains.SelectedItem as ComboBoxItem)?.Tag is string id
            ? App.Store.Config.Chains.FirstOrDefault(c => c.Id == id)
            : App.Store.Config.Chains.FirstOrDefault();

        TxtChainName.Text = _currentChain?.Name ?? "";
        ChkAutoHeal.IsChecked = _currentChain?.AutoHealEnabled ?? true;
        _loading = false;

        RenderGraph();
    }

    private void RenderGraph()
    {
        GraphCanvas.Children.Clear();

        // Subtle background grid lines
        for (int x = 0; x < 1100; x += 36)
        {
            GraphCanvas.Children.Add(new Line
            {
                X1 = x, Y1 = 0, X2 = x, Y2 = 480,
                Stroke = new SolidColorBrush(System.Windows.Media.Color.FromArgb(18, 148, 163, 184)),
                StrokeThickness = 1
            });
        }
        for (int y = 0; y < 480; y += 36)
        {
            GraphCanvas.Children.Add(new Line
            {
                X1 = 0, Y1 = y, X2 = 1100, Y2 = y,
                Stroke = new SolidColorBrush(System.Windows.Media.Color.FromArgb(18, 148, 163, 184)),
                StrokeThickness = 1
            });
        }

        var hops = _currentChain?.Hops ?? new List<ChainHop>();
        TxtChainSummary.Text = _currentChain == null
            ? "GRAPHICAL ROUTE FLOW · Select or create a chain"
            : $"GRAPHICAL ROUTE FLOW · {_currentChain.Summary}";

        // Ensure sensible default positions
        for (int i = 0; i < hops.Count; i++)
        {
            if (hops[i].CanvasX <= 5 && hops[i].CanvasY <= 5)
            {
                hops[i].CanvasX = 240 + i * 225;
                hops[i].CanvasY = 175 + ((i % 2 == 0) ? -25 : 25);
            }
        }

        // Fixed anchor cards: Local App/TUN (Left) & Internet (Right)
        var startX = 30.0;
        var startY = 185.0;
        var endX = Math.Max(680.0, 260 + hops.Count * 225);
        var endY = 185.0;

        GraphCanvas.Width = Math.Max(1100, endX + 220);

        // Draw Bezier connections FIRST so cards sit on top
        var anchors = new List<(double OutX, double OutY, double InX, double InY)>();
        anchors.Add((startX + 150, startY + 38, startX, startY + 38));
        foreach (var h in hops)
        {
            anchors.Add((h.CanvasX + NodeWidth, h.CanvasY + NodeHeight / 2, h.CanvasX, h.CanvasY + NodeHeight / 2));
        }
        anchors.Add((endX + 150, endY + 38, endX, endY + 38));

        for (int i = 0; i < anchors.Count - 1; i++)
        {
            DrawBezierEdge(anchors[i].OutX, anchors[i].OutY, anchors[i + 1].InX, anchors[i + 1].InY, i);
        }

        // Render Local Anchor
        var localCard = CreateAnchorCard("LOCAL / TUN", App.Store.Config.TunEnabled ? "TUN + Mixed" : $"Mixed :{App.Store.Config.MixedPort}", "#10B981", "#0B2E22");
        Canvas.SetLeft(localCard, startX);
        Canvas.SetTop(localCard, startY);
        GraphCanvas.Children.Add(localCard);

        // Render Hop Nodes
        for (int i = 0; i < hops.Count; i++)
        {
            var hop = hops[i];
            var card = CreateHopCard(hop, i, hops.Count);
            Canvas.SetLeft(card, hop.CanvasX);
            Canvas.SetTop(card, hop.CanvasY);
            GraphCanvas.Children.Add(card);
        }

        // Render Internet Anchor (reflects end-to-end test status if tested!)
        var netAccent = !_endToEndTest.Tested ? "#38BDF8" : (_endToEndTest.Ok ? "#10B981" : "#F43F5E");
        var netBg = !_endToEndTest.Tested ? "#0C2D48" : (_endToEndTest.Ok ? "#0B2E22" : "#3B0E1D");
        var netCard = CreateAnchorCard("INTERNET", _endToEndTest.Label, netAccent, netBg);
        Canvas.SetLeft(netCard, endX);
        Canvas.SetTop(netCard, endY);
        GraphCanvas.Children.Add(netCard);
    }

    private void DrawBezierEdge(double x1, double y1, double x2, double y2, int index)
    {
        var dx = Math.Max(55, Math.Abs(x2 - x1) * 0.45);
        var pathFigure = new PathFigure { StartPoint = new System.Windows.Point(x1, y1) };
        pathFigure.Segments.Add(new BezierSegment(
            new System.Windows.Point(x1 + dx, y1),
            new System.Windows.Point(x2 - dx, y2),
            new System.Windows.Point(x2, y2),
            true));

        var geom = new PathGeometry();
        geom.Figures.Add(pathFigure);

        var edgeBrush = new LinearGradientBrush(
            System.Windows.Media.Color.FromRgb(56, 189, 248),
            System.Windows.Media.Color.FromRgb(129, 140, 248),
            0);

        var path = new System.Windows.Shapes.Path
        {
            Data = geom,
            Stroke = edgeBrush,
            StrokeThickness = 2.6,
            StrokeDashArray = new DoubleCollection { 6, 4 }
        };
        GraphCanvas.Children.Add(path);

        // Arrowhead dot at destination
        var dot = new Ellipse
        {
            Width = 9, Height = 9,
            Fill = new SolidColorBrush(System.Windows.Media.Color.FromRgb(56, 189, 248))
        };
        Canvas.SetLeft(dot, x2 - 4.5);
        Canvas.SetTop(dot, y2 - 4.5);
        GraphCanvas.Children.Add(dot);
    }

    private Border CreateAnchorCard(string title, string subtitle, string accentHex, string bgHex)
    {
        var accent = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(accentHex);
        var bg = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(bgHex);

        return new Border
        {
            Width = 150, Height = 76,
            CornerRadius = new CornerRadius(12),
            Background = new SolidColorBrush(bg),
            BorderBrush = new SolidColorBrush(accent),
            BorderThickness = new Thickness(1.5),
            Padding = new Thickness(12, 10, 12, 10),
            Child = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                Children =
                {
                    new TextBlock { Text = title, FontSize = 11.5, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(accent) },
                    new TextBlock { Text = subtitle, FontSize = 11, Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(203, 213, 225)), Margin = new Thickness(0, 4, 0, 0) }
                }
            }
        };
    }

    private readonly Dictionary<string, (bool Ok, string Label)> _hopTestResults = new();
    private (bool Tested, bool Ok, string Label) _endToEndTest = (false, false, "Target Destination");

    private Border CreateHopCard(ChainHop hop, int index, int total)
    {
        var node = App.Store.Config.Nodes.FirstOrDefault(n => n.Id == hop.NodeId);
        var isTor = hop.NodeId == ConfigStore.BuiltInTorNodeId || (node?.IsBuiltInTor ?? false);
        var hasTest = _hopTestResults.TryGetValue(hop.Id, out var testRes);
        var borderHex = hasTest
            ? (testRes.Ok ? "#10B981" : "#F43F5E")
            : (isTor ? "#A855F7" : (hop.AutoReplaced ? "#F59E0B" : "#38BDF8"));
        var borderCol = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(borderHex);

        var title = node?.Name ?? (string.IsNullOrWhiteSpace(hop.LastKnownName) ? "Missing Node" : hop.LastKnownName);
        var proto = isTor ? "TOR" : (node?.DisplayProtocol ?? "NODE");
        var ping = node?.LatencyDisplay ?? "--";

        var root = new StackPanel();

        // Top row: Hop badge + action buttons
        var topRow = new Grid();
        var badge = new Border
        {
            Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(45, borderCol.R, borderCol.G, borderCol.B)),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(6, 2, 6, 2),
            HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
            Child = new TextBlock
            {
                Text = $"HOP {index + 1} · {proto}",
                FontSize = 9.5,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(borderCol)
            }
        };
        topRow.Children.Add(badge);

        var actions = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, HorizontalAlignment = System.Windows.HorizontalAlignment.Right };
        if (index > 0)
        {
            var leftBtn = CreateMiniButton("◀", () => MoveHop(index, -1));
            actions.Children.Add(leftBtn);
        }
        if (index < total - 1)
        {
            var rightBtn = CreateMiniButton("▶", () => MoveHop(index, 1));
            actions.Children.Add(rightBtn);
        }
        actions.Children.Add(CreateMiniButton("✕", () => RemoveHop(index), isDanger: true));
        topRow.Children.Add(actions);

        root.Children.Add(topRow);
        root.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 12.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = System.Windows.Media.Brushes.White,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, 7, 0, 2)
        });

        root.Children.Add(new TextBlock
        {
            Text = hasTest
                ? (testRes.Ok ? $"✔ {testRes.Label}" : $"✖ {testRes.Label}")
                : (hop.AutoReplaced
                    ? "Auto-healed on sub update"
                    : $"{(isTor ? "127.0.0.1 Tor SOCKS" : node?.EndpointDisplay ?? "Disconnected")} · {ping}"),
            FontSize = 10,
            Foreground = hasTest
                ? new SolidColorBrush(testRes.Ok ? System.Windows.Media.Color.FromRgb(52, 211, 153) : System.Windows.Media.Color.FromRgb(251, 113, 133))
                : (hop.AutoReplaced
                    ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(251, 191, 36))
                    : new SolidColorBrush(System.Windows.Media.Color.FromRgb(148, 163, 184))),
            TextTrimming = TextTrimming.CharacterEllipsis
        });

        var card = new Border
        {
            Width = NodeWidth,
            Height = NodeHeight,
            CornerRadius = new CornerRadius(12),
            Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(17, 24, 39)),
            BorderBrush = new SolidColorBrush(borderCol),
            BorderThickness = new Thickness(1.5),
            Padding = new Thickness(11, 9, 11, 9),
            Cursor = System.Windows.Input.Cursors.SizeAll,
            Child = root,
            Effect = new DropShadowEffect { Color = borderCol, BlurRadius = 10, ShadowDepth = 0, Opacity = 0.22 }
        };

        // Drag-and-drop handlers
        card.MouseLeftButtonDown += (s, e) =>
        {
            _draggingEl = card;
            _draggingHop = hop;
            _dragOffset = e.GetPosition(card);
            card.CaptureMouse();
            e.Handled = true;
        };
        card.MouseMove += (s, e) =>
        {
            if (_draggingEl == card && _draggingHop != null && e.LeftButton == MouseButtonState.Pressed)
            {
                var pos = e.GetPosition(GraphCanvas);
                _draggingHop.CanvasX = Math.Max(10, pos.X - _dragOffset.X);
                _draggingHop.CanvasY = Math.Max(10, pos.Y - _dragOffset.Y);
                Canvas.SetLeft(card, _draggingHop.CanvasX);
                Canvas.SetTop(card, _draggingHop.CanvasY);
            }
        };
        card.MouseLeftButtonUp += (s, e) =>
        {
            if (_draggingEl == card)
            {
                card.ReleaseMouseCapture();
                _draggingEl = null;
                _draggingHop = null;
                App.Store.Save();
                RenderGraph(); // Redraw smooth Bezier curves at updated coordinates
            }
        };

        return card;
    }

    private static System.Windows.Controls.Button CreateMiniButton(string text, Action onClick, bool isDanger = false)
    {
        var btn = new System.Windows.Controls.Button
        {
            Content = text,
            Width = 19, Height = 19,
            FontSize = 9,
            Padding = new Thickness(0),
            Margin = new Thickness(2, 0, 0, 0),
            Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(25, 36, 58)),
            Foreground = isDanger
                ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(251, 113, 133))
                : new SolidColorBrush(System.Windows.Media.Color.FromRgb(148, 163, 184)),
            BorderThickness = new Thickness(0),
            Cursor = System.Windows.Input.Cursors.Hand
        };
        btn.Click += (_, e) => { e.Handled = true; onClick(); };
        return btn;
    }

    private void MoveHop(int index, int delta)
    {
        if (_currentChain == null) return;
        var target = index + delta;
        if (target < 0 || target >= _currentChain.Hops.Count) return;

        var hop = _currentChain.Hops[index];
        _currentChain.Hops.RemoveAt(index);
        _currentChain.Hops.Insert(target, hop);
        AutoLayoutInternal();
        App.Store.Save();
        RenderGraph();
        ChainChanged?.Invoke();
    }

    private void RemoveHop(int index)
    {
        if (_currentChain == null || index < 0 || index >= _currentChain.Hops.Count) return;
        _currentChain.Hops.RemoveAt(index);
        App.Store.Save();
        RenderGraph();
        ChainChanged?.Invoke();
    }

    private void AutoLayoutInternal()
    {
        if (_currentChain == null) return;
        for (int i = 0; i < _currentChain.Hops.Count; i++)
        {
            _currentChain.Hops[i].CanvasX = 240 + i * 225;
            _currentChain.Hops[i].CanvasY = 175 + ((i % 2 == 0) ? -20 : 20);
        }
    }

    private async void TestChain_Click(object sender, RoutedEventArgs e)
    {
        if (_currentChain == null || _currentChain.Hops.Count == 0)
        {
            System.Windows.MessageBox.Show("Add at least one hop to test.", "ProxMan");
            return;
        }

        BtnTestChain.IsEnabled = false;
        BtnTestChain.Content = "Testing...";
        _hopTestResults.Clear();
        _endToEndTest = (false, false, "Testing...");
        RenderGraph();

        try
        {
            // Step 1: Test reachability of every hop in order
            foreach (var hop in _currentChain.Hops.ToList())
            {
                var node = App.Store.Config.Nodes.FirstOrDefault(n => n.Id == hop.NodeId);
                if (node == null)
                {
                    _hopTestResults[hop.Id] = (false, "Missing node");
                    RenderGraph();
                    continue;
                }

                if (node.IsBuiltInTor || node.Protocol == ProxyProtocol.Tor)
                {
                    var torMs = await LatencyTester.TestTcpPingAsync(node, 1500);
                    _hopTestResults[hop.Id] = torMs > 0
                        ? (true, $"Tor local OK ({App.Tor.BootstrapProgress}%)")
                        : (false, "Tor not running");
                }
                else
                {
                    var ms = await LatencyTester.TestTcpPingAsync(node, 2500);
                    _hopTestResults[hop.Id] = ms > 0
                        ? (true, $"Reachable · {ms} ms")
                        : (false, "Timeout / Unreachable");
                }
                RenderGraph();
            }

            // Step 2: End-to-end HTTP probe against target URL through Mixed Port (if connected)
            var targetUrl = (TxtTestUrl.Text ?? "").Trim();
            if (string.IsNullOrEmpty(targetUrl)) targetUrl = "https://www.google.com/generate_204";

            if (App.Core.IsCoreProcessRunning)
            {
                try
                {
                    var handler = new System.Net.Http.HttpClientHandler
                    {
                        Proxy = new System.Net.WebProxy($"http://127.0.0.1:{App.Store.Config.MixedPort}"),
                        UseProxy = true,
                        ServerCertificateCustomValidationCallback = (_, _, _, _) => true
                    };
                    using var http = new System.Net.Http.HttpClient(handler) { Timeout = TimeSpan.FromSeconds(8) };
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    using var resp = await http.GetAsync(targetUrl);
                    sw.Stop();
                    _endToEndTest = (true, true, $"OK {(int)resp.StatusCode} · {sw.ElapsedMilliseconds} ms");
                    LogBus.Success("CHAIN-TEST", $"End-to-end check OK: {targetUrl} → HTTP {(int)resp.StatusCode} ({sw.ElapsedMilliseconds} ms)");
                }
                catch (Exception ex)
                {
                    _endToEndTest = (true, false, "End-to-end failed");
                    LogBus.Warn("CHAIN-TEST", $"End-to-end check failed ({targetUrl}): {ex.Message}");
                }
            }
            else
            {
                _endToEndTest = (true, false, "Connect to test E2E");
                LogBus.Info("CHAIN-TEST", "Hop TCP checks completed. Click 'Activate Chain' to run full end-to-end HTTP probe.");
            }
            RenderGraph();
        }
        finally
        {
            BtnTestChain.Content = "🔍 Test Chain";
            BtnTestChain.IsEnabled = true;
        }
    }

    private void AutoLayout_Click(object sender, RoutedEventArgs e)
    {
        AutoLayoutInternal();
        App.Store.Save();
        RenderGraph();
    }

    private void AppendHop_Click(object sender, RoutedEventArgs e)
    {
        if (_currentChain == null) return;
        if (LstPalette.SelectedItem is not ProxyNode node) return;

        var i = _currentChain.Hops.Count;
        _currentChain.Hops.Add(new ChainHop
        {
            NodeId = node.Id,
            FallbackSubscriptionId = node.SubscriptionId,
            LastKnownName = node.Name,
            LastKnownFingerprint = node.FingerprintKey,
            CanvasX = 240 + i * 225,
            CanvasY = 175 + ((i % 2 == 0) ? -20 : 20)
        });

        App.Store.Save();
        RenderGraph();
        ChainChanged?.Invoke();
        LogBus.Info("CHAIN", $"Added '{node.Name}' to chain '{_currentChain.Name}'.");
    }

    private void LstPalette_DoubleClick(object sender, MouseButtonEventArgs e) => AppendHop_Click(sender, e);

    private void LstPalette_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _paletteDragStart = e.GetPosition(LstPalette);
        _paletteDragNode = (e.OriginalSource as DependencyObject) != null
            ? FindAncestorDataContext<ProxyNode>(e.OriginalSource as DependencyObject)
            : null;
    }

    private void LstPalette_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _paletteDragNode == null)
            return;

        var current = e.GetPosition(LstPalette);
        if (Math.Abs(current.X - _paletteDragStart.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(current.Y - _paletteDragStart.Y) < SystemParameters.MinimumVerticalDragDistance)
            return;

        var node = _paletteDragNode;
        _paletteDragNode = null;
        var data = new System.Windows.DataObject("AetherV2.ProxyNode", node);
        DragDrop.DoDragDrop(LstPalette, data, System.Windows.DragDropEffects.Copy);
    }

    private void GraphCanvas_DragOver(object sender, System.Windows.DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent("AetherV2.ProxyNode")
            ? System.Windows.DragDropEffects.Copy
            : System.Windows.DragDropEffects.None;
        e.Handled = true;
    }

    private void GraphCanvas_Drop(object sender, System.Windows.DragEventArgs e)
    {
        if (_currentChain == null || !e.Data.GetDataPresent("AetherV2.ProxyNode"))
            return;

        if (e.Data.GetData("AetherV2.ProxyNode") is not ProxyNode node)
            return;

        var pos = e.GetPosition(GraphCanvas);
        var x = Math.Max(180, pos.X - NodeWidth / 2);
        var y = Math.Max(16, pos.Y - NodeHeight / 2);

        _currentChain.Hops.Add(new ChainHop
        {
            NodeId = node.Id,
            FallbackSubscriptionId = node.SubscriptionId,
            LastKnownName = node.Name,
            LastKnownFingerprint = node.FingerprintKey,
            CanvasX = x,
            CanvasY = y
        });

        App.Store.Save();
        RenderGraph();
        ChainChanged?.Invoke();
        LogBus.Success("CHAIN", $"Dropped '{node.Name}' into chain '{_currentChain.Name}'.");
        e.Handled = true;
    }

    private static T? FindAncestorDataContext<T>(DependencyObject? current) where T : class
    {
        while (current != null)
        {
            if (current is FrameworkElement fe && fe.DataContext is T match)
                return match;
            current = VisualTreeHelper.GetParent(current);
        }
        return null;
    }

    private void NewChain_Click(object sender, RoutedEventArgs e)
    {
        var chain = new ProxyChain
        {
            Name = $"Chain {App.Store.Config.Chains.Count + 1}",
            AutoHealEnabled = true
        };
        App.Store.Config.Chains.Add(chain);
        _currentChain = chain;
        App.Store.Save();
        RefreshNodePalette();
        ChainChanged?.Invoke();
    }

    private void DeleteChain_Click(object sender, RoutedEventArgs e)
    {
        if (_currentChain == null) return;
        App.Store.Config.Chains.Remove(_currentChain);
        if (App.Store.Config.ActiveChainId == _currentChain.Id)
            App.Store.Config.ActiveChainId = App.Store.Config.Chains.FirstOrDefault()?.Id;
        _currentChain = App.Store.Config.Chains.FirstOrDefault();
        App.Store.Save();
        RefreshNodePalette();
        ChainChanged?.Invoke();
    }

    private void CmbChains_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        if (CmbChains.SelectedItem is ComboBoxItem item && item.Tag is string id)
        {
            _currentChain = App.Store.Config.Chains.FirstOrDefault(c => c.Id == id);
            _loading = true;
            TxtChainName.Text = _currentChain?.Name ?? "";
            ChkAutoHeal.IsChecked = _currentChain?.AutoHealEnabled ?? true;
            _loading = false;
            RenderGraph();
        }
    }

    private void TxtChainName_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_loading || _currentChain == null) return;
        _currentChain.Name = TxtChainName.Text;
        App.Store.Save();
        if (CmbChains.SelectedItem is ComboBoxItem item) item.Content = _currentChain.Name;
        ChainChanged?.Invoke();
    }

    private void RenameChain_Click(object sender, RoutedEventArgs e)
    {
        if (_currentChain == null) return;
        var newName = (TxtChainName.Text ?? "").Trim();
        if (string.IsNullOrEmpty(newName)) return;
        _currentChain.Name = newName;
        App.Store.Save();
        RefreshNodePalette();
        ChainChanged?.Invoke();
        LogBus.Success("CHAIN", $"Renamed chain to '{newName}'.");
    }

    private void ChkAutoHeal_Click(object sender, RoutedEventArgs e)
    {
        if (_currentChain == null) return;
        _currentChain.AutoHealEnabled = ChkAutoHeal.IsChecked == true;
        App.Store.Save();
    }

    private void ActivateChain_Click(object sender, RoutedEventArgs e)
    {
        if (_currentChain == null) return;
        if (_currentChain.Hops.Count == 0)
        {
            System.Windows.MessageBox.Show("Add at least one proxy node to the chain before activating it.", "ProxMan");
            return;
        }
        App.Store.Config.ActiveMode = RoutingMode.Chain;
        App.Store.Config.ActiveChainId = _currentChain.Id;
        App.Store.Save();
        LogBus.Success("CHAIN", $"Activated chain '{_currentChain.Name}' ({_currentChain.Hops.Count} hop(s)) · TUN {(App.Store.Config.TunEnabled ? "ON" : "OFF")}");
        App.Core.Connect();
        ChainChanged?.Invoke();
    }
}
