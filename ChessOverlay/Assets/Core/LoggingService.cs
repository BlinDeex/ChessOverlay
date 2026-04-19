using System.Collections.ObjectModel;
using System.Text;
using System.Windows;

namespace ChessOverlay.Assets.Core;

public enum LogSeverity
{
    Debug = 0,
    Info = 1,
    Warning = 2,
    Error = 3
}

public record LogEntry(DateTime Timestamp, LogSeverity Severity, string Category, string Message)
{
    public override string ToString() =>
        $"[{Timestamp:HH:mm:ss.fff}] [{Severity.ToString().ToUpper(),-7}] [{Category}] {Message}";
}

/// <summary>
/// Thread-safe singleton logging service. Buffers entries in memory, filters by
/// minimum severity, and fires an event on every accepted entry so the UI can
/// update. Also mirrors to Console for Visual Studio output window.
/// </summary>
public sealed class LoggingService
{
    private const int MaxEntries = 2000;

    public static LoggingService Instance { get; } = new();

    private readonly object _lock = new();
    private readonly ObservableCollection<LogEntry> _entries = [];

    public LogSeverity MinimumSeverity { get; set; } = LogSeverity.Info;
    public ObservableCollection<LogEntry> Entries => _entries;

    public event Action<LogEntry>? EntryAdded;
    public event Action? Cleared;

    private LoggingService() { }

    public void Log(LogSeverity severity, string category, string message)
    {
        if (severity < MinimumSeverity) return;

        LogEntry entry = new(DateTime.Now, severity, category, message);

        // Console mirror — keeps existing debugger workflow alive
        Console.WriteLine(entry.ToString());

        // ObservableCollection must be mutated on the UI thread
        Application.Current?.Dispatcher.InvokeAsync(() =>
        {
            lock (_lock)
            {
                _entries.Add(entry);
                while (_entries.Count > MaxEntries)
                    _entries.RemoveAt(0);
            }
            EntryAdded?.Invoke(entry);
        });
    }

    public void Debug(string category, string message) => Log(LogSeverity.Debug, category, message);
    public void Info(string category, string message) => Log(LogSeverity.Info, category, message);
    public void Warn(string category, string message) => Log(LogSeverity.Warning, category, message);
    public void Error(string category, string message) => Log(LogSeverity.Error, category, message);

    public string DumpAll()
    {
        lock (_lock)
        {
            StringBuilder sb = new();
            foreach (LogEntry e in _entries)
                sb.AppendLine(e.ToString());
            return sb.ToString();
        }
    }

    public void Clear()
    {
        lock (_lock) _entries.Clear();
        Cleared?.Invoke();
    }
}