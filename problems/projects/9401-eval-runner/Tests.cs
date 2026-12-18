/// <summary>What the scripted feature does for one message: a ticket, nothing (null category), or an error.</summary>
public record Answer(string Text, Category? Category, int Priority, string Error);

public static class TaskTests
{
    public static EvalReport Run(List<EvalCase> cases, Answer[] answers) => new EvalRunner(new Sorter(answers)).Run(cases);

    class Sorter(Answer[] answers) : ITicketSorter
    {
        public Ticket Sort(string customerText)
        {
            var a = answers.FirstOrDefault(x => x.Text == customerText) ?? throw new InvalidOperationException($"The test has no answer for \"{customerText}\".");
            if (a.Error is not null) throw new TimeoutException(a.Error);
            return a.Category is { } c ? new(c, a.Priority) : null;
        }
    }
}
