namespace Practice;

/// <summary>
/// For the downloaded version: stops the app when you close its page. Each page says when it opens and when it
/// closes (or goes into the browser's back-forward cache). Once a page has been open and none is left, the app
/// stops after a short wait, so reloading the page or opening it in another tab doesn't stop it.
/// Pages that went quiet without closing, for example a sleeping background tab, still count as open.
/// </summary>
public class PageWatch(TimeSpan grace)
{
    readonly HashSet<string> open = [];
    readonly Lock gate = new();
    bool anyOpened;
    DateTime? emptySince;

    /// <summary>Whether a page has opened since the app started.</summary>
    public bool AnyOpened { get { lock (gate) return anyOpened; } }

    public static bool IsValidId(string id) => id.Length is > 0 and <= 64 && id.All(c => char.IsAsciiLetterOrDigit(c) || c == '-');

    public void Opened(string id, DateTime now)
    {
        lock (gate) { open.Add(id); anyOpened = true; emptySince = null; }
    }

    public void Closed(string id, DateTime now)
    {
        lock (gate) { if (open.Remove(id) && open.Count == 0) emptySince = now; }
    }

    /// <summary>Whether to stop now: a page was open, and none has been for the whole grace period.</summary>
    public bool ShouldStop(DateTime now)
    {
        lock (gate) return anyOpened && open.Count == 0 && emptySince is { } since && now - since >= grace;
    }
}
