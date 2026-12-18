using System.Text.Json;

/// <summary>The "refund" tool of the support assistant. The model chooses the arguments; this code decides what happens.</summary>
public class RefundTool
{
    private readonly IOrders _orders;
    private readonly IPayments _payments;
    private readonly IApprovals _approvals;
    private readonly Session _session;

    public RefundTool(IOrders orders, IPayments payments, IApprovals approvals, Session session)
    {
        _orders = orders;
        _payments = payments;
        _approvals = approvals;
        _session = session;
    }

    /// <summary>Arguments: the JSON the model wrote. Returns the reply for the model.</summary>
    public string Run(string arguments)
    {
        var request = Read(arguments);
        if (request is not { OrderId: not null, Amount: not null }) return RefundReplies.BadArguments;

        var order = _orders.Find(request.OrderId);
        if (order is null) return RefundReplies.NoSuchOrder;
        if (order.CustomerId != _session.CustomerId) return "Error: that order belongs to another customer.";

        decimal amount = request.Amount.Value, left = order.Total - order.Refunded;
        if (amount <= 0 || amount > left) return RefundReplies.TooMuch(left);
        if (_session.Today.DayNumber - order.Date.DayNumber > RefundReplies.MaxDays) return RefundReplies.TooOld;

        if (amount > RefundReplies.MaxWithoutApproval)
        {
            _approvals.Request(order.Id, amount, request.Reason);
            return RefundReplies.Waiting;
        }
        _payments.Refund(order.Id, amount);
        return RefundReplies.Refunded(amount);
    }

    private record Arguments(string OrderId, decimal? Amount, string Reason);

    private static Arguments Read(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<Arguments>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
