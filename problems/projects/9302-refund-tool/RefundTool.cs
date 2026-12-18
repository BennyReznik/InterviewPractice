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
        throw new NotImplementedException();
    }
}
