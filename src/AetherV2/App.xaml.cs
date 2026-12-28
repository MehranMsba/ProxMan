using System.IO;
using System.Security.Principal;
using System.Windows;
using System.Windows.Threading;
using AetherV2.Services;

namespace AetherV2;

public partial class App : System.Windows.Application
{
    public static ConfigStore Store { get; private set; } = null!;
    public static SubscriptionService Subscriptions { get; private set; } = null!;
    public static TorManager Tor { get; private set; } = null!;
    public static CoreManager Core { get; private set; } = null!;
    public static CoreDownloader Downloader { get; private set; } = null!;
    public static IranDomainsService IranDomains { get; private set; } = null!;
    public static NotificationService Notifications { get; private set; } = null!;
    public static bool IsElevated { get; private set; }

    private const string InstanceMutexName = "ProxMan_SingleInstance_Mutex";
    private const string RestoreEventName = "ProxMan_Restore_Event";
    private Mutex? _instanceMutex;
    private EventWaitHandle? _restoreEvent;
    private CancellationTokenSource? _restoreCts;

    protected override void OnStartup(StartupEventArgs e)
    {
        // Enforce single instance: if already running, bring the existing window to front and exit!
        _instanceMutex = new Mutex(true, InstanceMutexName, out var isFirstInstance);
        if (!isFirstInstance)
        {
            try
            {
                using var existingEvent = EventWaitHandle.OpenExisting(RestoreEventName);
                existingEvent.Set();
            }
            catch { }
            Shutdown();
            return;
        }

        _restoreEvent = new EventWaitHandle(false, EventResetMode.AutoReset, RestoreEventName);
        base.OnStartup(e);

        // Global crash guards so unexpected network/UI errors log cleanly instead of closing the app
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;

        IsElevated = CheckIsAdmin();
        Store = new ConfigStore();
        Store.Load();

        Tor = new TorManager(Store);
        Core = new CoreManager(Store, Tor);
        Subscriptions = new SubscriptionService(Store);
        Downloader = new CoreDownloader(Store);
        IranDomains = new IranDomainsService(Store);
        Notifications = new NotificationService();

        IranDomains.StartAutoUpdate();
        // Check sing-box & Tor versions asynchronously on startup (never slows app launch!)
        Task.Run(async () =>
        {
            await Task.Delay(3500);
            try { await Downloader.CheckForUpdatesAsync(); } catch { }
        });

        LogBus.Info("APP", $"ProxMan v2.3.0 started · Elevated Admin: {(IsElevated ? "YES" : "NO")}");
        LogBus.Info("APP", $"Mixed Port: {Store.Config.MixedPort} · Iran Direct: {(Store.Config.IranDirectEnabled ? "ON" : "OFF")} · Auto-Update: every {Store.Config.SubscriptionUpdateIntervalHours}h");

        Subscriptions.RestartAutoUpdateTimer();

        var win = new MainWindow();
        MainWindow = win;
        win.Show();

        // Listen for restore signal from any attempted second launch
        _restoreCts = new CancellationTokenSource();
        var ct = _restoreCts.Token;
        Task.Run(() =>
        {
            while (!ct.IsCancellationRequested && _restoreEvent != null)
            {
                if (_restoreEvent.WaitOne(500))
                {
                    Dispatcher.BeginInvoke(() => win.RestoreFromTray());
                }
            }
        }, ct);

        if (Store.Config.AutoConnectOnStartup)
        {
            Core.Connect();
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try
        {
            _restoreCts?.Cancel();
            _restoreEvent?.Dispose();
            _instanceMutex?.ReleaseMutex();
            _instanceMutex?.Dispose();
            Subscriptions?.Stop();
            IranDomains?.Stop();
            Notifications?.Dispose();
            Core?.Disconnect();
            Tor?.Stop();
            Store?.Save();
        }
        catch { }

        base.OnExit(e);
    }

    private static void WriteCrashLog(string source, Exception? ex)
    {
        try
        {
            var dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data");
            Directory.CreateDirectory(dir);
            var line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [{source}] {ex}\n\n";
            File.AppendAllText(Path.Combine(dir, "crash.log"), line);
        }
        catch { }
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        WriteCrashLog("UI", e.Exception);
        LogBus.Error("ERROR", $"Unexpected UI error: {e.Exception.Message}");
        System.Windows.MessageBox.Show(
            $"An unexpected error occurred:\n{e.Exception.Message}\n\nDetails were saved to data/crash.log.",
            "ProxMan", MessageBoxButton.OK, MessageBoxImage.Warning);
        e.Handled = true;
    }

    private void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        WriteCrashLog("DOMAIN", e.ExceptionObject as Exception);
    }

    private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        WriteCrashLog("TASK", e.Exception);
        LogBus.Warn("TASK", $"Background task warning: {e.Exception.GetBaseException().Message}");
        e.SetObserved();
    }

    private static bool CheckIsAdmin()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }
}
