using System.Text.Json;
using System.Text.Json.Nodes;

namespace Practice;

/// <summary>
/// When to solve a problem again. From memory, the gaps grow: 3 days after the first time, 4 days after that, then
/// 10, 20 and 30 days after each review, then every 60 days. With help, the same gap comes again. After seeing the
/// solution, it comes back the next day and the gaps start over.
/// </summary>
public record Review(DateOnly FirstSolved, int Stage, DateOnly? Due, bool Started = false, LastSolve? Last = null);

/// <summary>The newest solve that moved the schedule: how it went, why that was suggested, and the stage before it
/// (null: the first solve), so a different answer to "How did it go?" starts from the same place.</summary>
public record LastSolve(DateOnly On, string Rating, int? StageBefore, string? Why = null);

/// <summary>What went wrong, in your own words, written after a solve. The next review hides it until you pass or ask for it.</summary>
public record Mistake(DateOnly On, string Text)
{
    public const int MaxLength = 500;
}

/// <summary>One answer to "How did it go?" and the date it leads to.</summary>
public record ReviewChoice(string Rating, DateOnly Due);

public static class Reviews
{
    public const string Memory = "memory", Help = "help", Solution = "solution";
    public const int ManyFailedRuns = 3;

    // Stage 0: solved once. Relearn: the solution was seen, so the next solve counts as the first one.
    const int Relearn = -1;
    // Days from one review to the next, after the first two. The last one repeats.
    static readonly int[] LaterGaps = [10, 20, 30, 60];

    /// <summary>The schedule after a passing submit. Only a solve that began with "Start review", from a blank editor,
    /// moves it on.</summary>
    public static Review Solved(Review? review, DateOnly today, string rating = Memory, string? why = null)
    {
        if (review is { Started: false }) return review;
        return Next(review?.FirstSolved ?? today, new LastSolve(today, rating, review?.Stage, why));
    }

    /// <summary>The answer suggested for a solve. Hints, failed runs, an opened note and the simulation are known; seeing
    /// the solution elsewhere isn't. Showing the simulation's code is seeing the solution, and a slower solution is help.</summary>
    public static (string Rating, string? Why) Suggest(Review? review, int hints, int failedRuns, bool noteShown = false,
        bool simulated = false, bool solutionShown = false, bool slowerShown = false)
    {
        if (solutionShown) return (Solution, "you saw the solution's code");
        if (review is null) return (Memory, null); // the first solve has no "with help": see Choices
        var reasons = new List<string>();
        if (simulated) reasons.Add("you watched the simulation");
        if (slowerShown) reasons.Add("you looked at a slower solution");
        if (hints > 0) reasons.Add($"you used {hints} hint{(hints == 1 ? "" : "s")}");
        if (failedRuns >= ManyFailedRuns) reasons.Add($"{failedRuns} runs failed");
        if (noteShown) reasons.Add("you opened your note");
        return reasons.Count > 0 ? (Help, Join(reasons)) : (Memory, null);
    }

    static string Join(List<string> parts) => parts.Count == 1 ? parts[0] : string.Join(", ", parts[..^1]) + " and " + parts[^1];

    /// <summary>The answers to choose from, with their dates. A first solve leads to the same date with or without help,
    /// so it has only two. None while a review is in progress, or for a schedule saved before there were answers.</summary>
    public static List<ReviewChoice> Choices(Review? review) => review is not { Started: false, Last: { } last } ? []
        : new[] { Memory, Help, Solution }.Where(r => r != Help || last.StageBefore is not null)
            .Select(r => new ReviewChoice(r, Next(review.FirstSolved, last with { Rating = r }).Due!.Value)).ToList();

    /// <summary>Another answer for the newest solve, on the day it was solved. Null when it isn't one of the choices.</summary>
    public static Review? Rate(Review? review, string rating, DateOnly today) =>
        review?.Last?.On == today && Choices(review).Any(c => c.Rating == rating)
            ? Next(review.FirstSolved, review.Last with { Rating = rating }) : null;

    static Review Next(DateOnly firstSolved, LastSolve solve)
    {
        var (stage, days) = (solve.Rating, solve.StageBefore) switch
        {
            (Solution, _) => (Relearn, 1),
            (_, null) => (0, 3),
            (Help, { } s) => (s, GapBefore(s)),
            (_, Relearn) => (0, 3),
            (_, 0) => (1, Math.Max(3, firstSolved.AddDays(7).DayNumber - solve.On.DayNumber)), // day 7, or later
            (_, { } s) => (s + 1, LaterGap(s))
        };
        return new Review(firstSolved, stage, solve.On.AddDays(days), Last: solve);
    }

    static int LaterGap(int stage) => LaterGaps[Math.Min(stage - 1, LaterGaps.Length - 1)];

    // The gap that led to a review at this stage, which "with help" repeats.
    static int GapBefore(int stage) => stage switch { Relearn => 1, 0 => 3, 1 => 4, _ => LaterGap(stage - 1) };

    // Older versions stopped after two reviews (Due = null). Those come back 10 days after they finished.
    public static Review Resume(Review review, DateOnly finished) =>
        review.Due is null ? review with { Due = finished.AddDays(LaterGaps[0]) } : review;
}

/// <summary>A test written by the user: one JSON value per line, plus the predicted answer.</summary>
public record CustomTest(string Input, string Expected);

public static class CustomTests
{
    public static (List<TestCase> Tests, string? Error) Parse(Problem problem, List<CustomTest>? customs)
    {
        var tests = new List<TestCase>();
        int count = problem.Tests[0].Args.Count, number = 0;
        foreach (var custom in customs ?? [])
        {
            number++;
            var lines = custom.Input.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            if (lines.Length == 0 && string.IsNullOrWhiteSpace(custom.Expected)) continue;
            if (custom.Input.Length > 20_000 || number > 10) return ([], "Use up to 10 own tests of up to 20,000 characters.");
            if (string.IsNullOrWhiteSpace(custom.Expected)) return ([], $"Own test {number}: write your predicted answer first.");
            if (lines.Length != count) return ([], $"Own test {number}: write {count} input line(s), one per parameter.");

            var args = new JsonArray();
            foreach (var line in lines)
            {
                if (!TryParse(line, out var value)) return ([], $"Own test {number}: \"{line}\" isn't valid. Write values like [1, 2], 5 or \"text\".");
                args.Add(value);
            }
            if (!TryParse(custom.Expected, out var expected)) return ([], $"Own test {number}: the predicted answer isn't valid. Write values like [1, 2], 5, true or \"text\".");
            tests.Add(new TestCase($"Own test {number}", args, expected, Custom: true));
        }
        return (tests, null);
    }

    static bool TryParse(string text, out JsonNode? value)
    {
        try { value = JsonNode.Parse(text); return true; }
        catch (JsonException) { value = null; return false; }
    }
}
