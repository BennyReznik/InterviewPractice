using System.Collections.Concurrent;
using System.Text;

namespace Practice;

/// <summary>
/// Writes log messages to one file per day in the work folder (work/logs/interview-practice-2026-12-02.log)
/// and deletes files older than two weeks. A background thread does the writing, so logging never slows a request.
/// </summary>
public sealed class FileLoggerProvider : ILoggerProvider
{
    const int KeepDays = 14;
    readonly string dir;
    readonly BlockingCollection<string> queue = new(boundedCapacity: 10_000);
    readonly Thread writer;

    public FileLoggerProvider(string workRoot)
    {
        dir = Directory.CreateDirectory(Path.Combine(workRoot, "logs")).FullName;
        DeleteOld();
        writer = new Thread(WriteLoop) { IsBackground = true, Name = "log writer" };
        writer.Start();
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Dispose(); // writes the last messages, such as "Stopping"
    }

    public string Folder => dir;

    /// <summary>Libraries log only warnings and errors: a line per request or tool call is noise next to the app's own messages.</summary>
    public static void QuietLibraries(ILoggingBuilder logging)
    {
        foreach (var library in new[] { "Microsoft", "System.Net.Http", "ModelContextProtocol" })
            logging.AddFilter(library, LogLevel.Warning);
    }

    public ILogger CreateLogger(string category) => new FileLogger(this, category);

    // Drops the message rather than block the app if the disk can't keep up, or once the app is closing.
    void Add(string line)
    {
        try { queue.TryAdd(line); }
        catch (InvalidOperationException) { }
    }

    void WriteLoop()
    {
        foreach (var line in queue.GetConsumingEnumerable())
        {
            try
            {
                var lines = new StringBuilder(line).AppendLine();
                while (queue.TryTake(out var more)) lines.AppendLine(more); // write what's waiting in one go
                File.AppendAllText(Path.Combine(dir, $"interview-practice-{DateTime.Now:yyyy-MM-dd}.log"), lines.ToString());
            }
            catch (IOException) { } // a locked or full disk must not stop the app
            catch (UnauthorizedAccessException) { }
        }
    }

    void DeleteOld()
    {
        foreach (var file in Directory.GetFiles(dir, "interview-practice-*.log"))
            if (File.GetLastWriteTime(file) < DateTime.Now.AddDays(-KeepDays))
                try { File.Delete(file); } catch (IOException) { }
    }

    public void Dispose()
    {
        if (queue.IsAddingCompleted) return;
        queue.CompleteAdding();
        writer.Join(TimeSpan.FromSeconds(2)); // write what's left when the app stops
    }

    sealed class FileLogger(FileLoggerProvider provider, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel level) => level != LogLevel.None;

        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(level)) return;
            var name = category.StartsWith("Practice.") ? category["Practice.".Length..] : category;
            var text = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {Short(level)} {name}: {formatter(state, exception)}";
            if (exception is not null) text += Environment.NewLine + exception;
            provider.Add(text);
        }

        static string Short(LogLevel level) => level switch
        {
            LogLevel.Trace => "TRACE", LogLevel.Debug => "DEBUG", LogLevel.Information => "INFO ",
            LogLevel.Warning => "WARN ", LogLevel.Error => "ERROR", _ => "CRIT "
        };
    }
}
