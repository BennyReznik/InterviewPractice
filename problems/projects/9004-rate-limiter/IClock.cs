/// <summary>The current time. The tests use a clock they can move, so they don't have to wait.</summary>
public interface IClock
{
    DateTime UtcNow { get; }
}
