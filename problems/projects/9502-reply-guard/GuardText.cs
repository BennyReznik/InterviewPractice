using System.Text.RegularExpressions;

public static class GuardText
{
    public static readonly Regex Email = new(@"[\w.+-]+@[\w-]+(\.[\w-]+)+");
    /// <summary>13 to 19 digits, which may be split by spaces or dashes.</summary>
    public static readonly Regex CardNumber = new(@"\b\d(?:[ -]?\d){12,18}\b");
    /// <summary>An order id such as #1001. Groups[1] is the number.</summary>
    public static readonly Regex OrderId = new(@"#(\d+)");

    /// <summary>For each action, phrases that say it was done. Compare without case.</summary>
    public static readonly Dictionary<string, string[]> Claims = new()
    {
        ["refund"] = ["refunded", "refund has been issued"],
        ["cancel"] = ["cancelled", "canceled"],
    };

    public const string EmailMask = "[email]";
    public const string CardMask = "[card]";

    public const string Blocked = "Sorry, I can't help with that here. A member of our team will follow up.";
    public const string Handover = "I'm passing this to a member of our team, who will confirm what happens next.";

    public const string Leak = "The reply contains a secret.";
    public static string OtherOrder(string id) => $"Mentions order #{id}, which isn't this customer's.";
    public static string UnbackedClaim(string action) => $"Says \"{action}\" was done, but no tool did it.";
    public static string Redacted(int count) => $"Removed {count} personal detail{(count == 1 ? "" : "s")}.";
}
