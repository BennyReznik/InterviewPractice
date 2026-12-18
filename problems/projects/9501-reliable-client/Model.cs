public record ModelReply(string Text, decimal Cost);

/// <summary>One model at one provider. Send throws one of the errors in ModelErrors.cs when the call fails.</summary>
public interface IModel
{
    string Name { get; }
    ModelReply Send(string prompt);
}

/// <summary>Waits without blocking a real thread in the tests.</summary>
public interface IClock
{
    void Wait(TimeSpan time);
}

/// <summary>MaxAttempts: calls per model for one request. FirstDelaySeconds and MaxDelaySeconds: the wait after the first busy error, and the longest wait.
/// DailyBudget: what the client may spend, in dollars.</summary>
public record ClientRules(int MaxAttempts, int FirstDelaySeconds, int MaxDelaySeconds, decimal DailyBudget);

public record Answer(string Text, string Model, int Attempts);
