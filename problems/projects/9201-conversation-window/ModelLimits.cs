/// <summary>ContextWindow: the most tokens in one call, the messages and the answer together.
/// MaxOutputTokens: the most tokens the answer may use.</summary>
public record ModelLimits(int ContextWindow, int MaxOutputTokens);

public class ConversationTooLongException() : Exception("The newest question doesn't fit in the model's context window.");
