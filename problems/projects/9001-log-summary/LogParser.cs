public static class LogParser
{
    /// <summary>
    /// Reads one line, such as "2026-03-02T09:15:00 [ERROR] payments: Card declined".
    /// Returns false for a line that isn't a log entry, such as a blank line or part of a stack trace.
    /// </summary>
    public static bool TryParse(string line, out LogEntry entry)
    {
        entry = null;
        int open = line.IndexOf(" [");
        int close = line.IndexOf("] ");
        int colon = line.IndexOf(": ", Math.Max(close, 0));
        if (open < 0 || close < open || colon < 0) return false;
        if (!DateTime.TryParse(line[..open], out var time)) return false;
        if (!Enum.TryParse<LogLevel>(line[(open + 2)..close], ignoreCase: true, out var level)) return false;

        entry = new LogEntry(time, level, line[(close + 2)..colon], line[(colon + 2)..]);
        return true;
    }
}
