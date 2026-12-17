public class ErrorReport
{
    private readonly ILogSource _source;

    public ErrorReport(ILogSource source)
    {
        _source = source;
    }

    /// <summary>The errors of each service, for the morning report.</summary>
    public List<ServiceErrors> ByService()
    {
        var entries = new List<LogEntry>();
        foreach (var line in _source.ReadLines())
        {
            LogParser.TryParse(line, out var entry);
            if (entry.Level >= LogLevel.Error) entries.Add(entry);
        }
        return entries.GroupBy(e => e.Service.ToLower())
            .Select(g => new ServiceErrors(g.Key, g.Count(), g.OrderBy(e => e.Time).Last().Message))
            .OrderByDescending(s => s.Errors).ThenBy(s => s.Service).ToList();
    }
}
