public class RateLimiter
{
    private readonly IClock _clock;
    private readonly RateLimitOptions _options;

    public RateLimiter(IClock clock, RateLimitOptions options)
    {
        _clock = clock;
        _options = options;
    }

    /// <summary>Whether this user may make a request now.</summary>
    public bool Allow(string userId)
    {
        var now = _clock.UtcNow;
        if (!_allowed.TryGetValue(userId, out var times)) _allowed[userId] = times = new List<DateTime>();
        if (times.Count(t => now - t < _options.Window) >= _options.MaxRequests) return false;
        times.Add(now);
        return true;
    }

    private readonly Dictionary<string, List<DateTime>> _allowed = new();
}
