using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Practice;

/// <summary>A problem submitted that day. Help: it wasn't solved from memory. How: what helped or went wrong, such as
/// "3 hints". FailedTests: tests that failed in its submissions. Folder: where its code and attempts are, in work/.</summary>
public record DayProblem(int Id, string Title, string Lesson, bool Solved, bool Help, List<string> How, int Seconds, List<string> FailedTests, string Folder);
public record DayAnswer(string Track, int Id, string Question, bool HasFeedback);
/// <summary>A pattern quiz answer. Said: the lesson picked, or null for "I don't know".</summary>
public record DayQuiz(int Id, string Title, string Lesson, string? Said, bool Right);
/// <summary>A problem to review by the next day. Its lesson isn't here, as it would give the pattern away.</summary>
public record DayDue(int Id, string Title);
/// <summary>What an AI wrote about the day: pitfalls and what to do about them.</summary>
public record Advice(string Text, DateTime At, string? Agent)
{
    public const int MaxLength = 3_000; // a Telegram message holds 4,096 characters
}

public record DaySummary(DateOnly Date, List<DayProblem> Problems, List<DayAnswer> Written, List<DayQuiz> Quiz, List<DayDue> Due, int SkippedTrace, Advice? Advice);

/// <summary>One day of practice, from what the app saved anyway: submissions, review ratings, written answers and the quiz.
/// No AI is needed for it; an AI can add advice (see Advice).</summary>
public static class DailySummary
{
    /// <summary>The time zone the page sent. Docker runs in UTC, so the app can't use its own there.</summary>
    public static TimeZoneInfo Zone(string? id)
    {
        try { if (!string.IsNullOrEmpty(id)) return TimeZoneInfo.FindSystemTimeZoneById(id); }
        catch (Exception e) when (e is TimeZoneNotFoundException or InvalidTimeZoneException or System.Security.SecurityException) { }
        return TimeZoneInfo.Local; // Windows doesn't know every name a browser uses, but there the app runs on your computer
    }

    /// <summary>A day and time in the zone, in UTC. A time the clocks skip in spring counts as an hour later.</summary>
    public static DateTime Moment(DateOnly day, TimeOnly time, TimeZoneInfo zone)
    {
        var local = day.ToDateTime(time);
        return TimeZoneInfo.ConvertTimeToUtc(zone.IsInvalidTime(local) ? local.AddHours(1) : local, zone);
    }

