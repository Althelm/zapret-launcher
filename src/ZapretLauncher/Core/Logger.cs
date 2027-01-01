using System.Collections.ObjectModel;
using System.IO;

namespace ZapretLauncher.Core;

public enum LogSeverity { Info, Ok, Warn, Error }

/// <summary>
/// File logger + in-memory log used by the Logs page.
/// </summary>
public static class Logger
{
    public class Entry
    {
        public DateTime Time { get; set; }
        public LogSeverity Severity { get; set; }
        public string Tag { get; set; } = "";
        public string Message { get; set; } = "";
        public string TimeText => Time.ToString("HH:mm:ss");
    }

    private static readonly object _lock = new();
    private static readonly List<Entry> _backlog = new();

    public static ObservableCollection<Entry> Entries { get; } = new();

    public static event Action<Entry>? Added;

    public static void Info(string tag, string msg) => Add(LogSeverity.Info, tag, msg);
    public static void Ok(string tag, string msg) => Add(LogSeverity.Ok, tag, msg);
    public static void Warn(string tag, string msg) => Add(LogSeverity.Warn, tag, msg);
    public static void Error(string tag, string msg) => Add(LogSeverity.Error, tag, msg);
    public static void Error(string tag, Exception ex) => Add(LogSeverity.Error, tag, ex.Message);

    public static void Add(LogSeverity sev, string tag, string msg)
    {
        var e = new Entry { Time = DateTime.Now, Severity = sev, Tag = tag, Message = msg };
        lock (_lock)
        {
            _backlog.Add(e);
            if (_backlog.Count > 5000) _backlog.RemoveRange(0, 1000);
        }
        try { File.AppendAllText(Paths.LogFile, $"{e.Time:yyyy-MM-dd HH:mm:ss} [{e.Severity.ToString().ToUpperInvariant()}] [{tag}] {msg}{Environment.NewLine}"); }
        catch { /* logging must never throw */ }

        try
        {
            if (System.Windows.Application.Current != null &&
                System.Windows.Application.Current.Dispatcher.CheckAccess())
            {
                Entries.Insert(0, e);
                while (Entries.Count > 1000) Entries.RemoveAt(Entries.Count - 1);
            }
            else if (System.Windows.Application.Current != null)
            {
                System.Windows.Application.Current.Dispatcher.BeginInvoke(() =>
                {
                    Entries.Insert(0, e);
                    while (Entries.Count > 1000) Entries.RemoveAt(Entries.Count - 1);
                });
            }
        }
        catch { }
        Added?.Invoke(e);
    }

    public static IReadOnlyList<Entry> Backlog { get { lock (_lock) return _backlog.ToList(); } }

    public static void Clear() { lock (_lock) Entries.Clear(); }
}
