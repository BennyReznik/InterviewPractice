using System.Diagnostics;
using System.Text.Json;

namespace Practice;

public record Work(string Code, string Time, string Space, string Trace, int Seconds, int Revision,
    List<List<string>>? Rows = null, List<CustomTest>? Custom = null, List<string>? Answers = null, int HintsShown = 0);
public record RunInput(Work Work, bool Submit, DateOnly Today);
public record StartReviewInput(int Revision, DateOnly Today);
public record DebugInput(Work Work, string Test);
public record ClientError(string? Message, string? Source, int? Line, string? Stack);

public static class WebApp
{
    public const int LocalPort = 5190;

    /// <summary>
    /// The site. local: one program on this computer that also runs your code, for the downloaded version.
    /// Otherwise (Docker), code runs in the separate runner container, which has no internet access.
    /// </summary>
    public static void Run(bool local, string[] args)
    {
        var openBrowser = local && !args.Contains("--no-browser");
        args = args.Where(a => a != "--no-browser").ToArray();
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { Args = args, ContentRootPath = AppContext.BaseDirectory });
        var store = new WorkStore(WorkStore.DefaultRoot(local));
        // Logs: the console (or docker logs) and a file per day in work/logs. ASP.NET's own messages only
        // from warnings up, because a line per request is noise (the page checks for feedback every few seconds).
        var fileLog = new FileLoggerProvider(store.Root);
        builder.Logging.AddProvider(fileLog);
        FileLoggerProvider.QuietLibraries(builder.Logging);
        builder.Logging.AddFilter("Microsoft.Hosting.Lifetime", LogLevel.Information);
        builder.Services.AddSingleton(store);
        builder.Services.AddHttpClient("runner", c =>
        {
            c.BaseAddress = new Uri(Environment.GetEnvironmentVariable("RUNNER_URL") ?? "http://runner:8080");
            c.Timeout = TimeSpan.FromSeconds(60);
        });
        // AI agents connect here (Model Context Protocol) to read answers and leave feedback.
        Tutor.AddMcp(builder.Services).WithHttpTransport(o => o.Stateless = true);
        var url = $"http://localhost:{LocalPort}";
        if (local && Environment.GetEnvironmentVariable("ASPNETCORE_URLS") is null && !args.Any(a => a.StartsWith("--urls")))
            builder.WebHost.UseUrls(url);
        var app = builder.Build();
        var problems = store.Problems;
        var tracks = store.Tracks;
        // What happened, never what was written: problem ids, results and timings, not code or answers.
        var log = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("App");
        app.Lifetime.ApplicationStarted.Register(() => log.LogInformation(
            "Started {Mode}, version {Version}, at {Urls}. Work folder {Root}, logs in {Logs}",
            local ? "the downloaded version" : "in Docker", typeof(WebApp).Assembly.GetName().Version, string.Join(", ", app.Urls), store.Root, fileLog.Folder));
        app.Lifetime.ApplicationStopping.Register(() => log.LogInformation("Stopping"));

        // Code runs one test run at a time: in this process when local, otherwise in the runner container.
        var gate = new SemaphoreSlim(1);
        async Task<JudgeResult> RunCode(RunRequest r)
        {
            if (!local)
            {
                var client = app.Services.GetRequiredService<IHttpClientFactory>().CreateClient("runner");
                var response = await client.PostAsJsonAsync("/run", r, Problems.Json);
                response.EnsureSuccessStatusCode();
                return (await response.Content.ReadFromJsonAsync<JudgeResult>(Problems.Json))!;
            }
            await gate.WaitAsync();
            try
            {
                var problem = problems[r.ProblemId];
                return r.DebugTest is { } test ? await Judge.DebugAsync(problem, r.Code, test) : await Judge.RunAsync(problem, r.Code, r.Submit, r.Custom);
            }
            finally { gate.Release(); }
        }
        var runnerDown = local
            ? "Your code couldn't be run. Try restarting InterviewPractice."
            : "The code runner isn't available. Try: docker compose restart runner";

        // Only this computer's browser pages may use the API, not other websites.
        app.Use(async (ctx, next) =>
        {
            var origin = ctx.Request.Headers.Origin.ToString();
            if (ctx.Request.Host.Host is not ("localhost" or "127.0.0.1") ||
                (origin != "" && origin != $"http://{ctx.Request.Host}"))
            {
                ctx.Response.StatusCode = 403;
                return;
            }
            ctx.Response.Headers.CacheControl = "no-cache";
            await next();
        });
        app.UseDefaultFiles();
        app.UseStaticFiles();
        app.MapMcp("/mcp");

