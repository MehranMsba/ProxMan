using System.ComponentModel;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using AetherV2.Models;
using AetherV2.Services;

namespace AetherV2.Views.Pages;

public partial class LogsView : System.Windows.Controls.UserControl
{
    private readonly ICollectionView _view;

    public LogsView()
    {
        InitializeComponent();
        _view = CollectionViewSource.GetDefaultView(LogBus.Entries);
        _view.Filter = FilterEntry;
        GridLogs.ItemsSource = _view;

        LogBus.LogAdded += _ => ScrollToBottom();
        IsVisibleChanged += (_, _) => { if (IsVisible) ScrollToBottom(); };
        Loaded += (_, _) => ScrollToBottom();
    }

    private void ScrollToBottom()
    {
        if (ChkAutoScroll.IsChecked != true) return;
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, () =>
        {
            if (GridLogs.Items.Count > 0)
                GridLogs.ScrollIntoView(GridLogs.Items[^1]);
        });
    }

    private bool FilterEntry(object obj)
    {
        if (obj is not LogEntry entry) return false;

        var selectedLevel = (CmbLevel.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "IMPORTANT";
        if (selectedLevel == "IMPORTANT")
        {
            if (entry.Level == LogLevel.Debug) return false;
        }
        else if (selectedLevel != "ALL" && !string.Equals(entry.Level.ToString(), selectedLevel, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var search = (TxtSearch.Text ?? "").Trim();
        if (!string.IsNullOrEmpty(search))
        {
            return entry.Message.Contains(search, StringComparison.OrdinalIgnoreCase)
                   || entry.Source.Contains(search, StringComparison.OrdinalIgnoreCase);
        }

        return true;
    }

    private void Filter_Changed(object sender, EventArgs e) => _view?.Refresh();

    private void CopyAll_Click(object sender, RoutedEventArgs e)
    {
        var sb = new StringBuilder();
        foreach (LogEntry entry in _view)
        {
            sb.AppendLine($"[{entry.TimeText}] [{entry.LevelText}] [{entry.Source}] {entry.Message}");
        }
        System.Windows.Clipboard.SetText(sb.ToString());
        LogBus.Info("LOGS", "Copied filtered logs to clipboard.");
    }

    private void Clear_Click(object sender, RoutedEventArgs e) => LogBus.Clear();
}
