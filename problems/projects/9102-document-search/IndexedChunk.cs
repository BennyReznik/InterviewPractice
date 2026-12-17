/// <summary>A chunk in the index, with the embedding that was saved for its text.
/// Groups: who may read it. An empty list means everyone.</summary>
public record IndexedChunk(string Id, string Title, string Text, List<string> Groups, float[] Vector);

public interface IChunkStore
{
    IReadOnlyList<IndexedChunk> All();
}

public record User(string Id, List<string> Groups);
