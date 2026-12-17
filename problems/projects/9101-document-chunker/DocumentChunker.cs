public class DocumentChunker
{
    private readonly ITokenCounter _tokens;
    private readonly ChunkOptions _options;

    public DocumentChunker(ITokenCounter tokens, ChunkOptions options)
    {
        _tokens = tokens;
        _options = options;
    }

    /// <summary>Splits a document into chunks that are small enough to embed and still make sense on their own.</summary>
    public List<Chunk> Split(Document document)
    {
        throw new NotImplementedException();
    }
}
