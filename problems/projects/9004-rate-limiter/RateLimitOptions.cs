/// <summary>Each user may make MaxRequests requests within any Window of time.</summary>
public record RateLimitOptions(int MaxRequests, int WindowSeconds)
{
    public TimeSpan Window => TimeSpan.FromSeconds(WindowSeconds);
}
