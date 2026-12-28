using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Practice;

/// <summary>Feedback an AI agent left on a coding problem or a written answer.</summary>
public record Feedback(string Text, DateTime At, string? Agent);

/// <summary>
/// Everything saved in the work folder: code, notes, review schedules, written answers, the latest run and
/// agent feedback. Used by the website and by the MCP tools, so both read and write the same files.
/// </summary>
public class WorkStore(string root)
{
    // Readable files: arrows, quotes and accents as themselves, not \u escapes. They're never put into HTML.
    public static readonly JsonSerializerOptions Pretty = new(Practice.Problems.Json)
    {
        WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public const int MaxFeedback = 20_000;
    public string Root { get; } = Directory.CreateDirectory(root).FullName;
    public Dictionary<int, Problem> Problems { get; } = Practice.Problems.Load();
    public Dictionary<string, WrittenTrack> Tracks { get; } = Written.Load();
    public Dictionary<int, Lab> Labs { get; } = Practice.Labs.Load();
    public Lock SaveLock { get; } = new();

    public static string DefaultRoot(bool local) => Environment.GetEnvironmentVariable("WORK_DIR")
        ?? (local ? WorkFolder.Prepare() : "/work"); // the downloaded version: see WorkFolder

    public static void Write(string path, string text)
    {
        File.WriteAllText(path + ".tmp", text);
        File.Move(path + ".tmp", path, overwrite: true);
    }

    public string LatestPath => Path.Combine(Root, "latest.json");
    public string? Latest() => File.Exists(LatestPath) ? File.ReadAllText(LatestPath) : null;
    public void SaveLatest(object value) => Write(LatestPath, JsonSerializer.Serialize(value, Pretty));

    // Coding problems

    string Dir(Problem p) => Directory.CreateDirectory(Path.Combine(Root, p.Key)).FullName;

    public Work LoadWork(Problem p)
    {
        var notes = Path.Combine(Dir(p), "notes.json");
        var work = File.Exists(notes)
            ? JsonSerializer.Deserialize<Work>(File.ReadAllText(notes), Practice.Problems.Json)!
            : new Work("", "", "", "", 0, 0);
        return work with { Code = LoadCode(p, work.Lang) };
    }

    string CodePath(Problem p, string lang) => Path.Combine(Root, p.Key, Languages.FileOf(lang));

    /// <summary>The code in one language, or its starter. Each language has its own file; Lang in the notes says which one is open.</summary>
    public string LoadCode(Problem p, string lang) => File.Exists(CodePath(p, lang)) ? File.ReadAllText(CodePath(p, lang)) : p.In(lang).Starter;

    /// <summary>Opens the problem in another language. The rest of the attempt stays: notes, trace, time. Returns null if a
    /// newer copy was saved elsewhere.</summary>
    public Work? SwitchLanguage(Problem p, string lang, int revision)
    {
        lock (SaveLock)
        {
            var work = LoadWork(p);
            if (work.Revision != revision) return null;
            var saved = work with { Lang = lang, Revision = revision + 1, Code = LoadCode(p, lang) };
            Write(Path.Combine(Dir(p), "notes.json"), JsonSerializer.Serialize(saved with { Code = "" }, Pretty));
            return saved;
        }
    }

    /// <summary>Removes the code in every language but this one, when a review starts.</summary>
    public void ClearOtherCode(Problem p, string lang)
    {
        foreach (var other in p.Languages.Where(l => l != lang)) File.Delete(CodePath(p, other));
    }

    /// <summary>Returns null if a newer copy was saved elsewhere, for example in another tab. The page doesn't send the
    /// failed runs, so the saved count stays unless failedRuns sets it.</summary>
    public Work? SaveWork(Problem p, Work work, int? failedRuns = null)
    {
        lock (SaveLock)
        {
            var current = LoadWork(p);
            if (current.Revision != work.Revision) return null;
            var saved = work with { Revision = work.Revision + 1, FailedRuns = failedRuns ?? current.FailedRuns };
            Write(CodePath(p, saved.Lang), saved.Code);
            Write(Path.Combine(Dir(p), "notes.json"), JsonSerializer.Serialize(saved with { Code = "" }, Pretty));
            return saved;
        }
    }

    /// <summary>One more failed run in this attempt. The revision stays, so the page's copy is still current.</summary>
    public void CountFailedRun(Problem p)
    {
        lock (SaveLock)
        {
            var work = LoadWork(p);
            Write(Path.Combine(Dir(p), "notes.json"), JsonSerializer.Serialize(work with { Code = "", FailedRuns = work.FailedRuns + 1 }, Pretty));
        }
    }

    string ReviewPath(Problem p) => Path.Combine(Root, p.Key, "review.json");

    public Review? LoadReview(Problem p) => File.Exists(ReviewPath(p))
        ? Reviews.Resume(JsonSerializer.Deserialize<Review>(File.ReadAllText(ReviewPath(p)), Practice.Problems.Json)!,
            DateOnly.FromDateTime(File.GetLastWriteTime(ReviewPath(p))))
        : null;

    public void SaveReview(Problem p, Review review) => Write(ReviewPath(p), JsonSerializer.Serialize(review, Pretty));

    // In its own file: starting a review clears the rest of the work, and this note is for that review.
    string MistakePath(Problem p) => Path.Combine(Root, p.Key, "mistake.json");

    public Mistake? LoadMistake(Problem p) => File.Exists(MistakePath(p))
        ? JsonSerializer.Deserialize<Mistake>(File.ReadAllText(MistakePath(p)), Practice.Problems.Json)
        : null;

    public void SaveMistake(Problem p, Mistake? mistake)
    {
        if (mistake is null) File.Delete(MistakePath(p));
        else Write(MistakePath(p), JsonSerializer.Serialize(mistake, Pretty));
    }

    // Whether the newest submission is all right, which stops the timer: see SubmitCheck.
    string CheckPath(Problem p) => Path.Combine(Root, p.Key, "submit-check.json");

    public SubmitCheck? LoadCheck(Problem p) => File.Exists(CheckPath(p))
        ? JsonSerializer.Deserialize<SubmitCheck>(File.ReadAllText(CheckPath(p)), Practice.Problems.Json)
        : null;

    public void SaveCheck(Problem p, SubmitCheck? check)
    {
        if (check is not null) Write(CheckPath(p), JsonSerializer.Serialize(check, Pretty));
        else if (File.Exists(CheckPath(p))) File.Delete(CheckPath(p));
    }

    public string StatusOf(Problem p, DateOnly today) => LoadReview(p) switch
    {
        { } r when r.Due <= today => "due",
        not null => "solved",
        _ => p.Languages.Any(l => File.Exists(CodePath(p, l))) ? "started" : "new"
    };

    /// <summary>Keeps a submission, or (beforeReview) the old work when a review starts with a blank editor. Lang: for code in another language than the one that was open.</summary>
    public void SaveAttempt(Problem p, object value, bool beforeReview = false, string? lang = null)
    {
        var dir = Directory.CreateDirectory(Path.Combine(Dir(p), "attempts")).FullName;
        Write(Path.Combine(dir, $"{DateTime.UtcNow:yyyyMMdd-HHmmssfff}{(lang is null ? "" : "-" + lang)}{(beforeReview ? "-before-review" : "")}.json"), JsonSerializer.Serialize(value, Pretty));
    }

    /// <summary>The newest submission for a problem, as saved in its attempts folder.</summary>
    public string? LastAttempt(Problem p)
    {
        var dir = Path.Combine(Root, p.Key, "attempts");
        if (!Directory.Exists(dir)) return null;
        var last = Directory.GetFiles(dir, "*.json").Where(f => !f.EndsWith("-before-review.json")).OrderDescending().FirstOrDefault();
        return last is null ? null : File.ReadAllText(last);
    }

    /// <summary>The submissions for a problem from one moment (UTC) until another, the oldest first. A file that can't be read is left out.</summary>
    public List<(DateTime At, JsonNode Run)> Attempts(Problem p, DateTime from, DateTime to)
    {
        var dir = Path.Combine(Root, p.Key, "attempts");
        if (!Directory.Exists(dir)) return [];
        var found = new List<(DateTime, JsonNode)>();
        foreach (var file in Directory.GetFiles(dir, "*.json").Order(StringComparer.Ordinal))
        {
            // The name is the moment it was saved, so other days' files aren't opened. "-before-review" ones don't fit it.
            if (!DateTime.TryParseExact(Path.GetFileNameWithoutExtension(file), "yyyyMMdd-HHmmssfff", CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var at) || at < from || at >= to) continue;
            try { if (JsonNode.Parse(File.ReadAllText(file)) is JsonObject run) found.Add((at, run)); }
            catch (JsonException) { }
        }
        return found;
    }

    // What an AI wrote about a day of practice.

    string AdvicePath(DateOnly day) => Path.Combine(Root, "summary", $"{day:yyyy-MM-dd}.json");

    public Advice? LoadAdvice(DateOnly day) => File.Exists(AdvicePath(day))
        ? JsonSerializer.Deserialize<Advice>(File.ReadAllText(AdvicePath(day)), Practice.Problems.Json) : null;

    public void SaveAdvice(DateOnly day, Advice advice)
    {
        Directory.CreateDirectory(Path.Combine(Root, "summary"));
        Write(AdvicePath(day), JsonSerializer.Serialize(advice, Pretty));
    }

    // The pattern quiz: how each problem went, by problem id.

    string QuizPath => Path.Combine(Root, "quiz.json");

    public Dictionary<int, QuizResult> LoadQuiz() => File.Exists(QuizPath)
        ? JsonSerializer.Deserialize<Dictionary<int, QuizResult>>(File.ReadAllText(QuizPath), Practice.Problems.Json)!
        : [];

    public void SaveQuizAnswer(int id, string grade, string? said, int story, DateOnly on)
    {
        lock (SaveLock)
        {
            var results = LoadQuiz();
            results[id] = PatternQuiz.Next(results.GetValueOrDefault(id), grade, said, story, on);
            Write(QuizPath, JsonSerializer.Serialize(results, Pretty));
        }
    }

    // Written questions, such as AI and system design questions

    public WrittenItem? FindItem(string track, int id) =>
        Tracks.TryGetValue(track, out var t) ? t.Items.FirstOrDefault(i => i.Id == id) : null;

    string AnswerPath(string track, int id) => Path.Combine(Directory.CreateDirectory(Path.Combine(Root, track)).FullName, $"{id}.json");

    public WrittenWork LoadAnswer(string track, int id) => File.Exists(AnswerPath(track, id))
        ? JsonSerializer.Deserialize<WrittenWork>(File.ReadAllText(AnswerPath(track, id)), Practice.Problems.Json)!
        : new WrittenWork("", 0);

    public static bool HasContent(WrittenWork w) => w.Answer.Trim() != "" || w.Diagram?.Nodes.Count > 0;

    /// <summary>Returns null if a newer copy was saved elsewhere.</summary>
    public WrittenWork? SaveAnswer(string track, int id, WrittenWork work)
    {
        lock (SaveLock)
        {
            if (LoadAnswer(track, id).Revision != work.Revision) return null;
            var saved = work with { Revision = work.Revision + 1 };
            Write(AnswerPath(track, id), JsonSerializer.Serialize(saved, Pretty));
            return saved;
        }
    }

    string EarlierPath(string track, int id) => Path.Combine(Root, track, "earlier", $"{id}.json");

    /// <summary>The answers you had before each "Answer again", the oldest first.</summary>
    public List<EarlierAnswer> LoadEarlier(string track, int id) => File.Exists(EarlierPath(track, id))
        ? JsonSerializer.Deserialize<List<EarlierAnswer>>(File.ReadAllText(EarlierPath(track, id)), Practice.Problems.Json)!
        : [];

    /// <summary>When a question's answers were last changed (UTC): the current one, and those from before "Answer again".</summary>
    public IEnumerable<DateTime> AnswerTimes(string track, int id) => LoadEarlier(track, id).Select(e => e.At)
        .Concat(HasContent(LoadAnswer(track, id)) ? [File.GetLastWriteTimeUtc(AnswerPath(track, id))] : []);

    /// <summary>"Answer again": the answer, with the tutor's feedback on it, moves to the earlier ones and the question starts
    /// empty. Returns null if a newer copy was saved elsewhere. An empty answer has nothing to keep, so it stays as it is.</summary>
    public WrittenWork? AnswerAgain(string track, int id, int? revision = null)
    {
        lock (SaveLock)
        {
            var work = LoadAnswer(track, id);
            if (revision is { } r && r != work.Revision) return null;
            if (!HasContent(work)) return work;
            // Kept first, then emptied: if the app stops in between, the answer is there twice, not lost.
            static string Content(string answer, Diagram? diagram) => JsonSerializer.Serialize(new { answer, diagram });
            var earlier = LoadEarlier(track, id).Where(e => Content(e.Answer, e.Diagram) != Content(work.Answer, work.Diagram)).ToList();
            earlier.Add(new(work.Answer, File.GetLastWriteTimeUtc(AnswerPath(track, id)), work.Diagram, LoadFeedback(track, id)));
            Directory.CreateDirectory(Path.GetDirectoryName(EarlierPath(track, id))!);
            Write(EarlierPath(track, id), JsonSerializer.Serialize(earlier, Pretty));
            var empty = new WrittenWork("", work.Revision + 1);
            Write(AnswerPath(track, id), JsonSerializer.Serialize(empty, Pretty));
            File.Delete(FeedbackPath(track, id));
            return empty;
        }
    }

    // Labs with a real model: the code and the scores, in one file each.

    string LabPath(Lab lab) => Path.Combine(Root, "labs", $"{lab.Key}.json");

    public LabWork LoadLab(Lab lab) => File.Exists(LabPath(lab))
        ? JsonSerializer.Deserialize<LabWork>(File.ReadAllText(LabPath(lab)), Practice.Problems.Json)!
        : new LabWork(lab.Starter, 0);

    void WriteLab(Lab lab, LabWork work)
    {
        Directory.CreateDirectory(Path.Combine(Root, "labs"));
        Write(LabPath(lab), JsonSerializer.Serialize(work, Pretty));
    }

    /// <summary>Returns null if a newer copy was saved elsewhere, for example in another tab.</summary>
    public LabWork? SaveLab(Lab lab, string code, int revision)
    {
        lock (SaveLock)
        {
            var work = LoadLab(lab);
            if (work.Revision != revision) return null;
            if (work.Code == code) return work;
            work = work with { Code = code, Revision = revision + 1 };
            WriteLab(lab, work);
            return work;
        }
    }

    /// <summary>The score of a Submit. The best one stays until a higher score.</summary>
    public LabWork SaveLabScore(Lab lab, LabScore score)
    {
        lock (SaveLock)
        {
            var work = LoadLab(lab);
            work = work with { Last = score, Best = work.Best is { } best && best.Passed >= score.Passed ? best : score };
            WriteLab(lab, work);
            return work;
        }
    }

    // Feedback from an AI agent. kind is "coding" (id = problem id) or a written track such as "ai".

    public bool IsKnown(string kind, int id) =>
        kind == "coding" ? Problems.ContainsKey(id) : FindItem(kind, id) is not null;

    string FeedbackPath(string kind, int id) => Path.Combine(Directory.CreateDirectory(Path.Combine(Root, "feedback")).FullName, $"{kind}-{id}.json");

    public Feedback? LoadFeedback(string kind, int id) => IsKnown(kind, id) && File.Exists(FeedbackPath(kind, id))
        ? JsonSerializer.Deserialize<Feedback>(File.ReadAllText(FeedbackPath(kind, id)), Practice.Problems.Json)
        : null;

    public void SaveFeedback(string kind, int id, Feedback feedback) =>
        Write(FeedbackPath(kind, id), JsonSerializer.Serialize(feedback, Pretty));

    // When an AI first answered in the chat or used the tutor tools, so the page stops pointing at the chat.
    // A file, not memory, because agents such as Claude Desktop run the tools in their own process.

    string AgentPath => Path.Combine(Root, "agent.json");

    public bool AgentConnected => File.Exists(AgentPath);

    public void AgentUsed()
    {
        if (!File.Exists(AgentPath))
            Write(AgentPath, JsonSerializer.Serialize(new { FirstUsed = DateTime.UtcNow }, Pretty));
    }
}
