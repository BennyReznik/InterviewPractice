public static class TaskTests
{
    public static List<Chunk> Run(Document document, ChunkOptions options) =>
        new DocumentChunker(new WordCounter(), options).Split(document);
}
