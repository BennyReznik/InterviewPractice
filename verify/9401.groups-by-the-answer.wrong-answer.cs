public class EvalRunner
{
    private readonly ITicketSorter _sorter;

    public EvalRunner(ITicketSorter sorter)
    {
        _sorter = sorter;
    }

    /// <summary>Runs the feature on every case and scores the results.</summary>
    public EvalReport Run(List<EvalCase> cases)
    {
        var passed = new List<bool>();
        var failed = new List<string>();
        int errors = 0;
        foreach (var c in cases)
        {
            var ticket = TrySort(c.Text);
            if (ticket is null) errors++;
            bool ok = ticket is not null && ticket.Category == c.Category && Math.Abs(ticket.Priority - c.Priority) <= 1;
            passed.Add(ok);
            if (!ok) failed.Add(c.Id);
        }

        var categories = cases.Zip(passed)
            .GroupBy(x => TrySort(x.First.Text)?.Category ?? x.First.Category)
            .OrderBy(g => g.Key)
            .Select(g => new CategoryScore(g.Key, g.Count(), g.Count(x => x.Second)))
            .ToList();
        int total = cases.Count, count = passed.Count(p => p);
        decimal rate = total == 0 ? 0 : Math.Round((decimal)count / total, 4);
        return new(total, count, rate, errors, failed, categories);
    }

    private Ticket TrySort(string text)
    {
        try
        {
            return _sorter.Sort(text);
        }
        catch (Exception)
        {
            return null;
        }
    }
}
