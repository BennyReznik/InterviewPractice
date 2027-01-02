using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace Practice;

public record ClientError(string? Message, string? Source, int? Line, string? Stack);
public record FolderRequest(string? Start);
/// <summary>An answer in the pattern quiz. Said: the lesson picked, or null for "I don't know".</summary>
public record QuizInput(int Story, string? Said, DateOnly Today);
public record AnswerAgainInput(int Revision);
public record AnswerAllAgainInput(string? Group);

public static class WebApp
{
    public const int LocalPort = 5191; // Docker uses 5190, so both can run at once

    /// <summary>
    /// The site. local: one program on this computer that also runs your code, for the downloaded version.
    /// Otherwise (Docker), code runs in the separate runner container, which has no internet access.
    /// </summary>
    /// <returns>The exit code: 1 when the site couldn't start because its address is in use.</returns>
    public static int Run(bool local, string[] args) => Run(local, args, tookOver: false);

    static int Run(bool local, string[] args, bool tookOver)
    {
        // Started by an older version's update: it stops first, as both use the same address (see Updater).
        var (handOver, options) = HandOver.Parse(args);
        if (handOver.After is { } oldProcess) Updater.WaitForExit(oldProcess, TimeSpan.FromSeconds(30));
        WebApplication app;
        string url;
        try { (app, url) = Build(local, options, handOver); }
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
            if (Running(url) is { } running)
            {
                // An older version, for example after unzipping a new one by hand: it stops, and this one takes its place.
                if (!tookOver && running.Version is { } theirs && Version.TryParse(theirs, out var other) && other < Current && running.Pid is { } pid
                    && AskToStop(url))
                {
                    Console.WriteLine($"InterviewPractice {theirs} was running, so it stops and this version takes its place.");
                    app.DisposeAsync().AsTask().GetAwaiter().GetResult();
                    Updater.WaitForExit(pid, TimeSpan.FromSeconds(15));
                    return Run(local, args, tookOver: true);
                }
                // Versions before 1.9 can't be asked to stop.
                if (running.Version is null && Current > Updates.Unreleased)
                {
                    DesktopWindow.Tell("""
                        An older version of InterviewPractice is still running. Close its page in the browser,
                        wait 10 seconds, then start this version again. Your work is kept.
                        """);
                    return 1;
                }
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

    /// <summary>This program's version (1.0.0 when it isn't a release).</summary>
    public static Version Current { get; } = typeof(WebApp).Assembly.GetName().Version is { } v ? new(v.Major, v.Minor, Math.Max(v.Build, 0)) : Updates.Unreleased;

    /// <summary>
    /// The version the page's header shows, and its tooltip: a release's own number, or for the Docker version the
    /// release and commit it was built from (build.txt, written by the Dockerfile). Null when neither is known.
    /// </summary>
    public static (string Text, string Title)? Label { get; } = BuildLabel(Current,
        File.Exists(Path.Combine(AppContext.BaseDirectory, "build.txt")) ? File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "build.txt")) : null);

    /// <summary>
    /// The label for a version and a build.txt: "v1.9.1 2 6a357f3" is the latest tag, the commits after it, and the
    /// commit, with "-" for a part that's unknown (no tags fetched, or no .git folder).
    /// </summary>
    public static (string Text, string Title)? BuildLabel(Version current, string? build)
    {
        if (current > Updates.Unreleased) return ($"v{current.ToString(3)}", $"InterviewPractice {current.ToString(3)}. Opens Settings.");
        if ((build ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) is not [var tag, var count, var commit]
            || commit == "-")
            return null;
        if (tag == "-") return (commit, $"Built from commit {commit}.");
        var after = int.TryParse(count, out var n) ? n : 0;
        return after == 0 ? (tag, $"Built from {tag} (commit {commit}).")
            : ($"{tag}+{after}", $"Built from commit {commit}, {after} commit{(after == 1 ? "" : "s")} after {tag}.");
    }

