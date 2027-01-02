namespace Practice;

/// <summary>Your work on a coding problem: code, complexities, trace notes and rows, own tests and answers.
/// SkipTrace: this attempt skips the trace table and the follow-up questions (a new review starts without it).
/// Lang: the language of the code (see Languages).
/// Simulated: the simulation of the reference solution was watched (help). SolutionShown: its code was shown too,
/// there or in the list of solutions. SlowerShown: a slower solution was opened in that list (help).</summary>
public record Work(string Code, string Time, string Space, string Trace, int Seconds, int Revision,
    List<List<string>>? Rows = null, List<CustomTest>? Custom = null, List<string>? Answers = null, int HintsShown = 0, int FailedRuns = 0,
    bool NoteShown = false, bool SkipTrace = false, bool Simulated = false, bool SolutionShown = false,
    string Lang = Languages.CSharp, bool SlowerShown = false);
public record LanguageInput(string Lang, int Revision);
public record RunInput(Work Work, bool Submit, DateOnly Today);
/// <summary>Lang: the language to write it in this time; without it, the same as last time.</summary>
public record StartReviewInput(int Revision, DateOnly Today, string? Lang = null);
public record RateInput(string Rating, DateOnly Today);
public record MistakeInput(string? Text, DateOnly Today);
public record DebugInput(Work Work, string Test);
public record SimulateInput(string? Test, string? Lang = null);

/// <summary>How an action went. Invalid and RunnerDown carry a message for the user.</summary>
public enum Outcome { Ok, Invalid, Conflict, RunnerDown }
public record RunOutcome(Outcome Outcome, string? Error = null, int Revision = 0, JudgeResult? Result = null, Review? Review = null, Mistake? Mistake = null,
    ComplexityCheck? Complexity = null, SubmitCheck? Check = null);

/// <summary>
/// What you do with a coding problem: run or submit it, debug one test, and start a review. The website calls
/// these; the rules (what a submit needs, what's kept, when a review moves on) live here, not in the endpoints.
/// </summary>
public class CodingPractice(WorkStore store, CodeRunner runner, ILogger<CodingPractice> log)
{
    /// <summary>What a submit needs besides the code: both complexities and enough complete trace rows, unless
    /// the trace is skipped. A real-world task needs neither.</summary>
    public static string? SubmitError(Problem p, Work work)
    {
        if (p.Project is not null) return null;
        if (new[] { work.Time, work.Space }.Any(string.IsNullOrWhiteSpace)) return "Fill in both complexities before submitting.";
        if (work.SkipTrace) return null;
        var fullRows = (work.Rows ?? []).Count(r => r.Count == p.TraceColumns.Count && r.All(c => !string.IsNullOrWhiteSpace(c)));
        return fullRows < p.TraceRows
            ? $"Fill in at least {p.TraceRows} complete trace rows before submitting. Use - where a value does not apply."
            : null;
    }

    /// <summary>Null when the problem can be solved in that language.</summary>
    public static string? LanguageError(Problem p, string lang) =>
        p.Languages.Contains(lang) ? null : "This problem can't be solved in that language.";

    /// <summary>Saves the work, runs the tests (a submit adds edge cases and large inputs), and records the result.</summary>
    public async Task<RunOutcome> RunAsync(Problem p, RunInput input)
    {
        if (LanguageError(p, input.Work.Lang) is { } languageError) return new(Outcome.Invalid, languageError);
        p = p.In(input.Work.Lang);
        if (input.Submit && SubmitError(p, input.Work) is { } submitError) return new(Outcome.Invalid, submitError);
        var (custom, customError) = CustomTests.Parse(p, input.Work.Custom);
        if (customError is not null) return new(Outcome.Invalid, customError);
        if (store.SaveWork(p, input.Work) is not { } saved) return new(Outcome.Conflict);

        JudgeResult result;
        var timer = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            result = await runner.RunAsync(new RunRequest(p.Id, saved.Code, input.Submit, custom, Lang: p.Lang));
        }
        catch (RunnerUnavailableException e)
        {
            log.LogWarning(e.InnerException, "Couldn't run the code for problem {Id}", p.Id);
            return new(Outcome.RunnerDown, e.Message, saved.Revision);
        }
        log.LogInformation("{Action} problem {Id} ({Title}): {Status}, {Passed}/{Total} tests, {Ms} ms",
            input.Submit ? "Submit" : "Run", p.Id, p.Title, result.Status, result.Passed, result.Total, timer.ElapsedMilliseconds);

        var complexity = input.Submit ? Complexity.Check(p, saved) : null;
        SubmitCheck? check;
        lock (store.SaveLock)
        {
            check = store.LoadCheck(p);
            if (input.Submit) store.SaveCheck(p, check = SubmitChecks.After(p, saved, result, complexity, check));
        }

