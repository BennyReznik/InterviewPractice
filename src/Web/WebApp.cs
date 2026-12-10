using System.Diagnostics;
using System.Text.Json;

namespace Practice;

public record ClientError(string? Message, string? Source, int? Line, string? Stack);

public static class WebApp
{
    public const int LocalPort = 5191; // Docker uses 5190, so both can run at once

    /// <summary>
    /// The site. local: one program on this computer that also runs your code, for the downloaded version.
    /// Otherwise (Docker), code runs in the separate runner container, which has no internet access.
    /// </summary>
    /// <returns>The exit code: 1 when the site couldn't start because its address is in use.</returns>
    public static int Run(bool local, string[] args)
    {
        WebApplication app;
        string url;
        try { (app, url) = Build(local, args); }
        catch (Exception e) when (local)
        {
            // Without a window (see DesktopWindow.cs) nothing would say why it didn't start.
            DesktopWindow.Tell($"InterviewPractice couldn't start: {e.Message}");
            return 1;
        }
        try
        {
            app.Run();
            return 0;
        }
        catch (IOException e) when (local && e.InnerException is Microsoft.AspNetCore.Connections.AddressInUseException)
        {
            // Usually InterviewPractice is already running, for example after a second double-click: open it.
            if (IsInterviewPractice(url))
            {
                if (args.Contains("--no-browser")) Console.WriteLine($"InterviewPractice is already running at {url}.");
                else
                {
                    Console.WriteLine($"InterviewPractice is already running at {url}, so it opens there.");
                    DesktopWindow.OpenBrowser(url);
                }
                return 0;
            }
            DesktopWindow.Tell($"""
                InterviewPractice couldn't start: {url} is already in use by another program.
                Close that program, or start InterviewPractice on another port from a terminal:
                InterviewPractice --urls http://localhost:5192
                """);
            return 1;
        }
    }

