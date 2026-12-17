namespace Practice;

/// <summary>What gives a problem's pattern away. Also: other patterns that solve it within the question's limits, with how
/// they compare. Not: tempting patterns that don't fit, with why. Both are keyed by lesson.</summary>
public record PatternClue(string Why, Dictionary<string, string>? Also = null, Dictionary<string, string>? Not = null);

/// <summary>How one problem went in the pattern quiz. Last, Said and Story are from the newest answer; Said is the lesson
/// that was picked, or null for "I don't know".</summary>
public record QuizResult(int Asked, int Right, DateOnly On, string Last, string? Said, int Story);

public record QuizQuestion(int Id, int Story, string Text);

/// <summary>"Name the pattern": read a problem's interview story and say which pattern fits, without writing code.</summary>
public static class PatternQuiz
{
    public const string Right = "right", Works = "works", Wrong = "wrong";
    public const int RoundSize = 10;
    const string CodePart = "In the code:";

    public static List<string> Lessons(IEnumerable<Problem> problems) =>
        problems.Where(p => p.Project is null).Select(p => p.Lesson).Distinct().Order(StringComparer.Ordinal).ToList();

    /// <summary>The story without "In the code:", whose names (such as head) can give the pattern away.</summary>
    public static string StoryOf(Problem p, int story) => p.Variants![story].Split(CodePart)[0].Trim();

    /// <summary>The questions of a round: the ones missed last time first, then new ones, then the ones asked longest ago.
    /// Each pattern gets about the same number, so the round stays mixed. A problem asked before gets its other story.</summary>
    public static List<QuizQuestion> Round(List<Problem> pool, Dictionary<int, QuizResult> results, Random random)
    {
        if (pool.Count == 0) return [];
        var ordered = pool.OrderBy(_ => random.Next()).ToList()
            .OrderBy(p => !results.TryGetValue(p.Id, out var r) ? 1 : r.Last == Wrong ? 0 : 2)
            .ThenBy(p => results.GetValueOrDefault(p.Id)?.On ?? default).ToList();
        var lessons = pool.Select(p => p.Lesson).Distinct().Count();
        var perLesson = (RoundSize + lessons - 1) / lessons;
        var first = ordered.GroupBy(p => p.Lesson).SelectMany(g => g.Take(perLesson)).ToHashSet();
        return ordered.Where(first.Contains).Concat(ordered.Where(p => !first.Contains(p))).Take(RoundSize)
            .OrderBy(_ => random.Next())
            .Select(p =>
            {
                var story = results.TryGetValue(p.Id, out var r) ? (r.Story + 1) % p.Variants!.Count : random.Next(p.Variants!.Count);
                return new QuizQuestion(p.Id, story, StoryOf(p, story));
            }).ToList();
    }

    /// <summary>Right, works (another pattern that also solves it) or wrong, with the reason for the picked pattern if there is one.</summary>
    public static (string Grade, string? Note) Grade(Problem p, string? said)
    {
        if (said == p.Lesson) return (Right, null);
        if (said is null) return (Wrong, null);
        return p.Pattern?.Also?.GetValueOrDefault(said) is { } also ? (Works, also) : (Wrong, p.Pattern?.Not?.GetValueOrDefault(said));
    }

    public static QuizResult Next(QuizResult? before, string grade, string? said, int story, DateOnly on) =>
        new((before?.Asked ?? 0) + 1, (before?.Right ?? 0) + (grade == Wrong ? 0 : 1), on, grade, said, story);

    /// <summary>For each lesson, how many of the problems asked so far went well the last time.</summary>
    public static List<object> Summary(Dictionary<int, Problem> problems, Dictionary<int, QuizResult> results) =>
        Lessons(problems.Values).Select(object (lesson) =>
        {
            var asked = results.Where(r => problems.TryGetValue(r.Key, out var p) && p.Lesson == lesson).Select(r => r.Value).ToList();
            return new { Lesson = lesson, Asked = asked.Count, Right = asked.Count(r => r.Last != Wrong) };
        }).ToList();
}
