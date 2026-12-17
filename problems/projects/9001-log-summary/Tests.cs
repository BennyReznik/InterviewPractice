public static class TaskTests
{
    public static List<ServiceErrors> Run(string[] lines) => new ErrorReport(new Source(lines)).ByService();

    class Source(string[] lines) : ILogSource
    {
        public IEnumerable<string> ReadLines() => lines;
    }
}