        // Editor help: completion, parameter hints and errors while typing. Analysis only, nothing runs.
        app.MapPost("/api/lang/complete", async (CodePosition p, CancellationToken token) =>
            p.Code.Length > LanguageService.MaxCode ? Results.BadRequest() : Results.Ok(await LanguageService.CompleteAsync(p, token)));
        app.MapPost("/api/lang/signature", async (CodePosition p, CancellationToken token) =>
            p.Code.Length > LanguageService.MaxCode ? Results.BadRequest() : Results.Ok(await LanguageService.SignatureAsync(p, token)));
        app.MapPost("/api/lang/check", (CodeText c) =>
            c.Code.Length > LanguageService.MaxCode ? Results.BadRequest() : Results.Ok(LanguageService.Check(c.Code)));
        app.MapPost("/api/lang/classify", async (CodeText c, CancellationToken token) =>
            c.Code.Length > LanguageService.MaxCode ? Results.BadRequest() : Results.Ok(await LanguageService.ClassifyAsync(c, token)));
        app.MapPost("/api/lang/rename", async (RenameRequest r, CancellationToken token) =>
            r.Code.Length > LanguageService.MaxCode ? Results.BadRequest() : Results.Ok(await LanguageService.RenameAsync(r, token)));
        _ = LanguageService.WarmUpAsync();

        // Connecting an AI agent, in the "AI tutor" dialog: the agents, and setting one up.
        // AGENT_SETUP_HOME (for testing) points the setup at another folder instead of the real home folder.
        AgentSetup Agents(HttpRequest request) => new($"http://{request.Host}/mcp", local ? Environment.ProcessPath : null, local,
            Environment.GetEnvironmentVariable("AGENT_SETUP_HOME"));
        app.MapGet("/api/agents", (HttpRequest request) => new { McpUrl = $"http://{request.Host}/mcp", Local = local, Agents = Agents(request).List() });
        app.MapPost("/api/agents/{id}/setup", (string id, HttpRequest request) =>
        {
            var (ok, message) = Agents(request).SetUp(id);
            if (ok) log.LogInformation("Set up agent {Agent}: {Message}", id, message);
            else log.LogWarning("Couldn't set up agent {Agent}: {Message}", id, message);
            return Results.Ok(new { ok, message });
        });

        // The chat window: your message goes to an agent's command-line tool on this computer (not in Docker).
        app.MapGet("/api/chat/agents", () => new { Local = local, Agents = Chat.Agents(local) });
        app.MapPost("/api/chat", async (ChatRequest r, ILogger<TutorTools> tutorLog, CancellationToken token) =>
        {
            if (!local) return Results.BadRequest(new { error = "The chat needs the downloaded version: Docker can't run the AI agents on your computer." });
            if (string.IsNullOrWhiteSpace(r.Message) || r.Message.Length > Chat.MaxMessage) return Results.BadRequest(new { error = "Write a message of up to 4,000 characters." });
            if (!store.IsKnown(r.Kind, r.Id)) return Results.BadRequest(new { error = "Open a problem or question first." });
            log.LogInformation("Chat with {Agent} about {Kind} {Id}", r.Agent, r.Kind, r.Id);
            var (ok, text) = await Chat.AskAsync(r.Agent, Chat.Prompt(store, tutorLog, r), token);
            if (!ok) log.LogWarning("Chat with {Agent} failed: {Reason}", r.Agent, text);
            return ok ? Results.Ok(new { reply = text }) : Results.BadRequest(new { error = text });
        });

        // Whether an agent has used the tutor tools yet; until then the page points at the "AI tutor" button.
        app.MapGet("/api/agent-status", () => new { Connected = store.AgentConnected });

        app.MapGet("/api/feedback/{kind}/{id:int}", (string kind, int id) =>
            store.LoadFeedback(kind, id) is { } f ? Results.Ok(f) : Results.NoContent());

        // Errors in the page's JavaScript, so they show up in the log too.
        app.MapPost("/api/client-error", (ClientError e) =>
        {
            static string Cut(string? s, int max) => s is null ? "" : s.Length <= max ? s : s[..max] + "…";
            log.LogWarning("Page error: {Message} at {Source}:{Line}{Stack}", Cut(e.Message, 500), Cut(e.Source, 200), e.Line,
                string.IsNullOrEmpty(e.Stack) ? "" : Environment.NewLine + Cut(e.Stack, 2000));
            return Results.Ok();
        });

        app.MapGet("/api/problems", (DateOnly today) => problems.Values.OrderBy(p => p.Lesson, StringComparer.Ordinal).ThenBy(p => p.Order).ThenBy(p => p.Id)
            .Select(p => new { p.Id, p.Title, p.Lesson, Status = store.StatusOf(p, today), store.LoadReview(p)?.Due }));