    /// <summary>Whether the address answers as InterviewPractice (see /api/app).</summary>
    static bool IsInterviewPractice(string url)
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
            var json = http.GetStringAsync($"{url.TrimEnd('/')}/api/app").GetAwaiter().GetResult();
            return System.Text.Json.Nodes.JsonNode.Parse(json)?["name"]?.GetValue<string>() == "InterviewPractice";
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException) { return false; }
    }

    /// <summary>The site, ready to start. The checks start it themselves, on a free port with a scratch work folder.</summary>
    public static (WebApplication App, string Url) Build(bool local, string[] args)
    {
        var openBrowser = local && !args.Contains("--no-browser");
        // When it opened the page itself, the downloaded version stops when you close that page (unless --keep-running).
        var watch = openBrowser && !args.Contains("--keep-running") ? new PageWatch(TimeSpan.FromSeconds(10)) : null;
        args = args.Where(a => a is not ("--no-browser" or "--keep-running")).ToArray();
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
        // Code runs one test run at a time: in this process when local, otherwise in the runner container.
        builder.Services.AddSingleton(sp => new CodeRunner(local, store.Problems, sp.GetRequiredService<IHttpClientFactory>()));
        builder.Services.AddSingleton<CodingPractice>();
        // AI agents connect here (Model Context Protocol) to read answers and leave feedback.
        Tutor.AddMcp(builder.Services).WithHttpTransport(o => o.Stateless = true);
        var url = $"http://localhost:{LocalPort}";
        if (local && Environment.GetEnvironmentVariable("ASPNETCORE_URLS") is null && !args.Any(a => a.StartsWith("--urls")))
            builder.WebHost.UseUrls(url);
        else if (builder.Configuration["urls"]?.Split(';').FirstOrDefault() is { Length: > 0 } given)
            url = given.Replace("0.0.0.0", "localhost").Replace("127.0.0.1", "localhost"); // the address it will use
        var app = builder.Build();
        var problems = store.Problems;
        var tracks = store.Tracks;
        // What happened, never what was written: problem ids, results and timings, not code or answers.
        var log = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("App");
        app.Lifetime.ApplicationStarted.Register(() =>
        {
            log.LogInformation("Started {Mode}, version {Version}, at {Urls}. Work folder {Root}, logs in {Logs}",
                local ? "the downloaded version" : "in Docker", typeof(WebApp).Assembly.GetName().Version, string.Join(", ", app.Urls), store.Root, fileLog.Folder);
            if (WorkFolder.CopiedFrom is { } from) log.LogInformation("Copied the work from an older copy of the app in {From}", from);
        });
        app.Lifetime.ApplicationStopping.Register(() => log.LogInformation("Stopping"));

        var practice = app.Services.GetRequiredService<CodingPractice>();
        // A practice action that didn't go through, as the page expects it: 400 with a message, 409 when the
        // work was changed in another tab, 503 when the code couldn't be run (the work is saved, so its revision).
        static IResult NotDone(RunOutcome o) => o.Outcome switch
        {
            Outcome.Conflict => Results.Conflict(),
            Outcome.RunnerDown => Results.Json(new { error = o.Error, o.Revision }, statusCode: 503),
            _ => Results.BadRequest(new { error = o.Error })
        };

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
        app.MapPost("/api/lang/format", async (CodeText c, CancellationToken token) =>
            c.Code.Length > LanguageService.MaxCode ? Results.BadRequest() : Results.Ok(new { Code = await LanguageService.FormatAsync(c, token) }));
        _ = LanguageService.WarmUpAsync();

        // Connecting another AI app over MCP, in the "Connect another AI app" dialog: the agents, and setting one up.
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
        // The reply comes as server-sent events (see ChatEvent), so it appears as it's written.
        app.MapPost("/api/chat", async (ChatRequest r, HttpContext ctx) =>
        {
            var problem = !local ? "The chat needs the downloaded version: Docker can't run the AI agents on your computer."
                : string.IsNullOrWhiteSpace(r.Message) || r.Message.Length > Chat.MaxMessage ? "Write a message of up to 4,000 characters."
                : !store.IsKnown(r.Kind, r.Id) ? "Open a problem or question first."
                : null;
            if (problem is not null)
            {
                ctx.Response.StatusCode = 400;
                await ctx.Response.WriteAsJsonAsync(new { error = problem });
                return;
            }
            log.LogInformation("Chat with {Agent} about {Kind} {Id}", r.Agent, r.Kind, r.Id);
            ctx.Response.ContentType = "text/event-stream";
            var timer = Stopwatch.StartNew();
            string? failed = null;
            async Task Emit(ChatEvent e)
            {
                if (e.Type == "error") failed = e.Text;
                if (e.Type == "tool") log.LogInformation("Chat: {Agent} is {Doing}", r.Agent, e.Text?.ToLowerInvariant());
                await ctx.Response.WriteAsync($"data: {JsonSerializer.Serialize(e, Problems.Json)}\n\n", ctx.RequestAborted);
                await ctx.Response.Body.FlushAsync(ctx.RequestAborted);
            }
            try
            {
                await Chat.StreamAsync(r.Agent, Chat.Prompt(store, r, tools: Chat.UsesTools(r.Agent)), $"http://{ctx.Request.Host}/mcp", Emit, ctx.RequestAborted);
            }
            catch (OperationCanceledException)
            {
                log.LogInformation("Chat with {Agent} stopped after {Seconds} s", r.Agent, timer.Elapsed.TotalSeconds.ToString("0"));
                return;
            }
            if (failed is null)
            {
                store.AgentUsed(); // the "Start here" box has done its job
                log.LogInformation("Chat with {Agent} answered in {Seconds} s", r.Agent, timer.Elapsed.TotalSeconds.ToString("0"));
            }
            else log.LogWarning("Chat with {Agent} failed: {Reason}", r.Agent, failed);
        });

        // A newer release on GitHub, for the downloaded version: 200 with its version, page and zip, or 204.
        var updates = local ? new Updates(new HttpClient { Timeout = TimeSpan.FromSeconds(5) }, typeof(WebApp).Assembly.GetName().Version!,
            System.Runtime.InteropServices.RuntimeInformation.RuntimeIdentifier) : null;
        app.MapGet("/api/update", async () => updates is not null && await updates.CheckAsync() is { } newer
            ? Results.Ok(new { newer.Version, newer.Url, newer.Download, Current = typeof(WebApp).Assembly.GetName().Version!.ToString(3) })
            : Results.NoContent());

        // Which app this is, so a second copy can tell it's already running; and for the downloaded version, where the
        // work is saved and whether it was copied from an older copy. The page says that once, as there's no window.
        app.MapGet("/api/app", () => new
        {
            Name = "InterviewPractice",
            WorkFolder = local ? store.Root : null,
            CopiedFrom = local ? WorkFolder.CopiedFrom : null,
        });

        // Whether an AI has answered in the chat or used the tutor tools yet; until then the page points at the chat.
        app.MapGet("/api/agent-status", () => new { Connected = store.AgentConnected });

        // Each page says when it opens and closes, so the downloaded version can stop when its last page is closed.
        app.MapPost("/api/page/{id}/{state:regex(^(open|closed)$)}", (string id, string state) =>
        {
            if (!PageWatch.IsValidId(id)) return Results.BadRequest();
            if (state == "open") watch?.Opened(id, DateTime.UtcNow);
            else watch?.Closed(id, DateTime.UtcNow);
            return Results.Ok();
        });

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
            var o = practice.StartReview(p, input);
            return o.Outcome == Outcome.Ok ? Results.Ok() : NotDone(o);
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
            if (store.SaveAnswer(track, id, work) is not { } saved) return Results.Conflict();
            // The answer becomes the latest work, where another AI app connected over MCP looks first.
            if (WorkStore.HasContent(saved)) store.SaveLatest(WorkSummary.Written(store, track, id));
            return Results.Ok(new { saved.Revision });
        });

        app.MapPost("/api/problems/{id:int}/run", async (int id, RunInput input) =>
        {
            if (!problems.TryGetValue(id, out var p)) return Results.NotFound();
            var o = await practice.RunAsync(p, input);
            return o.Outcome == Outcome.Ok ? Results.Json(new { o.Revision, o.Result, o.Review }, Problems.Json) : NotDone(o);
        });

        // Test ids: "example-0" for the first example, "own-0" for the first own test.
        app.MapPost("/api/problems/{id:int}/debug", async (int id, DebugInput input) =>
        {
            if (!problems.TryGetValue(id, out var p)) return Results.NotFound();
            var o = await practice.DebugAsync(p, input);
            return o.Outcome == Outcome.Ok ? Results.Json(new { o.Revision, o.Result }, Problems.Json) : NotDone(o);
        });

        if (local)
        {
            app.Lifetime.ApplicationStarted.Register(() =>
            {
                url = app.Urls.FirstOrDefault()?.Replace("127.0.0.1", "localhost") ?? url; // the real address, also with --urls
                Console.WriteLine($"InterviewPractice is running at {url}");
                Console.WriteLine($"Your work is saved in {store.Root}");
                if (WorkFolder.CopiedFrom is { } from)
                    Console.WriteLine($"Your work from the older copy in {from} was copied there. That copy is unchanged; you can delete it.");
                Console.WriteLine(watch is null ? "Close this window to stop it." : "It stops when you close its page in the browser.");
                // Opens the default browser. If that fails, the address above still works.
                if (openBrowser) DesktopWindow.OpenBrowser(url);
            });
            if (watch is not null)
            {
                var check = new Timer(_ =>
                {
                    if (!watch.ShouldStop(DateTime.UtcNow)) return;
                    log.LogInformation("Its page was closed, so the app stops");
                    Console.WriteLine("The page was closed, so InterviewPractice stopped.");
                    app.Lifetime.StopApplication();
                }, null, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
                app.Lifetime.ApplicationStopping.Register(() => check.Dispose());
            }
        }
        return (app, url);
    }
}
