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
        throw new NotImplementedException();
    }
}
