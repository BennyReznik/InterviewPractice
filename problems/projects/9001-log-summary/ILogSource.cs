public interface ILogSource
{
    /// <summary>The lines of all servers, one server after the other, so they aren't in order of time.</summary>
    IEnumerable<string> ReadLines();
}
