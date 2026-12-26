namespace Practice;

public record RunRequest(int ProblemId, string Code, bool Submit, List<TestCase>? Custom, TestCase? DebugTest = null, string Lang = Languages.CSharp);

/// <summary>Thrown when the code couldn't be run at all, for example because the runner container is down.</summary>
public class RunnerUnavailableException(string message, Exception inner) : Exception(message, inner);

/// <summary>
/// Runs code one test run at a time: in this process for the downloaded version, otherwise in the runner
/// container, which has no internet access.
/// </summary>
public class CodeRunner(bool local, Dictionary<int, Problem> problems, IHttpClientFactory? http = null)
{
    readonly SemaphoreSlim gate = new(1); // one run at a time keeps timings stable

    string Unavailable => local
        ? "Your code couldn't be run. Try restarting InterviewPractice."
        : "The code runner isn't available. Try: docker compose restart runner";

    public async Task<JudgeResult> RunAsync(RunRequest r)
    {
        try
        {
            if (local) return await RunHereAsync(problems[r.ProblemId], r);
            var client = http!.CreateClient("runner");
            var response = await client.PostAsJsonAsync("/run", r, Problems.Json);
            response.EnsureSuccessStatusCode();
            return (await response.Content.ReadFromJsonAsync<JudgeResult>(Problems.Json))!;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or System.ComponentModel.Win32Exception)
        {
            throw new RunnerUnavailableException(Unavailable, e);
        }
    }

    /// <summary>Runs or debugs in this process. Also used by the runner container itself.</summary>
    public async Task<JudgeResult> RunHereAsync(Problem problem, RunRequest r)
    {
        problem = problem.In(r.Lang);
        await gate.WaitAsync();
        try
        {
            return r.DebugTest is { } test ? await Judge.DebugAsync(problem, r.Code, test) : await Judge.RunAsync(problem, r.Code, r.Submit, r.Custom);
        }
        finally { gate.Release(); }
    }
}
