using System.Globalization;

/// <summary>What the tool tells the model.</summary>
public static class RefundReplies
{
    public const int MaxDays = 30;
    public const decimal MaxWithoutApproval = 100m;

    public const string BadArguments = "Error: send orderId as text and amount as a number, such as {\"orderId\": \"A7\", \"amount\": 20, \"reason\": \"broken\"}.";
    public const string NoSuchOrder = "Error: this customer has no order with that id.";
    public const string TooOld = "Error: the order is more than 30 days old. A person in support has to decide.";
    public const string Waiting = "The refund is waiting for a person to approve it. Tell the customer it can take a day.";

    public static string TooMuch(decimal left) => string.Create(CultureInfo.InvariantCulture, $"Error: the amount must be more than 0 and at most {left:0.00}.");
    public static string Refunded(decimal amount) => string.Create(CultureInfo.InvariantCulture, $"Refunded {amount:0.00}.");
}
