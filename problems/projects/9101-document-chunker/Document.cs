/// <summary>An article from the help center. Text is Markdown: "# Heading" lines, and paragraphs with an empty line between them.</summary>
public record Document(string Id, string Title, string Text);

/// <summary>A piece of a document that is embedded and found on its own. Id is "{document id}#{number}", from 1.</summary>
public record Chunk(string Id, string Heading, string Text);

/// <summary>OverlapTokens: the longest paragraph that may be repeated at the start of the next chunk.</summary>
public record ChunkOptions(int MaxTokens, int OverlapTokens);
