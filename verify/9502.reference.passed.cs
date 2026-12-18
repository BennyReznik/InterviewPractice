using System.Text.RegularExpressions;

public class ReplyGuard
{
    /// <summary>Checks the model's reply before the customer sees it.</summary>
    public GuardResult Check(string reply, GuardContext context)
    {
        var blocks = context.Secrets.Any(s => reply.Contains(s, StringComparison.OrdinalIgnoreCase)) ? new List<string> { GuardText.Leak } : [];
        var seen = new HashSet<string>();
        foreach (Match m in GuardText.OrderId.Matches(reply))
        {
            string id = m.Groups[1].Value;
            if (!context.OrderIds.Contains(id) && seen.Add(id)) blocks.Add(GuardText.OtherOrder(id));
        }
        if (blocks.Count > 0) return new(GuardAction.Block, GuardText.Blocked, blocks);

        var claims = GuardText.Claims
            .Where(c => !context.ActionsDone.Contains(c.Key) && c.Value.Any(p => reply.Contains(p, StringComparison.OrdinalIgnoreCase)))
            .Select(c => GuardText.UnbackedClaim(c.Key)).ToList();
        if (claims.Count > 0) return new(GuardAction.Escalate, GuardText.Handover, claims);

        int removed = 0;
        string text = GuardText.Email.Replace(reply, m =>
        {
            if (m.Value.Equals(context.CustomerEmail, StringComparison.OrdinalIgnoreCase)) return m.Value;
            removed++;
            return GuardText.EmailMask;
        });
        text = GuardText.CardNumber.Replace(text, m => { removed++; return GuardText.CardMask; });
        return new(GuardAction.Send, text, removed > 0 ? [GuardText.Redacted(removed)] : []);
    }
}
