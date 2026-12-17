public record Section(string Heading, List<string> Paragraphs);

public static class MarkdownReader
{
    /// <summary>The document's sections in order. Text before the first heading gets the document's title as its heading.
    /// A heading with no text under it gives a section without paragraphs.</summary>
    public static List<Section> Read(Document document)
    {
        var sections = new List<Section> { new(document.Title, []) };
        foreach (var block in document.Text.Split("\n\n", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (block.StartsWith('#')) sections.Add(new(block.TrimStart('#').Trim(), []));
            else sections[^1].Paragraphs.Add(block);
        }
        return sections;
    }
}
