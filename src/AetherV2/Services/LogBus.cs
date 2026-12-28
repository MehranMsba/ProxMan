using System.Collections.ObjectModel;
using System.Windows;
using AetherV2.Models;

namespace AetherV2.Services;

public static class LogBus
{
    private const int MaxEntries = 2500;
    private static readonly object LockObj = new();

    public static ObservableCollection<LogEntry> Entries { get; } = new();
    public static event Action<LogEntry>? LogAdded;

    public static void Info(string source, string message) => Write(LogLevel.Info, source, message);
    public static void Warn(string source, string message) => Write(LogLevel.Warn, source, message);
    public static void Error(string source, string message) => Write(LogLevel.Error, source, message);
    public static void Success(string source, string message) => Write(LogLevel.Success, source, message);
    public static void Debug(string source, string message) => Write(LogLevel.Debug, source, message);

    public static void Write(LogLevel level, string source, string message)
    {
        var entry = new LogEntry
        {
            Timestamp = DateTime.Now,
            Level = level,
            Source = source,
            Message = message
        };

        void Append()
        {
            lock (LockObj)
            {
                Entries.Add(entry);
                while (Entries.Count > MaxEntries)
                    Entries.RemoveAt(0);
            }
            LogAdded?.Invoke(entry);
        }

        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher != null && !dispatcher.CheckAccess())
            dispatcher.BeginInvoke(Append);
        else
            Append();
    }

    public static void Clear()
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        void DoClear()
        {
            lock (LockObj)
            {
                Entries.Clear();
            }
        }

        if (dispatcher != null && !dispatcher.CheckAccess())
            dispatcher.Invoke(DoClear);
        else
            DoClear();
    }
}
