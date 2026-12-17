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
        long window = _clock.UtcNow.Ticks / _options.Window.Ticks;
        var key = (userId, window);
        int count = _counts.GetValueOrDefault(key);
        if (count >= _options.MaxRequests) return false;
        _counts[key] = count + 1;
        return true;
    }

    private readonly Dictionary<(string, long), int> _counts = new();
}
