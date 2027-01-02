using System.Text.Json;

namespace Practice;

/// <summary>
/// Your work as an AI tutor sees it, in one place for every way in: latest.json and attempts (a run), the
/// MCP tools (get_coding_problem, get_written_answer) and the chat window.
/// </summary>
public static class WorkSummary
{
    /// <summary>A run or submission: what goes into latest.json and, for a submit, into attempts.</summary>
    public static object Run(Problem p, Work saved, JudgeResult result, bool submit, SubmitCheck? check = null) => new
    {
        Kind = "coding", ProblemId = p.Id, Problem = p.Title, At = DateTime.UtcNow, Submit = submit, result.Status, result.Passed, result.Total,
        saved.Time, saved.Space, p.TracePrompt, p.TraceColumns, saved.Rows, SkippedTraceAndQuestions = saved.SkipTrace,
        WatchedSimulation = saved.Simulated, SawSlowerSolution = saved.SlowerShown, SawSolutionCode = saved.SolutionShown,
        saved.FailedRuns, saved.NoteShown,
        ProjectFiles = p.Project?.Files, // only a real-world task has them
        Description = p.Project is null ? null : p.Description, // its rules, which the review checks
        Questions = Answers(p, saved), HintsUsed = HintsUsed(p, saved),
        SubmitCheck = check, // waiting: the tutor says whether the trace and the answers are right (save_check)
        Notes = saved.Trace, saved.Seconds, Language = p.Lang, saved.Code, result.Diagnostics, result.Tests
    };

    /// <summary>A coding problem with your current work, its review schedule and your newest submission.</summary>
    public static object Coding(WorkStore store, Problem p)
    {
        var work = store.LoadWork(p);
        var review = store.LoadReview(p);
        p = p.In(work.Lang);
        return new
        {
            Kind = "coding", ProblemId = p.Id, p.Title, p.Lesson, p.Description, Language = p.Lang, work.Code, work.Time, work.Space,
            p.TracePrompt, p.TraceColumns, TraceRows = work.Rows, SkippedTraceAndQuestions = work.SkipTrace,
            WatchedSimulation = work.Simulated, SawSlowerSolution = work.SlowerShown, SawSolutionCode = work.SolutionShown,
            ProjectFiles = p.Project?.Files, // a real-world task: the read-only files around the code
            Questions = Answers(p, work), HintsUsed = HintsUsed(p, work),
            Review = review, SubmitCheck = store.LoadCheck(p),
            // Left out during a review, so the tutor doesn't give it away before they ask the app for it.
            MistakeNote = review?.Started == true && !work.NoteShown ? null : store.LoadMistake(p)?.Text,
            LastSubmission = store.LastAttempt(p) is { } attempt ? JsonDocument.Parse(attempt).RootElement : (JsonElement?)null
        };
    }

    /// <summary>A written answer: the question, key points, the answer and, for system design, the diagram as arrows.</summary>
    public static object Written(WorkStore store, string track, int id)
    {
        var item = store.FindItem(track, id)!;
        var work = store.LoadAnswer(track, id);
        return new
        {
            Kind = "written", TrackId = track, Track = store.Tracks[track].Title, item.Id, item.Group, item.Question,
            KeyPoints = item.Points, work.Answer,
            Diagram = store.Tracks[track].Diagram ? Practice.Written.Describe(work.Diagram) : null
        };
    }

    /// <summary>For the chat: the open problem or question, plus your newest run of that problem (not only submissions).</summary>
    public static string ForChat(WorkStore store, string kind, int id)
    {
        if (kind != "coding") return JsonSerializer.Serialize(Written(store, kind, id), WorkStore.Pretty);
        var text = JsonSerializer.Serialize(Coding(store, store.Problems[id]), WorkStore.Pretty);
        if (store.Latest() is not { } latest) return text;
        try
        {
            using var doc = JsonDocument.Parse(latest);
            var root = doc.RootElement;
            if (!root.TryGetProperty("problemId", out var pid) || pid.GetInt32() != id) return text;
            var tests = root.TryGetProperty("tests", out var t) ? t.ToString() : "[]";
            var action = root.TryGetProperty("submit", out var s) && s.GetBoolean() ? "submit" : "run";
            return $"{text}\n\nTheir newest run ({action}, status {root.GetProperty("status")}): tests {tests}";
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException) { return text; }
    }

    static IEnumerable<object> Answers(Problem p, Work work) =>
        (p.Questions ?? []).Select((q, i) => new { Question = q, Answer = work.Answers?.ElementAtOrDefault(i) ?? "" });

    static IEnumerable<string> HintsUsed(Problem p, Work work) => (p.Hints ?? []).Take(work.HintsShown);
}