        app.MapGet("/api/problems/{id:int}", (int id) => !problems.TryGetValue(id, out var p)
            ? Results.NotFound()
            : Results.Ok(new { p.Id, p.Title, p.Lesson, p.Description, Variants = p.Variants ?? [], p.Starter, p.TracePrompt, p.TraceColumns, p.TraceRows, TraceHelp = p.TraceHelp ?? [], Questions = p.Questions ?? [], Hints = p.Hints ?? [],
                ExampleInput = string.Join("\n", p.Tests[0].Args.Select(a => a?.ToJsonString() ?? "null")),
                ExampleAnswer = p.Tests[0].Expected?.ToJsonString() ?? "null",
                Examples = p.Tests.Where(t => t.Example).Select(t => $"{t.Name}: {string.Join(", ", t.Args.Select(a => a?.ToJsonString()))}"),
                Review = store.LoadReview(p), Work = store.LoadWork(p) }));

        // Opens a blank editor. The old solution and notes are kept in "attempts".
        app.MapPost("/api/problems/{id:int}/start-review", (int id, StartReviewInput input) =>
        {
            if (!problems.TryGetValue(id, out var p)) return Results.NotFound();
            lock (store.SaveLock)
            {
                if (store.LoadReview(p) is not { } review || !(review.Due <= input.Today))
                    return Results.BadRequest(new { error = "This problem is not due for review." });
                var old = store.LoadWork(p);
                if (old.Revision != input.Revision) return Results.Conflict();
                if (old.Code != p.Starter)
                {
                    var attempts = Directory.CreateDirectory(Path.Combine(store.Dir(p), "attempts")).FullName;
                    WorkStore.Write(Path.Combine(attempts, $"{DateTime.UtcNow:yyyyMMdd-HHmmssfff}-before-review.json"), JsonSerializer.Serialize(old, WorkStore.Pretty));
                }
                store.SaveWork(p, new Work(p.Starter, "", "", "", 0, old.Revision, null, old.Custom));
                store.SaveReview(p, review with { Started = true });
            }
            log.LogInformation("Review started: problem {Id} ({Title})", p.Id, p.Title);
            return Results.Ok();
        });

        app.MapPut("/api/problems/{id:int}/work", (int id, Work work) =>
        {
            if (!problems.TryGetValue(id, out var p)) return Results.NotFound();
            if (store.SaveWork(p, work) is { } saved) return Results.Ok(new { saved.Revision });
            log.LogInformation("Save refused for problem {Id}: it was changed in another tab", id);
            return Results.Conflict();
        });

        // Written questions, such as AI and system design questions. Answers are saved in work/{track}/{id}.json.
        app.MapGet("/api/written", () => tracks.Values.Select(t => new { t.Track, t.Title }));

        app.MapGet("/api/written/{track}", (string track) => !tracks.TryGetValue(track, out var t)
            ? Results.NotFound()
            : Results.Ok(new { t.Title, t.Intro, t.Diagram, Items = t.Items.Select(i => new { i.Id, i.Group, i.Question, Answered = WorkStore.HasContent(store.LoadAnswer(track, i.Id)) }) }));

        app.MapGet("/api/written/{track}/{id:int}", (string track, int id) =>
        {
            if (store.FindItem(track, id) is not { } item) return Results.NotFound();
            var work = store.LoadAnswer(track, id);
            return Results.Ok(new { item.Id, item.Group, item.Question, item.Points, work.Answer, work.Revision, work.Diagram });
        });

        app.MapPut("/api/written/{track}/{id:int}", (string track, int id, WrittenWork work) =>
        {
            if (store.FindItem(track, id) is null) return Results.NotFound();
            if (work.Answer.Length > Written.MaxAnswer) return Results.BadRequest(new { error = "That answer is too long." });
            if (Written.CheckDiagram(work.Diagram) is { } diagramError) return Results.BadRequest(new { error = diagramError });
            return store.SaveAnswer(track, id, work) is { } saved ? Results.Ok(new { saved.Revision }) : Results.Conflict();
        });

        // Puts the saved answer in latest.json, where an AI tutor looks first.
        app.MapPost("/api/written/{track}/{id:int}/review", (string track, int id) =>
        {
            if (store.FindItem(track, id) is null) return Results.NotFound();
            if (!WorkStore.HasContent(store.LoadAnswer(track, id))) return Results.BadRequest(new { error = "Write an answer first." });
            store.SaveLatest(store.DescribeAnswer(track, id));
            log.LogInformation("Written answer sent for review: {Track} {Id}", track, id);
            return Results.Ok();
        });

