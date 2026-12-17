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
        throw new NotImplementedException();
    }
}
