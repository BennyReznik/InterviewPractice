/// <summary>Top: how many sources to return at most. MinScore: the lowest score that counts as relevant.</summary>
public record SearchOptions(int Top, double MinScore);

public class DocumentSearch
{
    private readonly IChunkStore _store;
    private readonly IEmbedder _embedder;
    private readonly SearchOptions _options;

    public DocumentSearch(IChunkStore store, IEmbedder embedder, SearchOptions options)
    {
        _store = store;
        _embedder = embedder;
        _options = options;
    }

    /// <summary>The chunks closest to the question that this user may read, best first.</summary>
    public List<Source> Find(string question, User user)
    {
        throw new NotImplementedException();
    }
}
