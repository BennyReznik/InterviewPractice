using System.ComponentModel;
using System.Text.Json;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Practice;

/// <summary>
/// The MCP (Model Context Protocol) server that lets an AI agent act as the tutor: it reads what the user
/// wrote and saves feedback, which the app shows next to the answer. The same tools are offered over HTTP
/// (at /mcp while the app runs) and over stdio ("InterviewPractice mcp"), for agents that start a program.
/// </summary>
public static class Tutor
{
    const string Instructions = """
        You are a tutor for someone practicing for technical interviews with the InterviewPractice app.
        Help them learn to solve problems themselves; don't solve problems for them.
        To review: call get_latest for what they last ran or wrote, read it, then call
        save_feedback so the feedback appears in the app. Call get_review_guide for how to review.
        """;

    public static IMcpServerBuilder AddMcp(IServiceCollection services) =>
        services.AddMcpServer(o =>
        {
            o.ServerInfo = new Implementation { Name = "interview-practice", Version = "1.0" };
            o.ServerInstructions = Instructions;
        }).WithTools<TutorTools>();

    /// <summary>"InterviewPractice mcp": the tools over stdio. It reads and writes the same work folder as the app.</summary>
    public static async Task RunStdioAsync(string[] args)
    {
        var builder = Host.CreateApplicationBuilder(args);
        // stdout carries the protocol, so every log goes to stderr, and to the same daily file as the app.
        builder.Logging.AddConsole(o => o.LogToStandardErrorThreshold = LogLevel.Trace);
        var store = new WorkStore(WorkStore.DefaultRoot(local: true));
        builder.Logging.AddProvider(new FileLoggerProvider(store.Root));
        FileLoggerProvider.QuietLibraries(builder.Logging);
        builder.Services.AddSingleton(store);
        AddMcp(builder.Services).WithStdioServerTransport();
        await builder.Build().RunAsync();
    }
}

[McpServerToolType]
public sealed class TutorTools
{
    const string Guide = """
        How to review, as a tutor (keep it short and plain; use tables for traces):

        CODING (kind "coding"): "language" is csharp or javascript; keep to that language. Check, in this order
        1. Test results: for each failure, show input, expected and actual, and explain the cause.
        2. The code: point at the line and say what goes wrong. Ask a question or give a hint before giving
           the fix. Show a full solution only if they ask, or after several attempts at the same bug.
        3. The trace table, row by row, against what the code really does on the trace input (tracePrompt,
           traceColumns). Tests don't catch trace mistakes. Watch for inner-loop steps written as separate
           rows when the prompt asks for one row per outer step.
        4. Time and space complexity: hidden copies (ToLower, ToCharArray, Substring, Split; in JavaScript slice, spread,
           split, toLowerCase) make space O(n);
           answers must include every size (O(n · k log k), O(n + q)); the output array doesn't count as
           extra space only if they say so.
        5. Answers to the follow-up questions (questions), once the solution passes. Don't answer an empty
           one for them; ask them to try first.
        6. mistakeNote (in get_coding_problem, not get_latest), when there is one, is what they wrote went wrong,
           for their next review. Once the solution passes, compare it with this attempt:
           say if the same mistake came back, and suggest a clearer line if it's vague.
        When skippedTraceAndQuestions is true, they chose to skip the trace table and the follow-up questions: skip
        3 and 5, and don't ask for them.
        When watchedSimulation or sawSolutionCode is true, they watched the reference solution run step by step (and,
        with sawSolutionCode, saw its code). Check that they understand it: ask them to explain why it works.
        When sawSlowerSolution is true, they opened a slower solution, such as brute force: ask what makes theirs faster.
        A real-world task (projectFiles isn't null) has no trace table or complexities, so skip 3 and 4. Review it
        like a colleague's pull request: rules from the description that are missed, edge cases, readable names and small
        steps, and whether it uses what the project already has instead of writing it again.
        Then say what's good, and optional style improvements separately from bugs.

        WRITTEN (kind is the track, such as "ai" or "design"): say which key points the answer covers, what's
        missing or wrong, and whether it sounds concrete (a real example) or generic. Give a stronger version
        of about 30 seconds spoken, built from their words, and one follow-up question an interviewer would ask.
        For system design, "diagram" lists every arrow and any unconnected box: check for missing parts (load
        balancer, cache, queue, storage), wrong arrow directions, single points of failure, and whether the
        explanation matches the diagram. Suggest at most two or three changes.

        HINTS: if they ask for a hint, give one small hint (a question, a small input to trace, or the name of
        the idea), not the solution. hintsUsed lists the app's built-in hints they already opened.

        Then call save_feedback with your review, so it appears in the app next to their work.

        THE TIMER: when submitCheck.status is "waiting", the timer is held until you say whether the submitted trace table
        and answers are right. After checking them (3 and 5), call save_check with submitCheck.revision. Say
        "right" only when every row and every answer is right; different wording is fine. A "wrong" can be corrected with
        another call.
        """;

    [McpServerTool(Name = "get_review_guide"), Description("How to review the user's work as a tutor: what to check for code, traces, complexity, written answers and design diagrams. Read it before your first review.")]
    public static string GetReviewGuide() => Guide;

    [McpServerTool(Name = "get_latest"), Description("What the user most recently ran, submitted, or wrote. For code: problem, code, complexities, trace, test results and follow-up answers. For a written question: question, key points, answer and diagram. kind and problemId (or trackId and id) say what to pass to save_feedback.")]
    public static string GetLatest(WorkStore store, ILogger<TutorTools> log)
    {
        store.AgentUsed();
        log.LogInformation("Agent read the latest work");
        return store.Latest() ?? "Nothing yet. Ask the user to run their code, or to write an answer to a written question.";
    }

