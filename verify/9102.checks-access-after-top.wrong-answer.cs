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
        var vector = _embedder.Embed(question);
        return _store.All()
            .Select(c => (Chunk: c, Score: Cosine(vector, c.Vector)))
            .Where(x => x.Score >= _options.MinScore)
            .OrderByDescending(x => x.Score).ThenBy(x => x.Chunk.Id, StringComparer.Ordinal)
            .Take(_options.Top)
            .Where(x => MayRead(user, x.Chunk))
            .Select((x, i) => new Source(i + 1, x.Chunk, x.Score))
            .ToList();
    }

    private static bool MayRead(User user, IndexedChunk chunk) =>
        chunk.Groups.Count == 0 || chunk.Groups.Any(user.Groups.Contains);

    private static double Dot(float[] a, float[] b) => a.Zip(b, (x, y) => (double)x * y).Sum();

    private static double Cosine(float[] a, float[] b)
    {
        double lengths = Math.Sqrt(Dot(a, a)) * Math.Sqrt(Dot(b, b));
        return lengths == 0 ? 0 : Dot(a, b) / lengths;
    }
}
