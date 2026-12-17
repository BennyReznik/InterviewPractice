public enum LogLevel { Debug, Info, Warning, Error, Fatal }

public record LogEntry(DateTime Time, LogLevel Level, string Service, string Message);