    [McpServerTool(Name = "list_items"), Description("Everything in the app: coding problems with their status (new, started, solved, due for review) and written questions with whether they've been answered.")]
    public static string ListItems(WorkStore store)
    {
        store.AgentUsed();
        var today = DateOnly.FromDateTime(DateTime.Now);
        return JsonSerializer.Serialize(new
        {
            Coding = store.Problems.Values.OrderBy(p => p.Lesson, StringComparer.Ordinal).ThenBy(p => p.Order)
                .Select(p => new { p.Id, p.Title, p.Lesson, Status = store.StatusOf(p, today) }),
            Written = store.Tracks.Values.Select(t => new
            {
                TrackId = t.Track, t.Title,
                Items = t.Items.Select(i => new { i.Id, i.Group, i.Question, Answered = WorkStore.HasContent(store.LoadAnswer(t.Track, i.Id)) })
            })
        }, WorkStore.Pretty);
    }

    [McpServerTool(Name = "get_coding_problem"), Description("One coding problem: description, the user's current code, complexities, trace table, follow-up answers, hints used, and their newest submission with test results.")]
    public static string GetCodingProblem(WorkStore store, ILogger<TutorTools> log, [Description("The problem id, such as 1 for Two Sum")] int problemId)
    {
        store.AgentUsed();
        // Mistakes in the arguments get a plain answer, not an exception, so the log keeps errors for real failures.
        if (!store.Problems.TryGetValue(problemId, out var p)) return $"Not found: there's no coding problem {problemId}. Call list_items to see them.";
        log.LogInformation("Agent read coding problem {Id}", problemId);
        return JsonSerializer.Serialize(WorkSummary.Coding(store, p), WorkStore.Pretty);

    }

    [McpServerTool(Name = "get_written_answer"), Description("One written answer: the question, the key points of a good answer, the user's answer, and for system design the diagram as a list of arrows.")]
    public static string GetWrittenAnswer(WorkStore store, ILogger<TutorTools> log,
        [Description("The track: \"ai\" for AI questions or \"design\" for system design")] string track,
        [Description("The question id within the track")] int id)
    {
        store.AgentUsed();
        if (store.FindItem(track, id) is null) return $"Not found: there's no question {id} in \"{track}\". Call list_items to see them.";
        log.LogInformation("Agent read written answer {Track} {Id}", track, id);
        return JsonSerializer.Serialize(WorkSummary.Written(store, track, id), WorkStore.Pretty);
    }

    [McpServerTool(Name = "save_feedback"), Description("Save your review so the user sees it in the app, next to that problem or answer. It replaces any earlier feedback on the same item. Plain text or simple Markdown.")]
    public static string SaveFeedback(WorkStore store, ILogger<TutorTools> log,
        [Description("\"coding\" for a coding problem, or the written track (\"ai\" or \"design\")")] string kind,
        [Description("The problem id for coding, or the question id for a written track")] int id,
        [Description("Your feedback for the user")] string feedback,
        [Description("Your name, such as Claude, shown with the feedback")] string? agent = null)
    {
        store.AgentUsed();
        var problem = !store.IsKnown(kind, id) ? $"There's nothing called {kind} {id}. Use the kind and id from get_latest or list_items."
            : string.IsNullOrWhiteSpace(feedback) ? "The feedback is empty."
            : feedback.Length > WorkStore.MaxFeedback ? "The feedback is too long."
            : null;
        if (problem is not null)
        {
            log.LogWarning("Agent's feedback for {Kind} {Id} refused: {Reason}", kind, id, problem);
            return "Not saved: " + problem;
        }
        store.SaveFeedback(kind, id, new Feedback(feedback, DateTime.UtcNow, agent));
        log.LogInformation("Agent {Agent} saved feedback for {Kind} {Id} ({Length} characters)", agent ?? "(unnamed)", kind, id, feedback.Length);
        return "Saved. The user sees it in the app now.";
    }

    [McpServerTool(Name = "save_check"), Description("Say whether the trace table and the follow-up answers of a submission are right, when its submitCheck.status is \"waiting\". Both right stops the user's timer; otherwise it goes on.")]
    public static string SaveCheck(WorkStore store, ILogger<TutorTools> log,
        [Description("The problem id")] int problemId,
        [Description("submitCheck.revision of the submission you checked")] int revision,
        [Description("Whether every row of the trace table is right; true for a real-world task, which has none")] bool traceCorrect,
        [Description("Whether every follow-up question is answered correctly")] bool answersCorrect,
        [Description("When something is wrong: one or two sentences on which row or question to look at again, as a hint, not the answer")] string? note = null,
        [Description("Your name, such as Claude")] string? agent = null)
    {
        store.AgentUsed();
        if (!store.Problems.TryGetValue(problemId, out var p)) return $"Not found: there's no coding problem {problemId}.";
        if (SubmitChecks.Decide(store, p, new(revision, traceCorrect, answersCorrect, note, agent)) is { } problem)
        {
            log.LogWarning("Agent's check of problem {Id} refused: {Reason}", problemId, problem);
            return "Not saved: " + problem;
        }
        log.LogInformation("Agent {Agent} checked problem {Id}: trace {Trace}, answers {Answers}", agent ?? "(unnamed)", problemId, traceCorrect, answersCorrect);
        return traceCorrect && answersCorrect ? "Saved. The timer stopped." : "Saved. The timer goes on until they submit it right.";
    }
}
