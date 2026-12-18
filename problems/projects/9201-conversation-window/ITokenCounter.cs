public interface ITokenCounter
{
    /// <summary>The tokens this message uses in a call, including its role.</summary>
    int Count(Message message);
}

/// <summary>One token for each word and 3 for the role, to keep the numbers easy to check. Real models split words too, each
/// in its own way, so use the count that the provider gives.</summary>
public class WordCounter : ITokenCounter
{
    public int Count(Message message) => 3 + message.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
}
