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
        var chunks = new List<Chunk>();
        var current = new List<string>();
        foreach (var section in MarkdownReader.Read(document))
        {
            current = [];
            foreach (var paragraph in section.Paragraphs)
            {
                if (current.Count > 0 && !Fits([.. current, paragraph]))
                {
                    Save(section.Heading);
                    var last = current[^1];
                    current = _tokens.Count(last) <= _options.OverlapTokens && Fits([last, paragraph]) ? [last] : [];
                }
                current.Add(paragraph);
            }
            if (current.Count > 0) Save(section.Heading);
        }
        return chunks;

        void Save(string heading) => chunks.Add(new($"{document.Id}#{chunks.Count + 1}", heading, string.Join("\n\n", current)));
        bool Fits(List<string> paragraphs) => _tokens.Count(string.Join("\n\n", paragraphs)) <= _options.MaxTokens;
    }
}