        app.MapPost("/api/problems/{id:int}/run", async (int id, RunInput input) =>
        {
            if (!problems.TryGetValue(id, out var p)) return Results.NotFound();
            if (input.Submit && new[] { input.Work.Time, input.Work.Space }.Any(string.IsNullOrWhiteSpace))
                return Results.BadRequest(new { error = "Fill in both complexities before submitting." });
            var fullRows = (input.Work.Rows ?? []).Count(r => r.Count == p.TraceColumns.Count && r.All(c => !string.IsNullOrWhiteSpace(c)));
            if (input.Submit && fullRows < p.TraceRows)
                return Results.BadRequest(new { error = $"Fill in at least {p.TraceRows} complete trace rows before submitting. Use - where a value does not apply." });
            var (custom, customError) = CustomTests.Parse(p, input.Work.Custom);
            if (customError is not null) return Results.BadRequest(new { error = customError });
            if (store.SaveWork(p, input.Work) is not { } saved) return Results.Conflict();

            JudgeResult result;
            var timer = Stopwatch.StartNew();
            try
            {
                result = await RunCode(new RunRequest(id, saved.Code, input.Submit, custom));
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException or System.ComponentModel.Win32Exception)
            {
                log.LogWarning(e, "Couldn't run the code for problem {Id}", id);
                return Results.Json(new { error = runnerDown, saved.Revision }, statusCode: 503);
            }
            log.LogInformation("{Action} problem {Id} ({Title}): {Status}, {Passed}/{Total} tests, {Ms} ms",
                input.Submit ? "Submit" : "Run", p.Id, p.Title, result.Status, result.Passed, result.Total, timer.ElapsedMilliseconds);

            var attempt = new
            {
                Kind = "coding", ProblemId = p.Id, Problem = p.Title, At = DateTime.UtcNow, input.Submit, result.Status, result.Passed, result.Total,
                saved.Time, saved.Space, p.TracePrompt, p.TraceColumns, saved.Rows,
                Questions = (p.Questions ?? []).Select((q, i) => new { Question = q, Answer = saved.Answers?.ElementAtOrDefault(i) ?? "" }),
                HintsUsed = (p.Hints ?? []).Take(saved.HintsShown),
                Notes = saved.Trace, saved.Seconds, saved.Code, result.Diagnostics, result.Tests
            };
            var attempts = Directory.CreateDirectory(Path.Combine(store.Dir(p), "attempts")).FullName;
            if (input.Submit) WorkStore.Write(Path.Combine(attempts, $"{DateTime.UtcNow:yyyyMMdd-HHmmssfff}.json"), JsonSerializer.Serialize(attempt, WorkStore.Pretty));
            store.SaveLatest(attempt);
            if (input.Submit && result.Status == "passed")
            {
                lock (store.SaveLock) store.SaveReview(p, Reviews.Solved(store.LoadReview(p), input.Today));
                log.LogInformation("Problem {Id} solved; next review {Due}", p.Id, store.LoadReview(p)?.Due);
            }
            return Results.Json(new { saved.Revision, Result = result, Review = store.LoadReview(p) }, Problems.Json);
        });

        // Test ids: "example-0" for the first example, "own-0" for the first own test.
        app.MapPost("/api/problems/{id:int}/debug", async (int id, DebugInput input) =>
        {
            if (!problems.TryGetValue(id, out var p)) return Results.NotFound();
            var (custom, customError) = CustomTests.Parse(p, input.Work.Custom);
            var parts = input.Test.Split('-');
            var list = parts[0] == "own" ? custom : p.Tests.Where(t => t.Example).ToList();
            if (parts.Length != 2 || !int.TryParse(parts[1], out int index) || index < 0 || index >= list.Count)
                return Results.BadRequest(new { error = customError ?? "Choose a test to debug." });
            if (store.SaveWork(p, input.Work) is not { } saved) return Results.Conflict();

            try
            {
                var result = await RunCode(new RunRequest(id, saved.Code, false, null, list[index]));
                log.LogInformation("Debug problem {Id}, test {Test}: {Status}", id, input.Test, result.Status);
                return Results.Json(new { saved.Revision, Result = result }, Problems.Json);
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException or System.ComponentModel.Win32Exception)
            {
                log.LogWarning(e, "Couldn't debug the code for problem {Id}", id);
                return Results.Json(new { error = runnerDown, saved.Revision }, statusCode: 503);
            }
        });

        if (local)
        {
            app.Lifetime.ApplicationStarted.Register(() =>
            {
                url = app.Urls.FirstOrDefault()?.Replace("127.0.0.1", "localhost") ?? url; // the real address, also with --urls
                Console.WriteLine($"InterviewPractice is running at {url}");
                Console.WriteLine($"Your work is saved in {store.Root}");
                Console.WriteLine("Close this window to stop it.");
                // Opens the default browser. If that fails, the address above still works.
                if (openBrowser)
                    try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
                    catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or PlatformNotSupportedException) { }
            });
        }
        app.Run();
    }
}