    public static DateOnly DayOf(DateTime utc, TimeZoneInfo zone) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(utc, zone));

    /// <summary>What was done from one moment (UTC) until another, under the name of a day.</summary>
    public static DaySummary Build(WorkStore store, DateOnly date, DateTime from, DateTime to, TimeZoneInfo zone)
    {
        bool Inside(DateTime at) => at >= from && at < to;
        var problems = new List<(DateTime At, DayProblem Problem)>();
        var skipped = 0;
        foreach (var p in store.Problems.Values)
        {
            var runs = store.Attempts(p, from, to);
            if (runs.Count == 0) continue;
            var (at, last) = runs.LastOrDefault(r => Status(r.Run) == "passed") is { Run: not null } passed ? passed : runs[^1];
            var solved = Status(last) == "passed";
            var wrong = runs.Count(r => Status(r.Run) != "passed");
            var (help, how) = How(store, p, last, solved, DayOf(at, zone), runs.Count(r => Status(r.Run) is "wrong-answer" or "time-limit" or "runtime-error"));
            if (wrong > 0) how.Add(wrong == 1 ? "1 wrong submit" : $"{wrong} wrong submits");
            if (solved && last["skippedTraceAndQuestions"]?.GetValue<bool>() == true) skipped++;
            var failed = runs.SelectMany(r => r.Run["tests"]?.AsArray() ?? []).Where(t => t?["status"]?.GetValue<string>() is not ("passed" or null))
                .Select(t => t!["name"]?.GetValue<string>() ?? "").Where(n => n != "").Distinct().Take(5).ToList();
            problems.Add((at, new(p.Id, p.Title, p.Lesson, solved, help, how, last["seconds"]?.GetValue<int>() ?? 0, failed, p.Key)));
        }

        var written = store.Tracks.SelectMany(t => t.Value.Items.Where(i => store.AnswerTimes(t.Key, i.Id).Any(Inside))
            .Select(i => new DayAnswer(t.Key, i.Id, i.Question, store.LoadFeedback(t.Key, i.Id) is not null))).ToList();
        // The quiz keeps a date for each answer, not a time, and only the newest answer to each problem.
        var quiz = store.LoadQuiz().Where(q => q.Value.On == date && store.Problems.ContainsKey(q.Key))
            .Select(q => new DayQuiz(q.Key, store.Problems[q.Key].Title, store.Problems[q.Key].Lesson, q.Value.Said, q.Value.Last != PatternQuiz.Wrong)).ToList();
        var due = store.Problems.Values.Select(p => (Problem: p, store.LoadReview(p)?.Due)).Where(d => d.Due <= date.AddDays(1))
            .OrderBy(d => d.Due).Select(d => new DayDue(d.Problem.Id, d.Problem.Title)).ToList();
        return new(date, problems.OrderBy(p => p.At).Select(p => p.Problem).ToList(), written, quiz, due, skipped, store.LoadAdvice(date));
    }

    static string? Status(JsonNode run) => run["status"]?.GetValue<string>();

    /// <summary>Whether a solve needed help, and what it was. Your own answer to "How did it go?" decides, when there is one.
    /// failedSubmits: they count as failed runs too, and are listed on their own.</summary>
    static (bool Help, List<string> How) How(WorkStore store, Problem p, JsonNode run, bool solved, DateOnly day, int failedSubmits)
    {
        var review = store.LoadReview(p);
        var rated = solved && review is { Last: { } last } && last.On == day ? last : null;
        bool Flag(string name) => run[name]?.GetValue<bool>() == true;
        var hints = run["hintsUsed"]?.AsArray().Count ?? 0;
        // Submissions from before version 1.19 don't have the failed runs; the current work does, until the next review starts.
        var failedRuns = run["failedRuns"]?.GetValue<int>() ?? (rated is not null && review!.Started == false ? store.LoadWork(p).FailedRuns : 0);
        var how = new List<string>();
        if (Flag("sawSolutionCode") || rated?.Rating == Reviews.Solution) how.Add("saw the solution");
        if (hints > 0) how.Add(hints == 1 ? "1 hint" : $"{hints} hints");
        if (Flag("watchedSimulation")) how.Add("watched the simulation");
        if (Flag("sawSlowerSolution")) how.Add("looked at a slower solution");
        if (Flag("noteShown")) how.Add("opened your note");
        var help = how.Count > 0 || failedRuns >= Reviews.ManyFailedRuns;
        failedRuns -= failedSubmits;
        if (failedRuns > 0) how.Add(failedRuns == 1 ? "1 failed run" : $"{failedRuns} failed runs");
        if (rated?.Rating is Reviews.Help or Reviews.Solution) help = true;
        else if (rated is { Rating: Reviews.Memory, StageBefore: not null }) help = false; // a first solve has no "with help" to choose
        return (help, how);
    }

    const int MaxLines = 15;

    /// <summary>The summary as a Telegram message, in Telegram's own HTML (only a few tags, such as b and code).</summary>
    public static string Message(DaySummary s)
    {
        var text = new List<string> { $"<b>{Day(s.Date)}</b>", Headline(s) };
        void Part(string title, IEnumerable<string> lines)
        {
            var all = lines.ToList();
            if (all.Count == 0) return;
            text.Add($"\n<b>{title}</b>");
            text.AddRange(all.Take(MaxLines).Select(l => "• " + l));
            if (all.Count > MaxLines) text.Add($"…and {all.Count - MaxLines} more");
        }
        static string Line(DayProblem p)
        {
            var parts = p.Seconds >= 60 ? [.. p.How, $"{p.Seconds / 60} min"] : p.How;
            return Html(p.Title) + (parts.Count > 0 ? ": " + string.Join(", ", parts) : "");
        }
        Part("From memory", s.Problems.Where(p => p is { Solved: true, Help: false }).Select(Line));
        Part("Needed help", s.Problems.Where(p => p is { Solved: true, Help: true }).Select(Line));
        Part("Not solved yet", s.Problems.Where(p => !p.Solved).Select(Line));
        Part("Written questions", s.Written.Select(w => Html(w.Question)));
        if (s.Quiz.Count > 0)
        {
            Part($"Pattern quiz: {s.Quiz.Count(q => q.Right)} of {s.Quiz.Count} right", s.Quiz.Where(q => !q.Right)
                .Select(q => $"{Html(q.Title)}: {Name(q.Lesson)}, {(q.Said is { } said ? $"not {Name(said)}" : "you didn't know")}").DefaultIfEmpty("No mistakes"));
        }
        if (s.Advice is { } advice) text.Add("\n" + AdviceMessage(advice));
        Part($"Due by {Day(s.Date.AddDays(1))}", s.Due.Select(d => Html(d.Title)));
        return string.Join("\n", text);
    }

    public static string AdviceMessage(Advice advice) => "<b>Pitfalls and advice</b>\n" + FromMarkdown(advice.Text);

    static string Headline(DaySummary s)
    {
        var solved = s.Problems.Where(p => p.Solved).ToList();
        if (s.Problems.Count + s.Written.Count + s.Quiz.Count == 0) return "No practice today.";
        var parts = new List<string>();
        if (solved.Count > 0) parts.Add($"{solved.Count} solved: {solved.Count(p => !p.Help)} from memory, {solved.Count(p => p.Help)} with help");
        if (s.Written.Count > 0) parts.Add($"{s.Written.Count} written answer{(s.Written.Count == 1 ? "" : "s")}");
        if (s.Quiz.Count > 0) parts.Add($"Quiz: {s.Quiz.Count(q => q.Right)} of {s.Quiz.Count} right");
        if (s.Due.Count > 0) parts.Add($"{s.Due.Count} due tomorrow");
        return parts.Count > 0 ? string.Join(". ", parts) + "." : "You practiced, but nothing is solved yet.";
    }

    static string Day(DateOnly d) => d.ToString("dddd, d MMMM", CultureInfo.InvariantCulture);
    static string Name(string lesson) => Html(lesson[(lesson.IndexOf(' ') + 1)..]); // "4. Prefix sum" → "Prefix sum"
    static string Html(string s) => s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");

    /// <summary>**bold**, `code`, headings and lists as Telegram shows them. Anything else stays as it was typed.</summary>
    static string FromMarkdown(string text)
    {
        var lines = Html(text.Replace("\r\n", "\n").Trim()).Split('\n').Select(line =>
        {
            // Inside `code`, ** is code (as in n**2), so only the parts between are looked at.
            var parts = line.Split('`');
            if (parts.Length % 2 == 0) return line;
            var title = parts[0].StartsWith('#');
            for (var i = 0; i < parts.Length; i++)
                parts[i] = i % 2 == 1 ? $"<code>{parts[i]}</code>"
                    : title ? parts[i].Replace("**", "") : System.Text.RegularExpressions.Regex.Replace(parts[i], @"\*\*(.+?)\*\*", "<b>$1</b>");
            var joined = string.Concat(parts);
            if (title) return $"<b>{joined.TrimStart('#').Trim()}</b>";
            return System.Text.RegularExpressions.Regex.Replace(joined, @"^(\s*)[-*] ", "$1• ");
        });
        return string.Join("\n", lines);
    }
}
