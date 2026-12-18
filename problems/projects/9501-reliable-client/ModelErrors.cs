/// <summary>The provider is overloaded, or the call timed out. Trying again later may work.</summary>
public class ModelBusyException(string model) : Exception($"{model} is busy.");

/// <summary>Too many requests. The provider says how long to wait.</summary>
public class RateLimitedException(string model, TimeSpan retryAfter) : Exception($"{model} is rate limited.")
{
    public TimeSpan RetryAfter { get; } = retryAfter;
}

/// <summary>The request itself is wrong, such as a prompt that is too long. The same request will fail again, on any model.</summary>
public class BadRequestException(string model) : Exception($"{model} refused the request.");

public class AllModelsFailedException() : Exception("Every model failed.");

public class BudgetExceededException(decimal spent) : Exception($"Today's budget is used up: {spent} spent.");
