public interface ITokenCounter
{
    int Count(string text);
}

/// <summary>Counts words, to keep the numbers easy to check. A real tokenizer also splits words, so it counts more.</summary>
public class WordCounter : ITokenCounter
{
    public int Count(string text) => text.Split([' ', '\n'], StringSplitOptions.RemoveEmptyEntries).Length;
}
