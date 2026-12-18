public record RefundLog(string Reply, List<string> Paid, List<string> Requested);

public static class TaskTests
{
    public static RefundLog Run(string arguments, Order[] orders, Session session)
    {
        var paid = new List<string>();
        var requested = new List<string>();
        var reply = new RefundTool(new Orders(orders), new Payments(paid), new Approvals(requested), session).Run(arguments);
        return new(reply, paid, requested);
    }

    class Orders(Order[] all) : IOrders
    {
        public Order Find(string orderId) => all.FirstOrDefault(o => o.Id == orderId);
    }

    class Payments(List<string> paid) : IPayments
    {
        public void Refund(string orderId, decimal amount) => paid.Add(FormattableString.Invariant($"{orderId} {amount}"));
    }

    class Approvals(List<string> requested) : IApprovals
    {
        public void Request(string orderId, decimal amount, string reason) => requested.Add(FormattableString.Invariant($"{orderId} {amount} {reason}"));
    }
}
