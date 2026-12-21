using System.Net;
using System.Text;
using System.Text.Json.Nodes;

namespace Practice;

/// <summary>
/// Checks the website the way the page and an AI app use it: starts the downloaded version in this process, on a
/// free port with a scratch work folder, and calls its endpoints and MCP tools over HTTP. Part of verify.
/// </summary>
public static class WebChecks
{
    const string TwoSum = """
        public int[] TwoSum(int[] nums, int target)
        {
            var seen = new Dictionary<int, int>();
            for (int i = 0; i < nums.Length; i++)
            {
                if (seen.TryGetValue(target - nums[i], out int j)) return new[] { j, i };
                seen[nums[i]] = i;
            }
            return new int[0];
        }
        """;

    public static async Task<List<(string Name, bool Ok)>> RunAsync()
    {
        var work = Directory.CreateTempSubdirectory("web-check-").FullName;
        var saved = new[] { "WORK_DIR", "Logging__Console__LogLevel__Default" }.ToDictionary(n => n, Environment.GetEnvironmentVariable);
        Environment.SetEnvironmentVariable("WORK_DIR", work);
        Environment.SetEnvironmentVariable("Logging__Console__LogLevel__Default", "None"); // the log file still gets it
        WebApplication? app = null;
        try
        {
            (app, _) = WebApp.Build(local: true, ["--no-browser", "--urls", "http://127.0.0.1:0"]);
            await app.StartAsync();
            using var http = new HttpClient { BaseAddress = new Uri(app.Urls.First()), Timeout = TimeSpan.FromSeconds(90) };
            return await ChecksAsync(http, work);
        }
        catch (Exception e)
        {
            return [($"the website starts ({e.GetType().Name}: {e.Message})", false)];
        }
        finally
        {
            if (app is not null) { await app.StopAsync(); await app.DisposeAsync(); }
            foreach (var (name, value) in saved) Environment.SetEnvironmentVariable(name, value);
            try { Directory.Delete(work, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    static async Task<List<(string, bool)>> ChecksAsync(HttpClient http, string work)
    {
        var checks = new List<(string, bool)>();
        // Each check on its own: one that throws is reported as failed, with why, and the rest still run.
        async Task Check(string name, Func<Task<bool>> test)
        {
            try { checks.Add((name, await test())); }
            catch (Exception e) { checks.Add(($"{name} ({e.GetType().Name}: {e.Message})", false)); }
        }
        var today = DateTime.Today.ToString("yyyy-MM-dd");
        JsonObject problem = new();
        JsonObject Work(int revision, string code, bool complete = false)
        {
            var w = problem["work"]!.DeepClone().AsObject();
            w["revision"] = revision;
            w["code"] = code;
            if (complete)
            {
                w["time"] = "O(n)";
                w["space"] = "O(n)";
                var columns = problem["traceColumns"]!.AsArray().Count;
                w["rows"] = new JsonArray(Enumerable.Range(0, problem["traceRows"]!.GetValue<int>())
                    .Select(_ => (JsonNode)new JsonArray(Enumerable.Range(0, columns).Select(_ => (JsonNode?)JsonValue.Create("-")).ToArray())).ToArray());
            }
            return w;
        }
        Task<HttpResponseMessage> Post(string url, JsonNode body) =>
            http.PostAsync(url, new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json"));
        Task<HttpResponseMessage> Put(string url, JsonNode body) =>
            http.PutAsync(url, new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json"));
        static async Task<JsonNode> Json(HttpResponseMessage r) => JsonNode.Parse(await r.Content.ReadAsStringAsync())!;
        // The saved revision now, so each check starts from the real state, whatever the ones before it did.
        async Task<int> Revision() => (await Json(await http.GetAsync("/api/problems/1")))["work"]!["revision"]!.GetValue<int>();
        var store = new WorkStore(work); // reads and writes the same files as the site
        JsonNode Latest() => JsonNode.Parse(File.ReadAllText(Path.Combine(work, "latest.json")))!;

        await Check("site: the page, the problem list and a problem load", async () =>
        {
            var page = await http.GetStringAsync("/");
            var list = (await Json(await http.GetAsync($"/api/problems?today={today}"))).AsArray();
            problem = (await Json(await http.GetAsync("/api/problems/1"))).AsObject();
            return page.Contains("chatPanel") && list.Count > 20 && problem["title"]!.GetValue<string>() == "Two Sum"
                && problem["work"]!["revision"]!.GetValue<int>() == 0;
        });
        await Check("site: Settings has the language, the editor text size (also A+ at the editor), the AI tutor, read aloud and updates, and read aloud has its script", async () =>
        {
            var page = await http.GetStringAsync("/");
            var script = await http.GetStringAsync("/speak.js");
            var settings = await http.GetStringAsync("/settings.js");
            return page.Contains("<script src=\"speak.js\">") && page.Contains("<script src=\"settings.js\">")
                && new[] { "settingsLanguage", "settingsEditor", "editorFontSize", "fontBigger", "settingsX", "settingsTutor", "settingsSpeech", "settingsUpdates", "voiceHe" }.All(id => page.Contains($"id=\"{id}\""))
                && script.Contains("speechSynthesis") && script.Contains("function readButton") && settings.Contains("function openSettings");
        });
        await Check("site: a build that isn't a release doesn't ask GitHub for a new version", async () =>
            (await http.GetAsync("/api/update")).StatusCode == System.Net.HttpStatusCode.NoContent);
        await Check("site: it says it's InterviewPractice, its version and process, so a newer copy can take its place", async () =>
            await Json(await http.GetAsync("/api/app")) is var app && app["name"]!.GetValue<string>() == "InterviewPractice"
            && app["version"]!.GetValue<string>() == WebApp.Current.ToString(3) && app["pid"]!.GetValue<int>() == Environment.ProcessId);
        await Check("site: no update is going, and there's none to install in a build that isn't a release", async () =>
            (await Json(await http.GetAsync("/api/update/status")))["state"]!.GetValue<string>() == "idle"
            && (await http.PostAsync("/api/update/install", null)).StatusCode == HttpStatusCode.BadRequest);
        await Check("site: settings save a folder for new versions, and refuse one that doesn't exist", async () =>
        {
            var folder = Directory.CreateDirectory(Path.Combine(work, "versions")).FullName;
            var saved = await Put("/api/settings", new JsonObject { ["folder"] = folder, ["removeOld"] = false });
            var settings = await Json(await http.GetAsync("/api/settings"));
            var missing = await Put("/api/settings", new JsonObject { ["folder"] = Path.Combine(work, "missing"), ["removeOld"] = true });
            return saved.IsSuccessStatusCode && settings["updateFolder"]!.GetValue<string>() == folder && !settings["removeOld"]!.GetValue<bool>()
                && missing.StatusCode == HttpStatusCode.BadRequest && (await Json(missing))["error"]!.GetValue<string>().Contains("doesn't exist");
        });
        await Check("site: an unknown problem is not found", async () =>
            (await http.GetAsync("/api/problems/999999")).StatusCode == HttpStatusCode.NotFound);
        await Check("site: requests from other websites are refused", async () =>
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "/api/agent-status");
            request.Headers.Add("Origin", "http://evil.example");
            return (await http.SendAsync(request)).StatusCode == HttpStatusCode.Forbidden;
        });
        await Check("site: run saves the work, runs the tests and writes latest.json", async () =>
        {
            var r = await Post("/api/problems/1/run", new JsonObject { ["work"] = Work(0, TwoSum), ["submit"] = false, ["today"] = today });
            var body = await Json(r);
            return r.StatusCode == HttpStatusCode.OK && body["revision"]!.GetValue<int>() == 1 && body["result"]!["status"]!.GetValue<string>() == "passed"
                && Latest()["problemId"]!.GetValue<int>() == 1 && File.ReadAllText(Path.Combine(work, "1-two-sum", "Solution.cs")).Contains("seen");
        });
        await Check("site: saving over a newer copy (another tab) is refused", async () =>
            (await Post("/api/problems/1/run", new JsonObject { ["work"] = Work(0, TwoSum), ["submit"] = false, ["today"] = today })).StatusCode == HttpStatusCode.Conflict);
        await Check("site: submit needs the complexities", async () =>
        {
            var r = await Post("/api/problems/1/run", new JsonObject { ["work"] = Work(await Revision(), TwoSum), ["submit"] = true, ["today"] = today });
            return r.StatusCode == HttpStatusCode.BadRequest && (await Json(r))["error"]!.GetValue<string>().Contains("complexities");
        });
        await Check("site: skipping the trace and questions is saved with the attempt", async () =>
        {
            var w = Work(await Revision(), TwoSum);
            w["skipTrace"] = true;
            var r = await Post("/api/problems/1/run", new JsonObject { ["work"] = w, ["submit"] = false, ["today"] = today });
            var saved = (await Json(await http.GetAsync("/api/problems/1")))["work"]!;
            return r.StatusCode == HttpStatusCode.OK && saved["skipTrace"]!.GetValue<bool>();
        });
        await Check("site: the simulation runs the reference solution on an example, one statement to a line; a task has none", async () =>
        {
            var problem = await Json(await http.GetAsync("/api/problems/1"));
            var r = await Post("/api/problems/1/simulate", new JsonObject { ["test"] = "example-0" });
            var body = await Json(r);
            var code = body["code"]?.GetValue<string>() ?? "";
            var steps = body["result"]?["tests"]?[0]?["steps"]?.AsArray() ?? [];
            var lines = steps.Select(s => s!["line"]!.GetValue<int>()).Distinct().Count();
            var missing = await Post("/api/problems/1/simulate", new JsonObject { ["test"] = "example-99" });
            var task = await Post("/api/problems/9401/simulate", new JsonObject { ["test"] = "example-0" });
            var taskInfo = await Json(await http.GetAsync("/api/problems/9401"));
            return problem["hasSimulation"]!.GetValue<bool>() && !taskInfo["hasSimulation"]!.GetValue<bool>()
                && r.StatusCode == HttpStatusCode.OK && code.Split('\n').Length > 4 && lines > 2
                && missing.StatusCode == HttpStatusCode.BadRequest && task.StatusCode == HttpStatusCode.BadRequest;
        });
        await Check("site: watching the simulation and showing its code are saved with the attempt", async () =>
        {
            var w = Work(await Revision(), TwoSum);
            w["simulated"] = true;
            w["solutionShown"] = true;
            var r = await Post("/api/problems/1/run", new JsonObject { ["work"] = w, ["submit"] = false, ["today"] = today });
            var saved = (await Json(await http.GetAsync("/api/problems/1")))["work"]!;
            var cleared = Work(await Revision(), TwoSum);
            await Post("/api/problems/1/run", new JsonObject { ["work"] = cleared, ["submit"] = false, ["today"] = today });
            return r.StatusCode == HttpStatusCode.OK && saved["simulated"]!.GetValue<bool>() && saved["solutionShown"]!.GetValue<bool>();
        });
        await Check("site: a passing submit is kept in attempts and schedules a review in 3 days", async () =>
        {
            var r = await Post("/api/problems/1/run", new JsonObject { ["work"] = Work(await Revision(), TwoSum, complete: true), ["submit"] = true, ["today"] = today });
            var body = await Json(r);
            return r.StatusCode == HttpStatusCode.OK && body["result"]!["status"]!.GetValue<string>() == "passed"
                && body["review"]!["due"]!.GetValue<string>() == DateTime.Today.AddDays(3).ToString("yyyy-MM-dd")
                && Directory.GetFiles(Path.Combine(work, "1-two-sum", "attempts"), "*.json").Length == 1;
        });
        await Check("site: debug steps through an example, and refuses a test that doesn't exist", async () =>
        {
            var r = await Post("/api/problems/1/debug", new JsonObject { ["work"] = Work(await Revision(), TwoSum), ["test"] = "example-0" });
            var body = await Json(r);
            var missing = await Post("/api/problems/1/debug", new JsonObject { ["work"] = Work(await Revision(), TwoSum), ["test"] = "own-5" });
            return r.StatusCode == HttpStatusCode.OK && body["result"]!["tests"]!.AsArray().Count == 1 && missing.StatusCode == HttpStatusCode.BadRequest;
        });
        await Check("site: a review can't start before it's due", async () =>
        {
            var r = await Post("/api/problems/1/start-review", new JsonObject { ["revision"] = await Revision(), ["today"] = today });
            return r.StatusCode == HttpStatusCode.BadRequest && (await Json(r))["error"]!.GetValue<string>().Contains("not due");
        });
        await Check("site: a first solve marked 'saw the solution' comes back tomorrow", async () =>
        {
            var body = await Json(await Post("/api/problems/1/rate", new JsonObject { ["rating"] = "solution", ["today"] = today }));
            var loaded = await Json(await http.GetAsync("/api/problems/1"));
            var help = await Post("/api/problems/1/rate", new JsonObject { ["rating"] = "help", ["today"] = today });
            return body["review"]!["due"]!.GetValue<string>() == DateTime.Today.AddDays(1).ToString("yyyy-MM-dd")
                && loaded["reviewChoices"]!.AsArray().Count == 2 && help.StatusCode == HttpStatusCode.BadRequest;
        });
        await Check("site: 3 failed runs in a review suggest 'with help'; starting the next review clears the count", async () =>
        {
            // As if solved 3 days ago: due today.
            var file = Path.Combine(work, "1-two-sum", "review.json");
            void DueToday() => File.WriteAllText(file, new JsonObject
                { ["firstSolved"] = DateTime.Today.AddDays(-3).ToString("yyyy-MM-dd"), ["stage"] = 0, ["due"] = today, ["started"] = false }.ToJsonString());
            async Task<JsonNode> Run(string code, bool submit) => await Json(await Post("/api/problems/1/run",
                new JsonObject { ["work"] = Work(await Revision(), code, complete: true), ["submit"] = submit, ["today"] = today }));
            async Task<bool> Start() => (await Post("/api/problems/1/start-review", new JsonObject { ["revision"] = await Revision(), ["today"] = today })).IsSuccessStatusCode;

            DueToday();
            var started = await Start();
            for (int i = 0; i < 3; i++) await Run("public int[] TwoSum(int[] nums, int target) { return new int[0]; }", false);
            var helped = (await Run(TwoSum, true))["review"]!;
            DueToday();
            var again = await Start();
            var clean = (await Run(TwoSum, true))["review"]!;
            return started && helped["last"]!["rating"]!.GetValue<string>() == "help" && helped["last"]!["why"]!.GetValue<string>() == "3 runs failed"
                && helped["due"]!.GetValue<string>() == DateTime.Today.AddDays(3).ToString("yyyy-MM-dd")
                && again && clean["last"]!["rating"]!.GetValue<string>() == "memory"
                && clean["due"]!.GetValue<string>() == DateTime.Today.AddDays(4).ToString("yyyy-MM-dd");
        });
        await Check("site: a saved written answer becomes the latest work for the AI tutor", async () =>
        {
            var saved = await Put("/api/written/ai/1", new JsonObject { ["answer"] = "Embeddings map text to vectors.", ["revision"] = 0 });
            return saved.StatusCode == HttpStatusCode.OK
                && Latest()["kind"]!.GetValue<string>() == "written" && Latest()["answer"]!.GetValue<string>().Contains("vectors");
        });
        await Check("site: 'Answer again' empties an answer and keeps it, with the tutor's feedback, under the earlier ones", async () =>
        {
            async Task<JsonNode> Item(int id) => await Json(await http.GetAsync($"/api/written/ai/{id}"));
            Task<HttpResponseMessage> Save(int id, string text, int revision) => Put($"/api/written/ai/{id}", new JsonObject { ["answer"] = text, ["revision"] = revision });
            Task<HttpResponseMessage> Again(int id, int revision) => Post($"/api/written/ai/{id}/again", new JsonObject { ["revision"] = revision });
            await Save(3, "First try.", 0);
            store.SaveFeedback("ai", 3, new("Add an example.", DateTime.UtcNow, "Test"));
            var stale = await Again(3, 0);
            var once = await Again(3, 1);
            var emptied = await Item(3);
            var twice = await Again(3, 2); // nothing to keep: no empty entry
            await Save(3, "Second try.", 2);
            await Again(3, 3);
            await Save(3, "First try.", 4); // brought back: listed once
            await Again(3, 5);
            var texts = (await Item(3))["earlier"]!.AsArray().Select(e => e!["answer"]!.GetValue<string>()).ToList();
            return stale.StatusCode == HttpStatusCode.Conflict && once.IsSuccessStatusCode && twice.IsSuccessStatusCode
                && emptied["answer"]!.GetValue<string>() == "" && emptied["earlier"]!.AsArray().Count == 1
                && emptied["earlier"]![0]!["feedback"]!["text"]!.GetValue<string>() == "Add an example." && store.LoadFeedback("ai", 3) is null
                && texts.SequenceEqual(["Second try.", "First try."]);
        });
        await Check("site: 'Answer again' for a subject leaves the other subjects' answers alone", async () =>
        {
            var items = store.Tracks["ai"].Items;
            var (inside, outside) = (items[0], items.First(i => i.Group != items[0].Group && !WorkStore.HasContent(store.LoadAnswer("ai", i.Id)) && store.LoadEarlier("ai", i.Id).Count == 0));
            foreach (var item in new[] { inside, outside }) store.SaveAnswer("ai", item.Id, store.LoadAnswer("ai", item.Id) with { Answer = "Mine." });
            var reply = await Post("/api/written/ai/again", new JsonObject { ["group"] = inside.Group });
            return reply.IsSuccessStatusCode && (await Json(reply))["count"]!.GetValue<int>() >= 1
                && store.LoadAnswer("ai", inside.Id).Answer == "" && store.LoadEarlier("ai", inside.Id)[^1].Answer == "Mine."
                && store.LoadAnswer("ai", outside.Id).Answer == "Mine." && store.LoadEarlier("ai", outside.Id).Count == 0
                && (await Post("/api/written/nothing/again", new JsonObject())).StatusCode == HttpStatusCode.NotFound;
        });
        await Check("chat: an empty message and an unknown problem are refused before any agent runs", async () =>
        {
            var empty = await Post("/api/chat", new JsonObject { ["agent"] = "claude-code", ["message"] = " ", ["kind"] = "coding", ["id"] = 1 });
            var unknown = await Post("/api/chat", new JsonObject { ["agent"] = "claude-code", ["message"] = "Hi", ["kind"] = "coding", ["id"] = 999999 });
            return empty.StatusCode == HttpStatusCode.BadRequest && unknown.StatusCode == HttpStatusCode.BadRequest
                && (await Json(unknown))["error"]!.GetValue<string>().Contains("Open a problem");
        });
        await Check("MCP: an AI app lists the tutor tools, and its saved feedback shows next to the work", async () =>
        {
            var before = (await Json(await http.GetAsync("/api/agent-status")))["connected"]!.GetValue<bool>();
            var tools = await Mcp(http, "tools/list", new JsonObject());
            var saved = await Mcp(http, "tools/call", new JsonObject
            {
                ["name"] = "save_feedback",
                ["arguments"] = new JsonObject { ["kind"] = "coding", ["id"] = 1, ["feedback"] = "**Good:** one pass with a dictionary.", ["agent"] = "Check" }
            });
            var feedback = await Json(await http.GetAsync("/api/feedback/coding/1"));
            var after = (await Json(await http.GetAsync("/api/agent-status")))["connected"]!.GetValue<bool>();
            var names = tools["result"]!["tools"]!.AsArray().Select(t => t!["name"]!.GetValue<string>()).ToList();
            return new[] { "get_latest", "get_coding_problem", "get_written_answer", "save_feedback" }.All(names.Contains)
                && saved["result"] is not null && feedback["agent"]!.GetValue<string>() == "Check" && feedback["text"]!.GetValue<string>().Contains("one pass")
                && !before && after;
        });
        await Check("site: a note on what went wrong survives the next review's start, and the tutor doesn't see it until it's opened or you pass", async () =>
        {
            var file = Path.Combine(work, "1-two-sum", "review.json");
            void DueToday() => File.WriteAllText(file, new JsonObject
                { ["firstSolved"] = DateTime.Today.AddDays(-3).ToString("yyyy-MM-dd"), ["stage"] = 0, ["due"] = today, ["started"] = false }.ToJsonString());
            async Task<JsonNode> Load() => await Json(await http.GetAsync("/api/problems/1"));
            Task<HttpResponseMessage> Note(string text) => Put("/api/problems/1/mistake", new JsonObject { ["text"] = text, ["today"] = today });
            async Task Start() => await Post("/api/problems/1/start-review", new JsonObject { ["revision"] = await Revision(), ["today"] = today });
            async Task<bool> TutorSees() => (await Mcp(http, "tools/call", new JsonObject
                { ["name"] = "get_coding_problem", ["arguments"] = new JsonObject { ["problemId"] = 1 } })).ToJsonString().Contains("stored before checking");

            var saved = await Note("  I stored before checking  ");
            DueToday();
            await Start();
            var during = await Load();
            var hidden = !await TutorSees();
            var refused = await Note("changed during the review");
            var opened = Work(await Revision(), TwoSum, complete: true);
            opened["noteShown"] = true;
            await Put("/api/problems/1/work", opened);
            var seenOnceOpened = await TutorSees();
            opened["revision"] = await Revision();
            var passed = await Json(await Post("/api/problems/1/run", new JsonObject { ["work"] = opened, ["submit"] = true, ["today"] = today }));
            DueToday();
            await Start();
            var next = await Load();
            await Post("/api/problems/1/run", new JsonObject { ["work"] = Work(await Revision(), TwoSum, complete: true), ["submit"] = true, ["today"] = today });
            var seenAfterPass = await TutorSees();
            var tooLong = await Note(new string('x', 501));
            var removed = await Note(" ");
            return saved.IsSuccessStatusCode && during["mistake"]!["text"]!.GetValue<string>() == "I stored before checking"
                && hidden && refused.StatusCode == HttpStatusCode.BadRequest && seenOnceOpened
                && passed["review"]!["last"]!["rating"]!.GetValue<string>() == "help" && passed["review"]!["last"]!["why"]!.GetValue<string>() == "you opened your note"
                && !next["work"]!["noteShown"]!.GetValue<bool>() && seenAfterPass
                && tooLong.StatusCode == HttpStatusCode.BadRequest && removed.IsSuccessStatusCode && (await Load())["mistake"] is null;
        });
        await Check("site: the pattern quiz asks about solved problems, leaves out due ones, and keeps the answers", async () =>
        {
            var file = Path.Combine(work, "1-two-sum", "review.json");
            void Due(int days) => File.WriteAllText(file, new JsonObject
                { ["firstSolved"] = today, ["stage"] = 0, ["due"] = DateTime.Today.AddDays(days).ToString("yyyy-MM-dd"), ["started"] = false }.ToJsonString());
            async Task<JsonNode> Quiz(string scope) => await Json(await http.GetAsync($"/api/quiz?today={today}&scope={scope}"));
            Task<HttpResponseMessage> Answer(int id, string? said, int story = 0) =>
                Post($"/api/quiz/{id}", new JsonObject { ["story"] = story, ["said"] = said, ["today"] = today });

            Due(0);
            var due = await Quiz("all");
            Due(3);
            var solved = await Quiz("solved");
            var all = await Quiz("all");
            var wrong = await Json(await Answer(560, "3. Sliding window"));
            var right = await Json(await Answer(560, "4. Prefix sum", 1));
            var saved = JsonNode.Parse(File.ReadAllText(Path.Combine(work, "quiz.json")))!["560"]!;
            var prefix = right["summary"]!.AsArray().Single(s => s!["lesson"]!.GetValue<string>() == "4. Prefix sum")!;
            var question = solved["questions"]!.AsArray().Single()!;
            return due["solved"]!.GetValue<int>() == 0 && due["all"]!.GetValue<int>() == all["all"]!.GetValue<int>() - 1
                && question["id"]!.GetValue<int>() == 1 && !question["text"]!.GetValue<string>().Contains("In the code") && question["title"] is null
                && all["questions"]!.AsArray().Count == 10 && all["lessons"]!.AsArray().Count == 8
                && wrong["grade"]!.GetValue<string>() == "wrong" && wrong["note"]!.GetValue<string>().Contains("trap") && wrong["why"] is not null
                && right["grade"]!.GetValue<string>() == "right" && saved["asked"]!.GetValue<int>() == 2 && saved["right"]!.GetValue<int>() == 1
                && prefix["asked"]!.GetValue<int>() == 1 && prefix["right"]!.GetValue<int>() == 1
                && (await Answer(560, "Magic")).StatusCode == HttpStatusCode.BadRequest && (await Answer(560, null, 9)).StatusCode == HttpStatusCode.BadRequest
                && (await Answer(999999, null)).StatusCode == HttpStatusCode.NotFound;
        });
        await Check("site: a real-world task shows its project but not its tests, and a passing submit schedules a review", async () =>
        {
            var task = (await Json(await http.GetAsync("/api/problems/9004"))).AsObject();
            var files = task["project"]!["files"]!.AsArray().Select(f => f!["name"]!.GetValue<string>()).ToList();
            var code = """
                public class RateLimiter(IClock clock, RateLimitOptions options)
                {
                    private readonly Dictionary<string, Queue<DateTime>> _allowed = new();

                    public bool Allow(string userId)
                    {
                        if (!_allowed.TryGetValue(userId, out var times)) _allowed[userId] = times = new();
                        while (times.Count > 0 && clock.UtcNow - times.Peek() >= options.Window) times.Dequeue();
                        if (times.Count >= options.MaxRequests) return false;
                        times.Enqueue(clock.UtcNow);
                        return true;
                    }
                }
                """;
            var mine = task["work"]!.DeepClone().AsObject();
            mine["code"] = code;
            var run = await Json(await Post("/api/problems/9004/run", new JsonObject { ["work"] = mine, ["submit"] = true, ["today"] = today }));
            var errors = await Json(await Post("/api/lang/check", new JsonObject { ["code"] = code, ["problemId"] = 9004 }));
            var tutor = (await Mcp(http, "tools/call", new JsonObject
                { ["name"] = "get_coding_problem", ["arguments"] = new JsonObject { ["problemId"] = 9004 } })).ToJsonString();
            return files.SequenceEqual(["IClock.cs", "RateLimitOptions.cs"]) && task["project"]!["edit"]!.GetValue<string>() == "RateLimiter.cs"
                && !task.ToJsonString().Contains("TaskTests") && task["keep"]!.AsArray().Count == 2
                && run["result"]!["status"]!.GetValue<string>() == "passed" && run["review"]!["due"]!.GetValue<string>() == DateTime.Today.AddDays(3).ToString("yyyy-MM-dd")
                && errors.AsArray().Count == 0 && tutor.Contains("IClock.cs") && Latest()["problemId"]!.GetValue<int>() == 9004
                && Latest()["projectFiles"]!.AsArray().Count == 2 && Latest()["description"]!.GetValue<string>().Contains("WindowSeconds");
        });
        await Check("site: the AI engineer path is served, and its tasks are listed under their stage", async () =>
        {
            var stage = (await Json(await http.GetAsync("/ai-path.json")))["stages"]!.AsArray()[0]!;
            var listed = (await Json(await http.GetAsync($"/api/problems?today={today}"))).AsArray()
                .Where(p => p!["lesson"]!.GetValue<string>() == stage["lesson"]!.GetValue<string>()).Select(p => p!["id"]!.GetValue<int>()).ToList();
            return listed.Count > 0 && listed.SequenceEqual(stage["tasks"]!.AsArray().Select(t => t!.GetValue<int>()));
        });
        await Check("site: the design patterns are served", async () =>
            (await Json(await http.GetAsync("/design-patterns.json")))["patterns"]!.AsArray().Count >= 16);
        return checks;
    }

    // One MCP request over HTTP. The answer comes as JSON, or as server-sent events with the JSON in a data line.
    static async Task<JsonNode> Mcp(HttpClient http, string method, JsonObject parameters)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/mcp")
        {
            Content = new StringContent(new JsonObject { ["jsonrpc"] = "2.0", ["id"] = 1, ["method"] = method, ["params"] = parameters }.ToJsonString(),
                Encoding.UTF8, "application/json")
        };
        request.Headers.Add("Accept", "application/json, text/event-stream");
        var response = await http.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        var json = text.TrimStart().StartsWith('{') ? text
            : text.Split('\n').Where(l => l.StartsWith("data:")).Select(l => l[5..].Trim()).Last();
        return JsonNode.Parse(json)!;
    }
}
