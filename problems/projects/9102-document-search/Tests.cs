public record HelpChunk(string Id, string Title, string Text, List<string> Groups);
public record Found(int Number, string Id, double Score);

public static class TaskTests
{
    public static List<Found> Run(string question, User user, HelpChunk[] chunks, SearchOptions options)
    {
        var model = new TopicEmbedder();
        var index = chunks.Select(c => new IndexedChunk(c.Id, c.Title, c.Text, c.Groups ?? [], model.Embed(c.Text))).ToList();
        var sources = new DocumentSearch(new Store(index), new PaidEmbedder(model), options).Find(question, user);
        return sources.Select(s => double.IsNaN(s.Score)
            ? throw new InvalidOperationException($"The score of {s.Chunk.Id} is NaN (0 divided by 0).")
            : new Found(s.Number, s.Chunk.Id, Math.Round(s.Score, 4))).ToList();
    }

    class Store(List<IndexedChunk> chunks) : IChunkStore
    {
        public IReadOnlyList<IndexedChunk> All() => chunks;
    }

    class PaidEmbedder(IEmbedder model) : IEmbedder
    {
        private bool _called;

        public float[] Embed(string text)
        {
            if (_called) throw new InvalidOperationException("Embed was called more than once in one search.");
            _called = true;
            return model.Embed(text);
        }
    }
}
