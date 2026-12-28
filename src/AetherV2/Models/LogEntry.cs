namespace AetherV2.Models;

public enum LogLevel
{
    Info,
    Warn,
    Error,
    Success,
    Debug
}

public class LogEntry
{
    public DateTime Timestamp { get; set; } = DateTime.Now;
    public LogLevel Level { get; set; } = LogLevel.Info;
    public string Source { get; set; } = "APP";
    public string Message { get; set; } = string.Empty;

    public string TimeText => Timestamp.ToString("HH:mm:ss.fff");
    public string LevelText => Level.ToString().ToUpperInvariant();
}
