namespace Practice;

/// <summary>The runner container (Docker): runs code sent by the website, with no internet access.</summary>
public static class RunnerApp
{
    public static void Run()
    {
        var app = WebApplication.CreateBuilder().Build();
        var problems = Problems.Load();
        var runner = new CodeRunner(local: true, problems);

        app.MapPost("/run", async (RunRequest r) => !problems.TryGetValue(r.ProblemId, out var problem)
            ? Results.NotFound()
            : Results.Json(await runner.RunHereAsync(problem, r), Problems.Json));
        app.Run();
    }
}
