/// <summary>Number: what the model writes to cite this source, such as [1].</summary>
public record Source(int Number, IndexedChunk Chunk, double Score);

/// <summary>Where the result of your search goes: into the prompt, above the question.</summary>
public static class PromptBuilder
{
    public static string Build(string question, List<Source> sources)
    {
        if (sources.Count == 0) return null; // the assistant says it doesn't know, without calling the model
        var lines = sources.Select(s => $"[{s.Number}] {s.Chunk.Title}: {s.Chunk.Text}");
        return $"""
            Answer the question using only the sources below. Cite them like [1].
            If they don't hold the answer, say that you don't know.

            {string.Join("\n", lines)}

            Question: {question}
            """;
    }
}