        // latest.json is what an AI tutor reads first; submissions are also kept in attempts.
        var attempt = WorkSummary.Run(p, saved, result, input.Submit, check);
        // Failed runs count toward how a review went. A compile error is usually a typo, so it isn't counted.
        if (result.Status is "wrong-answer" or "time-limit" or "runtime-error") store.CountFailedRun(p);
        if (input.Submit) store.SaveAttempt(p, attempt);
        store.SaveLatest(attempt);
        if (input.Submit && result.Status == "passed")
        {
            lock (store.SaveLock)
            {
                var review = store.LoadReview(p);
                var (rating, why) = Reviews.Suggest(review, saved.HintsShown, saved.FailedRuns, saved.NoteShown, saved.Simulated, saved.SolutionShown, saved.SlowerShown);
                store.SaveReview(p, Reviews.Solved(review, input.Today, rating, why));
            }
            log.LogInformation("Problem {Id} solved; next review {Due}", p.Id, store.LoadReview(p)?.Due);
        }
        return new(Outcome.Ok, Revision: saved.Revision, Result: result, Review: store.LoadReview(p),
            Complexity: complexity, Check: check);
    }

    /// <summary>Runs one test with the debugger. Test ids: "example-0" for the first example, "own-0" for the first own test.</summary>
    public async Task<RunOutcome> DebugAsync(Problem p, DebugInput input)
    {
        if (LanguageError(p, input.Work.Lang) is { } languageError) return new(Outcome.Invalid, languageError);
        p = p.In(input.Work.Lang);
        var (custom, customError) = CustomTests.Parse(p, input.Work.Custom);
        var parts = input.Test.Split('-');
        var list = parts[0] == "own" ? custom : p.Tests.Where(t => t.Example).ToList();
        if (parts.Length != 2 || !int.TryParse(parts[1], out int index) || index < 0 || index >= list.Count)
            return new(Outcome.Invalid, customError ?? "Choose a test to debug.");
        if (store.SaveWork(p, input.Work) is not { } saved) return new(Outcome.Conflict);
        try
        {
            var result = await runner.RunAsync(new RunRequest(p.Id, saved.Code, false, null, list[index], p.Lang));
            log.LogInformation("Debug problem {Id}, test {Test}: {Status}", p.Id, input.Test, result.Status);
            return new(Outcome.Ok, Revision: saved.Revision, Result: result);
        }
        catch (RunnerUnavailableException e)
        {
            log.LogWarning(e.InnerException, "Couldn't debug the code for problem {Id}", p.Id);
            return new(Outcome.RunnerDown, e.Message, saved.Revision);
        }
    }

    /// <summary>Runs the reference solution with the debugger on one example, for the simulation. Your own work isn't
    /// touched: the page records that you watched it, the next time it saves.</summary>
    public async Task<(RunOutcome Outcome, string? Code)> SimulateAsync(Problem p, string test, string? lang = null)
    {
        p = p.In(lang);
        if (Simulation.Code(p) is not { } code) return (new(Outcome.Invalid, "This problem has no simulation."), null);
        var examples = p.Tests.Where(t => t.Example).ToList();
        var parts = test.Split('-');
        if (parts.Length != 2 || parts[0] != "example" || !int.TryParse(parts[1], out int index) || index < 0 || index >= examples.Count)
            return (new(Outcome.Invalid, "Choose an example to simulate."), null);
        try
        {
            var result = await runner.RunAsync(new RunRequest(p.Id, code, false, null, examples[index], p.Lang));
            log.LogInformation("Simulate problem {Id}, {Test}: {Status}", p.Id, test, result.Status);
            return (new(Outcome.Ok, Result: result), code);
        }
        catch (RunnerUnavailableException e)
        {
            log.LogWarning(e.InnerException, "Couldn't simulate problem {Id}", p.Id);
            return (new(Outcome.RunnerDown, e.Message), null);
        }
    }

    /// <summary>Starts a due review with a blank editor. The old solution and notes are kept in attempts; own tests stay.</summary>
    public RunOutcome StartReview(Problem p, StartReviewInput input)
    {
        lock (store.SaveLock)
        {
            if (store.LoadReview(p) is not { } review || !(review.Due <= input.Today))
                return new(Outcome.Invalid, "This problem is not due for review.");
            var old = store.LoadWork(p);
            if (old.Revision != input.Revision) return new(Outcome.Conflict);
            foreach (var l in p.Languages)
                if (store.LoadCode(p, l) is var code && code != p.In(l).Starter)
                    store.SaveAttempt(p, old with { Code = code, Lang = l }, beforeReview: true, l == old.Lang ? null : l);
            var lang = p.Languages.Contains(input.Lang) ? input.Lang! : old.Lang;
            store.ClearOtherCode(p, lang);
            store.SaveWork(p, new Work(p.In(lang).Starter, "", "", "", 0, old.Revision, null, old.Custom, Lang: lang), failedRuns: 0);
            store.SaveCheck(p, null); // the timer starts again
            store.SaveReview(p, review with { Started = true });
        }
        log.LogInformation("Review started: problem {Id} ({Title})", p.Id, p.Title);
        return new(Outcome.Ok);
    }

    /// <summary>Changes how the newest solve went, and with it the next review. Only on the day it was solved.</summary>
    public RunOutcome Rate(Problem p, RateInput input)
    {
        lock (store.SaveLock)
        {
            if (Reviews.Rate(store.LoadReview(p), input.Rating, input.Today) is not { } review)
                return new(Outcome.Invalid, "You can change this only on the day you solved the problem.");
            store.SaveReview(p, review);
            log.LogInformation("Problem {Id} rated {Rating}; next review {Due}", p.Id, input.Rating, review.Due);
            return new(Outcome.Ok, Review: review);
        }
    }

    /// <summary>Saves what went wrong, for the next review; an empty note removes it. Not during a review, where the old
    /// note waits until you pass.</summary>
    public RunOutcome SaveMistake(Problem p, MistakeInput input)
    {
        var text = (input.Text ?? "").Trim();
        if (text.Length > Mistake.MaxLength) return new(Outcome.Invalid, $"Keep the note under {Mistake.MaxLength} characters.");
        lock (store.SaveLock)
        {
            if (store.LoadReview(p) is not { Started: false }) return new(Outcome.Invalid, "Solve the problem first, then write what went wrong.");
            store.SaveMistake(p, text == "" ? null : new Mistake(input.Today, text));
            return new(Outcome.Ok, Mistake: store.LoadMistake(p));
        }
    }
}
