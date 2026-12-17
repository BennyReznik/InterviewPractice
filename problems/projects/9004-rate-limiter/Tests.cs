public record ApiRequest(string User, int Second);

public static class TaskTests
{
    public static bool[] Run(RateLimitOptions options, ApiRequest[] requests)
    {
        var clock = new Clock();
        var limiter = new RateLimiter(clock, options);
        var answers = new bool[requests.Length];
        for (int i = 0; i < requests.Length; i++)
        {
            clock.UtcNow = new DateTime(2026, 3, 2, 12, 0, 0, DateTimeKind.Utc).AddSeconds(requests[i].Second);
            answers[i] = limiter.Allow(requests[i].User);
        }
        return answers;
    }

    class Clock : IClock
    {
        public DateTime UtcNow { get; set; }
    }
}
