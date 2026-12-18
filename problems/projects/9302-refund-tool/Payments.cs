public interface IPayments
{
    /// <summary>Sends the money back. It can't be undone.</summary>
    void Refund(string orderId, decimal amount);
}

public interface IApprovals
{
    /// <summary>Puts the refund in a list for a person to approve. Nothing is paid yet.</summary>
    void Request(string orderId, decimal amount, string reason);
}

/// <summary>Who is signed in to the chat. It comes from the login, not from the model.</summary>
public record Session(string CustomerId, DateOnly Today);
