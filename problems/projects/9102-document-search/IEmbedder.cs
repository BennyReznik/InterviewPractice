public interface IEmbedder
{
    /// <summary>The text as a vector. Each call goes to the model provider and costs money.</summary>
    float[] Embed(string text);
}

/// <summary>A tiny stand-in for an embedding model: it counts words about returns, delivery and accounts, so "money back"
/// lands near "refund". A real model learns this from text, and its vectors have hundreds of numbers or more.</summary>
public class TopicEmbedder : IEmbedder
{
    private static readonly string[][] Topics =
    [
        ["refund", "return", "money", "receipt"],
        ["delivery", "parcel", "shipping", "courier"],
        ["password", "login", "account", "email"]
    ];

    public float[] Embed(string text)
    {
        var words = text.ToLowerInvariant().Split([' ', '.', ',', '?', '\n']);
        return Topics.Select(topic => (float)words.Count(topic.Contains)).ToArray();
    }
}
