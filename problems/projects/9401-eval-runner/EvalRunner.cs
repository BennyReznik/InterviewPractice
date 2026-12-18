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
        throw new NotImplementedException();
    }
}
