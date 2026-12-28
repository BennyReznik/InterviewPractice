using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Practice;

/// <summary>What the page receives during a run, as server-sent events. "case": one example is finished. "compile": the code
/// doesn't compile, so no model was called. "done": the score. "error": the model couldn't answer, so there is no score.</summary>
public record LabEvent(string Type, LabCaseResult? Case = null, LabTotals? Totals = null, List<Diagnostic>? Diagnostics = null, string? Text = null);

/// <summary>Text, Expected, Actual and Replies are null for a hidden example. Error: what the code threw.</summary>
public record LabCaseResult(string Id, string About, bool Hidden, bool Passed, string? Text, JsonNode? Expected, JsonNode? Actual,
    List<string>? Replies, string? Error, int Calls, long InputTokens, long OutputTokens, double Cost, double Seconds);

public record LabTotals(int Passed, int Total, int PassMark, bool Submit, bool Reached, int Calls, long InputTokens, long OutputTokens, double Cost);

/// <summary>
/// Runs a lab: each example in a process of its own, a few at a time. The code runs there and asks for each model call over
/// its standard output; this class makes the call and writes the reply back. Only the time the code itself takes is limited
/// to a few seconds: a model needs longer.
/// </summary>
public static class LabRunner
{
    const int AtOnce = 4; // each call starts Claude Code, which needs memory of its own
    static readonly TimeSpan CodeLimit = TimeSpan.FromSeconds(10);

    public static async Task<LabTotals?> RunAsync(Lab lab, string code, bool submit, Func<List<LabMessage>, CancellationToken, Task<LabReply>> ask,
        Func<LabEvent, Task> emit, CancellationToken token)
    {
        var (assembly, diagnostics) = Judge.Compile(lab.Project, code);
        if (assembly is null) { await emit(new("compile", Diagnostics: diagnostics)); return null; }

        var request = new ChildRequest(Convert.ToBase64String(assembly), Project.TestsMethod, [], null, Type: Project.TestsClass, Lab: true);
        var cases = lab.Cases.Where(c => submit || !c.Hidden).ToList();
        var results = new ConcurrentBag<LabCaseResult>();
        using var oneEvent = new SemaphoreSlim(1);
        try
        {
            await Parallel.ForEachAsync(cases, new ParallelOptions { MaxDegreeOfParallelism = AtOnce, CancellationToken = token }, async (c, stop) =>
            {
                var result = await RunCaseAsync(lab, request, c, ask, stop);
                results.Add(result);
                await oneEvent.WaitAsync(stop);
                try { await emit(new("case", result.Hidden ? result with { Text = null, Expected = null, Actual = null, Replies = null, Error = null } : result)); }
                finally { oneEvent.Release(); }
            });
        }
        catch (LabModelException e)
        {
            await emit(new("error", Text: e.Message));
            return null;
        }
        var passed = results.Count(r => r.Passed);
        var totals = new LabTotals(passed, cases.Count, lab.PassMark, submit, submit && passed >= lab.PassMark, results.Sum(r => r.Calls),
            results.Sum(r => r.InputTokens), results.Sum(r => r.OutputTokens), results.Sum(r => r.Cost));
        await emit(new("done", Totals: totals));
        return totals;
    }

    static async Task<LabCaseResult> RunCaseAsync(Lab lab, ChildRequest request, LabCase c,
        Func<List<LabMessage>, CancellationToken, Task<LabReply>> ask, CancellationToken token)
    {
        var replies = new List<LabReply>();
        var timer = Stopwatch.StartNew();
        LabCaseResult Result(bool passed, JsonNode? actual, string? error) => new(c.Id, c.About, c.Hidden, passed, c.Text, c.Expected, actual,
            replies.Select(r => r.Text).ToList(), error, replies.Count, replies.Sum(r => r.InputTokens), replies.Sum(r => r.OutputTokens),
            replies.Sum(r => r.Cost), Math.Round(timer.Elapsed.TotalSeconds, 1));

        using var process = Process.Start(Judge.ChildProcess("0x10000000"))!; // 256 MB
        var stderr = process.StandardError.ReadToEndAsync(CancellationToken.None);
        try
        {
            await process.StandardInput.WriteLineAsync(JsonSerializer.Serialize(request with { Tests = [new JsonArray(c.Text)] }, Problems.Json).AsMemory(), token);
            await process.StandardInput.FlushAsync(token);
            while (true)
            {
                string? line;
                try { line = await process.StandardOutput.ReadLineAsync(token).AsTask().WaitAsync(CodeLimit, token); }
                catch (TimeoutException) { return Result(false, null, $"Your code took longer than {CodeLimit.TotalSeconds:0} seconds, without the model's time. A loop may never end."); }
                if (line is null)
                {
                    var why = await Task.WhenAny(stderr, Task.Delay(1000, token)) == stderr ? stderr.Result.Trim() : "";
                    return Result(false, null, "Your code crashed the process. " + (why.Length > 600 ? why[..600] + "…" : why));
                }
                if (!line.StartsWith('{')) continue; // "ready"
                var reply = JsonSerializer.Deserialize<ChildReply>(line, Problems.Json)!;
                if (reply.Ask is null)
                    return Result(reply.Ok && JsonNode.DeepEquals(reply.Result, c.Expected), reply.Result, reply.Error);

                JsonObject answer;
                var messages = JsonSerializer.Deserialize<List<LabMessage>>(reply.Ask, Problems.Json)!;
                if (replies.Count >= lab.MaxCalls) answer = new() { ["error"] = $"The model may be called at most {lab.MaxCalls} times for one message." };
                else if (messages.LastOrDefault() is not { Role: "User" } last || string.IsNullOrWhiteSpace(last.Text)) answer = new() { ["error"] = "The last message must be from the User, and not empty." };
                else
                {
                    replies.Add(await ask(messages, token));
                    answer = new() { ["text"] = replies[^1].Text };
                }
                await process.StandardInput.WriteLineAsync(answer.ToJsonString().AsMemory(), token);
                await process.StandardInput.FlushAsync(token);
            }
        }
        catch (IOException) { return Result(false, null, "Your code crashed the process."); }
        finally
        {
            try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
        }
    }
}