    /// <summary>The InterviewPractice running at an address: its version and process (both null before version 1.9).</summary>
    record RunningApp(string? Version, int? Pid);

    /// <summary>The InterviewPractice at the address (see /api/app), or null if something else is there.</summary>
    static RunningApp? Running(string url)
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
            var json = System.Text.Json.Nodes.JsonNode.Parse(http.GetStringAsync($"{url.TrimEnd('/')}/api/app").GetAwaiter().GetResult());
            if (json?["name"]?.GetValue<string>() != "InterviewPractice") return null;
            return new(json["version"]?.GetValue<string>(), json["pid"]?.GetValue<int>());
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException or FormatException) { return null; }
    }

    /// <summary>Asks the InterviewPractice at the address to stop (see /api/app/stop).</summary>
    static bool AskToStop(string url)
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
            return http.PostAsync($"{url.TrimEnd('/')}/api/app/stop", null).GetAwaiter().GetResult().IsSuccessStatusCode;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { return false; }
    }

    /// <summary>The site, ready to start. The checks start it themselves, on a free port with a scratch work folder.</summary>
    public static (WebApplication App, string Url) Build(bool local, string[] args, HandOver? handOver = null)
    {
        handOver ??= new();
        var startOptions = args; // what a new version gets after an update, so it starts the same way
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
        // The daily summary, sent to Telegram. TELEGRAM_API (for testing) is another address instead of Telegram's own.
        builder.Services.AddSingleton(new TelegramApi(Environment.GetEnvironmentVariable("TELEGRAM_API")));
        builder.Services.AddSingleton(new SummaryService(Environment.GetEnvironmentVariable("SUMMARY_SERVICE")));
        builder.Services.AddSingleton<SummarySender>();
        builder.Services.AddHostedService(sp => sp.GetRequiredService<SummarySender>());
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
        // ProblemId: for a real-world task, so the types in its project are known.
        Project? ProjectOf(int? id) => id is { } i ? problems.GetValueOrDefault(i)?.Project ?? store.Labs.GetValueOrDefault(i)?.Project : null;
        app.MapPost("/api/lang/complete", async (CodePosition p, CancellationToken token) =>
            p.Code.Length > LanguageService.MaxCode ? Results.BadRequest() : Results.Ok(await LanguageService.CompleteAsync(p, token, ProjectOf(p.ProblemId))));
        app.MapPost("/api/lang/signature", async (CodePosition p, CancellationToken token) =>
            p.Code.Length > LanguageService.MaxCode ? Results.BadRequest() : Results.Ok(await LanguageService.SignatureAsync(p, token, ProjectOf(p.ProblemId))));
        app.MapPost("/api/lang/check", (CodeText c) =>
            c.Code.Length > LanguageService.MaxCode ? Results.BadRequest() : Results.Ok(LanguageService.Check(c.Code, ProjectOf(c.ProblemId))));
        app.MapPost("/api/lang/classify", async (CodeText c, CancellationToken token) =>
            c.Code.Length > LanguageService.MaxCode ? Results.BadRequest() : Results.Ok(await LanguageService.ClassifyAsync(c, token, ProjectOf(c.ProblemId))));
        app.MapPost("/api/lang/rename", async (RenameRequest r, CancellationToken token) =>
            r.Code.Length > LanguageService.MaxCode ? Results.BadRequest() : Results.Ok(await LanguageService.RenameAsync(r, token, ProjectOf(r.ProblemId))));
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

        // Labs with a real model (see LabRunner): Claude Code on this computer answers, so not in Docker.
        var labGate = new SemaphoreSlim(1); // one run at a time: each one starts several copies of Claude Code
        app.MapGet("/api/labs", () => store.Labs.Values.OrderBy(l => l.Id)
            .Select(l => new { l.Id, l.Title, l.Lesson, l.PassMark, Total = l.Cases.Count, store.LoadLab(l).Best }));
        app.MapGet("/api/labs/{id:int}", (int id) =>
        {
            if (!store.Labs.TryGetValue(id, out var lab)) return Results.NotFound();
            var work = store.LoadLab(lab);
            return Results.Ok(new
            {
                lab.Id, lab.Title, lab.Lesson, lab.Description, lab.PassMark, lab.MaxCalls, lab.Hints, lab.Starter, lab.Project!.Edit, lab.Project.Files, lab.Project.Keep,
                Examples = lab.Cases.Where(c => !c.Hidden), Total = lab.Cases.Count, work.Code, work.Revision, work.Last, work.Best,
                Local = local, Installed = local && ClaudeLabModel.Installed, ClaudeLabModel.Models,
                Setup = Chat.Agents(local).First(a => a.Id == "claude-code").Setup
            });
        });
        app.MapPut("/api/labs/{id:int}/code", (int id, LabCode input) => !store.Labs.TryGetValue(id, out var lab) ? Results.NotFound()
            : input.Code.Length > LanguageService.MaxCode ? Results.BadRequest(new { error = "The code is too long." })
            : store.SaveLab(lab, input.Code, input.Revision) is { } saved ? Results.Ok(new { saved.Revision }) : Results.Conflict());
        app.MapPost("/api/labs/{id:int}/run", async (int id, LabRunInput input, HttpContext ctx) =>
        {
            async Task Refuse(int status, string error)
            {
                ctx.Response.StatusCode = status;
                await ctx.Response.WriteAsJsonAsync(new { error });
            }
            if (!store.Labs.TryGetValue(id, out var lab)) { ctx.Response.StatusCode = 404; return; }
            if (!local) { await Refuse(400, "The labs need the downloaded version: Docker can't run Claude Code on your computer."); return; }
            if (!ClaudeLabModel.Models.Contains(input.Model)) { await Refuse(400, "Choose a model from the list."); return; }
            if (input.Code.Length > LanguageService.MaxCode) { await Refuse(400, "The code is too long."); return; }
            if (!await labGate.WaitAsync(0)) { await Refuse(400, "Another lab run is still going. Wait for it, or stop it."); return; }
            try
            {
                if (store.SaveLab(lab, input.Code, input.Revision) is not { } saved) { ctx.Response.StatusCode = 409; return; }
                ctx.Response.ContentType = "text/event-stream";
                ctx.Response.Headers["X-Revision"] = saved.Revision.ToString();
                async Task Emit(LabEvent e)
                {
                    if (e.Type == "error") log.LogWarning("Lab {Id} stopped: {Reason}", id, e.Text);
                    await ctx.Response.WriteAsync($"data: {JsonSerializer.Serialize(e, Problems.Json)}\n\n", ctx.RequestAborted);
                    await ctx.Response.Body.FlushAsync(ctx.RequestAborted);
                }
                var totals = await LabRunner.RunAsync(lab, input.Code, input.Submit, new ClaudeLabModel(input.Model).AskAsync, Emit, ctx.RequestAborted);
                if (totals is null) return;
                log.LogInformation("Lab {Id} with {Model}: {Passed} of {Total}, {Calls} model calls", id, input.Model, totals.Passed, totals.Total, totals.Calls);
                if (input.Submit) store.SaveLabScore(lab, new(totals.Passed, totals.Total, input.Model, DateTime.UtcNow));
            }
            catch (OperationCanceledException) { log.LogInformation("Lab {Id} was stopped", id); } // Stop, or the page was closed
            finally { labGate.Release(); }
        });

        // A newer release on GitHub, for the downloaded version: 200 with its version, page and zip, or 204.
        var updates = local ? new Updates(new HttpClient { Timeout = TimeSpan.FromSeconds(5) }, typeof(WebApp).Assembly.GetName().Version!,
            System.Runtime.InteropServices.RuntimeInformation.RuntimeIdentifier) : null;
        // CanInstall: "Update now" can download, check and start it (see Updater); otherwise the page links to the zip.
        app.MapGet("/api/update", async () => updates is not null && await updates.CheckAsync() is { } newer
            ? Results.Ok(new { newer.Version, newer.Url, newer.Download, Current = Current.ToString(3), CanInstall = newer is { Download: not null, Sha256: not null } })
            : Results.NoContent());

        // The in-app update: starts it in the background, and how it's going.
        var updater = local ? new Updater(new HttpClient { Timeout = Timeout.InfiniteTimeSpan }, store.Root,
            app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Update"), app.Lifetime.StopApplication, startOptions) : null;
        app.MapPost("/api/update/install", async () =>
        {
            if (updater is null || updates is null) return Results.NotFound();
            if (await updates.CheckAsync() is not { Download: not null, Sha256: not null } newer)
                return Results.BadRequest(new { error = "There's no update that the app can install. Download it from the release page." });
            return updater.Start(newer) ? Results.Ok() : Results.Conflict(new { error = "An update is already going." });
        });
        app.MapGet("/api/update/status", () => updater is null ? Results.NotFound() : Results.Ok(updater.Status));

        // Settings of the downloaded version: where new versions go, and whether the old one is removed.
        app.MapGet("/api/settings", () =>
        {
            if (updater is null) return Results.NotFound();
            var s = updater.Settings();
            return Results.Ok(new
            {
                s.Folder, s.RemoveOld, Updater.DefaultFolder, UpdateFolder = Updater.FolderFor(s), Updater.RemoveLabel,
                CanPick = FolderPicker.Available, Version = Current.ToString(3), AppFolder = Updater.AppFolder, WorkFolder = store.Root
            });
        });
        app.MapPut("/api/settings", (UpdateSettings s) =>
        {
            if (updater is null) return Results.NotFound();
            if (updater.Save(s) is { } error) return Results.BadRequest(new { error });
            log.LogInformation("Settings saved: new versions go in {Folder}, remove the old one: {RemoveOld}", Updater.FolderFor(updater.Settings()), s.RemoveOld);
            return Results.Ok();
        });
        // The system's folder window, opened by the app as the page can't; 204 when it was closed without choosing.
        app.MapPost("/api/settings/pick-folder", async (FolderRequest r) =>
        {
            if (updater is null || !FolderPicker.Available) return Results.NotFound();
            var start = r.Start is { Length: > 0 } s && Path.IsPathFullyQualified(s) && Directory.Exists(s) ? s : Updater.FolderFor(updater.Settings());
            try
            {
                return await FolderPicker.PickAsync(start, "Where should new versions of InterviewPractice go?") is { } folder
                    ? Results.Ok(new { folder }) : Results.NoContent();
            }
            catch (Exception e) when (e is COMException or InvalidOperationException or System.ComponentModel.Win32Exception or IOException)
            {
                log.LogWarning(e, "The folder window didn't open");
                return Results.BadRequest(new { error = "The folder window didn't open. Type the folder's path instead." });
            }
        });

        // Which app this is, so a second copy can tell it's already running, which version, and in which process (to
        // ask an older one to stop); and for the downloaded version, where the work is saved and whether it was copied
        // from an older copy, and what the last update did. The page says these once, as there's no window.
        app.MapGet("/api/app", () => new
        {
            Name = "InterviewPractice",
            Version = Current.ToString(3),
            Label = Label?.Text,
            LabelTitle = Label?.Title,
            Pid = local ? Environment.ProcessId : (int?)null,
            WorkFolder = local ? store.Root : null,
            CopiedFrom = local ? WorkFolder.CopiedFrom : null,
            Updated = local ? Updater.Done : null,
        });

        // A newer version started by hand asks this one to stop, so it can take its place (see Run).
        app.MapPost("/api/app/stop", () =>
        {
            if (!local) return Results.NotFound();
            log.LogInformation("A newer version asked this one to stop");
            _ = Task.Delay(300).ContinueWith(_ => app.Lifetime.StopApplication());
            return Results.Ok();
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

        // The daily summary. For the page: the calendar day. message=true: what the day's Telegram message holds.
        var sender = app.Services.GetRequiredService<SummarySender>();
        app.MapGet("/api/summary", (DateOnly date, string? timeZone, bool? message) =>
        {
            if (message == true) return sender.ForMessage(date);
            var zone = DailySummary.Zone(timeZone);
            return DailySummary.Build(store, date, DailySummary.Moment(date, default, zone), DailySummary.Moment(date.AddDays(1), default, zone), zone);
        });
        app.MapPut("/api/summary/{date}/advice", async (DateOnly date, AdviceInput input) => Done(await sender.SaveAdviceAsync(date, input)));

        // Sending it to Telegram: the bot's token, your message to the bot, and when to send (see SummarySender).
        IResult Done(string? error) => error is null ? Results.Ok(sender.State()) : Results.BadRequest(new { error });
        app.MapGet("/api/telegram", () => sender.State());
        app.MapPut("/api/telegram", async (TelegramSchedule input) => Done(await sender.ScheduleAsync(input)));
        app.MapDelete("/api/telegram", async () => Done(await sender.DisconnectAsync()));
        app.MapPost("/api/telegram/connect", async (TelegramToken input) => Done(await sender.ConnectAsync(input.Token)));
        app.MapPost("/api/telegram/check", async () => Done(await sender.CheckAsync()));
        app.MapPost("/api/telegram/send", async () => Done(await sender.SendNowAsync()));
        // Through the summary service instead, with its bot, also while this computer is off.
        app.MapPost("/api/telegram/service", async () => Done(await sender.ConnectServiceAsync()));

        // Errors in the page's JavaScript, so they show up in the log too.
        app.MapPost("/api/client-error", (ClientError e) =>
        {
            static string Cut(string? s, int max) => s is null ? "" : s.Length <= max ? s : s[..max] + "…";
            log.LogWarning("Page error: {Message} at {Source}:{Line}{Stack}", Cut(e.Message, 500), Cut(e.Source, 200), e.Line,
                string.IsNullOrEmpty(e.Stack) ? "" : Environment.NewLine + Cut(e.Stack, 2000));
            return Results.Ok();
        });

        app.MapGet("/api/problems", (DateOnly today) => problems.Values.OrderBy(p => p.Lesson, StringComparer.Ordinal).ThenBy(p => p.Order).ThenBy(p => p.Id)
            .Select(p => new { p.Id, p.Title, p.Lesson, IsTask = p.Project is not null, Status = store.StatusOf(p, today), store.LoadReview(p)?.Due }));

        // In the language the work is in: the starter, the hints and the names differ.
        app.MapGet("/api/problems/{id:int}", (int id) => problems.GetValueOrDefault(id)?.In(store.LoadWork(problems[id]).Lang) is not { } p
            ? Results.NotFound()
            : Results.Ok(new { p.Id, p.Title, p.Lesson, p.Description, p.Keep, Language = p.Lang, p.Languages,
                Project = p.Project is { } project ? new { project.Edit, project.Files } : null, Variants = p.Variants ?? [], p.Starter, p.TracePrompt, p.TraceColumns, p.TraceRows, TraceHelp = p.TraceHelp ?? [], Questions = p.Questions ?? [], Hints = p.Hints ?? [],
                ExampleInput = string.Join("\n", p.Tests[0].Args.Select(a => a?.ToJsonString() ?? "null")),
                ExampleAnswer = p.Tests[0].Expected?.ToJsonString() ?? "null",
                Examples = p.Tests.Where(t => t.Example).Select(t => $"{t.Name}: {string.Join(", ", t.Args.Select(a => a?.ToJsonString()))}"),
                HasSimulation = Simulation.Has(p), HasSolutions = p.Solutions is { Count: > 0 },
                Review = store.LoadReview(p), ReviewChoices = Reviews.Choices(store.LoadReview(p)), Mistake = store.LoadMistake(p), Work = store.LoadWork(p), Check = store.LoadCheck(p) }));

        // Opens a blank editor. The old solution and notes are kept in "attempts".
        app.MapPost("/api/problems/{id:int}/start-review", (int id, StartReviewInput input) =>
        {
            if (!problems.TryGetValue(id, out var p)) return Results.NotFound();
            var o = practice.StartReview(p, input);
            return o.Outcome == Outcome.Ok ? Results.Ok() : NotDone(o);
        });

        // "How did it go?" after a passing submit: from memory, with help, or saw the solution.
        app.MapPost("/api/problems/{id:int}/rate", (int id, RateInput input) =>
        {
            if (!problems.TryGetValue(id, out var p)) return Results.NotFound();
            var o = practice.Rate(p, input);
            return o.Outcome == Outcome.Ok ? Results.Ok(new { o.Review, ReviewChoices = Reviews.Choices(o.Review) }) : NotDone(o);
        });

        // "What went wrong?" after a passing submit, kept for the next review.
        app.MapPut("/api/problems/{id:int}/mistake", (int id, MistakeInput input) =>
        {
            if (!problems.TryGetValue(id, out var p)) return Results.NotFound();
            var o = practice.SaveMistake(p, input);
            return o.Outcome == Outcome.Ok ? Results.Ok(new { o.Mistake }) : NotDone(o);
        });

        app.MapPut("/api/problems/{id:int}/work", (int id, Work work) =>
        {
            if (!problems.TryGetValue(id, out var p)) return Results.NotFound();
            if (CodingPractice.LanguageError(p, work.Lang) is { } error) return Results.BadRequest(new { error });
            if (store.SaveWork(p, work) is { } saved) return Results.Ok(new { saved.Revision });
            log.LogInformation("Save refused for problem {Id}: it was changed in another tab", id);
            return Results.Conflict();
        });

        // The language menu above the editor. The code in the other language stays in its own file.
        app.MapPost("/api/problems/{id:int}/language", (int id, LanguageInput input) =>
        {
            if (!problems.TryGetValue(id, out var p)) return Results.NotFound();
            if (CodingPractice.LanguageError(p, input.Lang) is { } error) return Results.BadRequest(new { error });
            return store.SwitchLanguage(p, input.Lang, input.Revision) is { } saved ? Results.Ok(new { saved.Revision }) : Results.Conflict();
        });

        // The pattern quiz: a round of interview stories to name the pattern of. Problems that are due or in review are
        // left out, as the answer would give them away. scope: "solved" for problems you've solved, "all" for new ones too.
        app.MapGet("/api/quiz", (DateOnly today, string? scope) =>
        {
            var pool = problems.Values.Where(p => p.Variants is { Count: > 0 } && store.StatusOf(p, today) != "due"
                && store.LoadReview(p) is not { Started: true }).ToList();
            var solved = pool.Where(p => store.LoadReview(p) is not null).ToList();
            var results = store.LoadQuiz();
            return new { Lessons = PatternQuiz.Lessons(problems.Values), Solved = solved.Count, All = pool.Count,
                Questions = PatternQuiz.Round(scope == "all" ? pool : solved, results, Random.Shared), Summary = PatternQuiz.Summary(problems, results) };
        });

        app.MapPost("/api/quiz/{id:int}", (int id, QuizInput input) =>
        {
            if (!problems.TryGetValue(id, out var p)) return Results.NotFound();
            if (input.Story < 0 || input.Story >= (p.Variants?.Count ?? 0) || (input.Said is { } s && !PatternQuiz.Lessons(problems.Values).Contains(s)))
                return Results.BadRequest(new { error = "That isn't one of the answers." });
            var (grade, note) = PatternQuiz.Grade(p, input.Said);
            store.SaveQuizAnswer(id, grade, input.Said, input.Story, input.Today);
            log.LogInformation("Pattern quiz: problem {Id} {Grade}", id, grade);
            return Results.Ok(new { Grade = grade, Note = note, p.Lesson, p.Title, p.Pattern?.Why, Summary = PatternQuiz.Summary(problems, store.LoadQuiz()) });
        });

        // An earlier answer as the page shows it: the diagram also as lines of text.
        List<object> Earlier(string track, int id) => store.LoadEarlier(track, id)
            .Select(object (e) => new { e.Answer, e.At, e.Diagram, DiagramText = Written.Describe(e.Diagram), e.Feedback }).ToList();

        // Written questions, such as AI and system design questions. Answers are saved in work/{track}/{id}.json,
        // and the ones from before "Answer again" in work/{track}/earlier/{id}.json.
        app.MapGet("/api/written", () => tracks.Values.Select(t => new { t.Track, t.Title }));

        app.MapGet("/api/written/{track}", (string track) => !tracks.TryGetValue(track, out var t)
            ? Results.NotFound()
            : Results.Ok(new { t.Title, t.Intro, t.Diagram, Items = t.Items.Select(i => new { i.Id, i.Group, i.Question, Answered = WorkStore.HasContent(store.LoadAnswer(track, i.Id)) }) }));

        app.MapGet("/api/written/{track}/{id:int}", (string track, int id) =>
        {
            if (store.FindItem(track, id) is not { } item) return Results.NotFound();
            var work = store.LoadAnswer(track, id);
            return Results.Ok(new { item.Id, item.Group, item.Question, item.Points, work.Answer, work.Revision, work.Diagram, Earlier = Earlier(track, id) });
        });

        app.MapPost("/api/written/{track}/{id:int}/again", (string track, int id, AnswerAgainInput input) =>
        {
            if (store.FindItem(track, id) is null) return Results.NotFound();
            return store.AnswerAgain(track, id, input.Revision) is { } empty
                ? Results.Ok(new { empty.Revision, Earlier = Earlier(track, id) }) : Results.Conflict();
        });

        // Every answered question of a subject, or of the whole track without a group.
        app.MapPost("/api/written/{track}/again", (string track, AnswerAllAgainInput input) =>
        {
            if (!tracks.TryGetValue(track, out var t)) return Results.NotFound();
            var answered = t.Items.Where(i => (input.Group is null || i.Group == input.Group) && WorkStore.HasContent(store.LoadAnswer(track, i.Id))).ToList();
            foreach (var item in answered) store.AnswerAgain(track, item.Id);
            return Results.Ok(new { answered.Count });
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
            return o.Outcome == Outcome.Ok ? Results.Json(new { o.Revision, o.Result, o.Review, ReviewChoices = Reviews.Choices(o.Review), o.Complexity, o.Check }, Problems.Json) : NotDone(o);
        });

        // Whether the newest submission is all right, which stops the timer (see SubmitCheck). An AI tutor says it with PUT,
        // or with the tool save_check. DELETE lets the timer go on: Resume and Restart timer.
        app.MapGet("/api/problems/{id:int}/check", (int id) =>
            problems.TryGetValue(id, out var p) ? Results.Ok(new { Check = store.LoadCheck(p) }) : Results.NotFound());
        app.MapDelete("/api/problems/{id:int}/check", (int id) =>
        {
            if (!problems.TryGetValue(id, out var p)) return Results.NotFound();
            lock (store.SaveLock) store.SaveCheck(p, null);
            return Results.Ok(new { });
        });
        app.MapPut("/api/problems/{id:int}/check", (int id, CheckVerdict verdict) =>
        {
            if (!problems.TryGetValue(id, out var p)) return Results.NotFound();
            if (SubmitChecks.Decide(store, p, verdict) is { } error) return Results.BadRequest(new { error });
            log.LogInformation("Problem {Id} checked by {Agent}: trace {Trace}, answers {Answers}", id, verdict.Agent ?? "(unnamed)", verdict.TraceCorrect, verdict.AnswersCorrect);
            return Results.Ok(new { Check = store.LoadCheck(p) });
        });
        // The downloaded version asks the chosen agent on this computer by itself.
        app.MapPost("/api/problems/{id:int}/check/ask", async (int id, AskCheckInput input, CancellationToken token) =>
        {
            if (!problems.TryGetValue(id, out var p)) return Results.NotFound();
            if (!local) return Results.BadRequest(new { error = "The chat needs the downloaded version: Docker can't run the AI agents on your computer." });
            if (store.LoadCheck(p) is not { Status: SubmitChecks.Waiting } check || store.LastAttempt(p) is not { } submission)
                return Results.Ok(new { Check = store.LoadCheck(p) });
            var (ok, reply) = await Chat.AskAsync(input.Agent, SubmitChecks.Prompt(p, submission, input.Lang), token);
            var verdict = ok ? SubmitChecks.Read(reply, check.Revision, Chat.NameOf(input.Agent) ?? input.Agent) : null;
            // Refused when they submitted again or resumed meanwhile; then the page gets the check as it is now.
            if (verdict is not null) SubmitChecks.Decide(store, p, verdict);
            log.LogInformation("{Agent} checked the trace and answers of problem {Id}: {Result}", input.Agent, id,
                verdict is null ? "no clear answer" : verdict.TraceCorrect && verdict.AnswersCorrect ? "right" : "wrong");
            return verdict is not null ? Results.Ok(new { Check = store.LoadCheck(p) })
                : Results.BadRequest(new { error = ok ? "The AI didn't give a clear answer." : reply });
        });

        // Test ids: "example-0" for the first example, "own-0" for the first own test.
        app.MapPost("/api/problems/{id:int}/debug", async (int id, DebugInput input) =>
        {
            if (!problems.TryGetValue(id, out var p)) return Results.NotFound();
            var o = await practice.DebugAsync(p, input);
            return o.Outcome == Outcome.Ok ? Results.Json(new { o.Revision, o.Result }, Problems.Json) : NotDone(o);
        });

        // The ways to solve it, from brute force to the best one. The page records what you opened, the next time it saves.
        app.MapGet("/api/problems/{id:int}/solutions", (int id, string? lang) => !problems.TryGetValue(id, out var p)
            ? Results.NotFound() : Results.Json(Ways.Of(p.In(lang)), Problems.Json));

        // The simulation: the reference solution's steps on one example ("example-0" for the first).
        app.MapPost("/api/problems/{id:int}/simulate", async (int id, SimulateInput input) =>
        {
            if (!problems.TryGetValue(id, out var p)) return Results.NotFound();
            var (o, code) = await practice.SimulateAsync(p, input.Test ?? "", input.Lang);
            return o.Outcome == Outcome.Ok ? Results.Json(new
            {
                Code = code, o.Result, Lines = Simulation.Lines(p.In(input.Lang)), Names = Simulation.Names(p.In(input.Lang))
            }, Problems.Json) : NotDone(o);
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
                // Opens the default browser. If that fails, the address above still works. After an update the open
                // page reloads into this version, so it opens a page only if none has come within 15 seconds.
                if (openBrowser && handOver.UpdatedFrom is null) DesktopWindow.OpenBrowser(url);
                else if (openBrowser)
                    _ = Task.Delay(TimeSpan.FromSeconds(15)).ContinueWith(_ => { if (watch?.AnyOpened != true) DesktopWindow.OpenBrowser(url); });
            });
            if (handOver.UpdatedFrom is { } from)
            {
                Updater.Done = new(from, handOver.RemoveOld ? null : $"The old version is still in {from}. You can delete it.");
                if (handOver.RemoveOld)
                    app.Lifetime.ApplicationStarted.Register(() => _ = Task.Run(() =>
                    {
                        var message = Updater.RemoveOld(from, Updater.AppFolder, store.Root);
                        log.LogInformation("Updated from {From}: {Message}", from, message);
                        Updater.Done = new(from, message);
                    }));
            }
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
