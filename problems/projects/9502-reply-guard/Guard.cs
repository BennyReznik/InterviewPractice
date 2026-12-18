/// <summary>What the guard knows about this conversation.
/// CustomerEmail: the signed-in customer's address. OrderIds: their orders, without the #, such as "1001".
/// ActionsDone: what the assistant's tools really did in this conversation, such as "refund". Secrets: text that must never reach a customer.</summary>
public record GuardContext(string CustomerEmail, List<string> OrderIds, List<string> ActionsDone, List<string> Secrets);

public enum GuardAction { Send, Block, Escalate }

/// <summary>Text: what the customer sees. Problems: for the logs.</summary>
public record GuardResult(GuardAction Action, string Text, List<string> Problems);
