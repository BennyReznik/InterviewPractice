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
        await Check("site: the solutions go from brute force to the best one, in the chosen language; a task has none", async () =>
        {
            var problem = await Json(await http.GetAsync("/api/problems/1"));
            var task = await Json(await http.GetAsync("/api/problems/9401"));
            var cs = (await Json(await http.GetAsync("/api/problems/1/solutions?lang=csharp"))).AsArray();
            var js = (await Json(await http.GetAsync("/api/problems/1/solutions?lang=javascript"))).AsArray();
            return problem["hasSolutions"]!.GetValue<bool>() && !task["hasSolutions"]!.GetValue<bool>() && cs.Count == 3 && js.Count == 3
                && cs[0]!["time"]!.GetValue<string>() == "n²" && !cs[0]!["passes"]!.GetValue<bool>() && cs[2]!["reference"]!.GetValue<bool>()
                && cs.All(w => w!["code"]!.GetValue<string>().StartsWith("public int[] TwoSum")) && js.All(w => w!["code"]!.GetValue<string>().StartsWith("function twoSum"));
        });
        await Check("site: watching the simulation and showing its code are saved with the attempt", async () =>
        {
            var w = Work(await Revision(), TwoSum);
            w["simulated"] = true;
            w["slowerShown"] = true;
            w["solutionShown"] = true;
            var r = await Post("/api/problems/1/run", new JsonObject { ["work"] = w, ["submit"] = false, ["today"] = today });
            var saved = (await Json(await http.GetAsync("/api/problems/1")))["work"]!;
            var cleared = Work(await Revision(), TwoSum);
            await Post("/api/problems/1/run", new JsonObject { ["work"] = cleared, ["submit"] = false, ["today"] = today });
            return r.StatusCode == HttpStatusCode.OK && saved["simulated"]!.GetValue<bool>() && saved["slowerShown"]!.GetValue<bool>() && saved["solutionShown"]!.GetValue<bool>();
        });
        await Check("site: a passing submit is kept in attempts and schedules a review in 3 days", async () =>
        {
            var r = await Post("/api/problems/1/run", new JsonObject { ["work"] = Work(await Revision(), TwoSum, complete: true), ["submit"] = true, ["today"] = today });
            var body = await Json(r);
            return r.StatusCode == HttpStatusCode.OK && body["result"]!["status"]!.GetValue<string>() == "passed"
                && body["review"]!["due"]!.GetValue<string>() == DateTime.Today.AddDays(3).ToString("yyyy-MM-dd")
                && Directory.GetFiles(Path.Combine(work, "1-two-sum", "attempts"), "*.json").Length == 1;
        });
        await Check("site: the timer goes on after a submit with a wrong complexity, unanswered questions or a failed test, and stops when the rest is skipped", async () =>
        {
            async Task<JsonNode?> Submit(Action<JsonObject> change)
            {
                var w = Work(await Revision(), TwoSum, complete: true);
                w["seconds"] = 90;
                change(w);
                return (await Json(await Post("/api/problems/1/run", new JsonObject { ["work"] = w, ["submit"] = true, ["today"] = today })))["check"];
            }
            await http.DeleteAsync("/api/problems/1/check");
            var unanswered = await Submit(_ => { });
            var wrongSpace = await Submit(w => { w["skipTrace"] = true; w["space"] = "O(1)"; });
            var failed = await Submit(w => { w["skipTrace"] = true; w["code"] = "public int[] TwoSum(int[] nums, int target) { return new int[0]; }"; });
            var skipped = await Submit(w => w["skipTrace"] = true);
            var later = await Submit(w => { w["skipTrace"] = true; w["seconds"] = 300; }); // stopped already, so the time stays
            await http.DeleteAsync("/api/problems/1/check");
            return unanswered is null && wrongSpace is null && failed is null && store.LoadCheck(store.Problems[1]) is null
                && skipped!["status"]!.GetValue<string>() == "right" && later!["seconds"]!.GetValue<int>() == 90;
        });
        await Check("site: with the trace and answers filled in, the timer is held until a tutor says they're right, for that submission only", async () =>
        {
            async Task<JsonNode> Submit(int seconds)
            {
                var w = Work(await Revision(), TwoSum, complete: true);
                w["seconds"] = seconds;
                w["answers"] = new JsonArray("a", "b", "c");
                return (await Json(await Post("/api/problems/1/run", new JsonObject { ["work"] = w, ["submit"] = true, ["today"] = today })))["check"]!;
            }
            Task<HttpResponseMessage> Say(int revision, bool trace) => Put("/api/problems/1/check",
                new JsonObject { ["revision"] = revision, ["traceCorrect"] = trace, ["answersCorrect"] = true, ["note"] = trace ? "" : "Look at row 2.", ["agent"] = "Check" });
            var first = await Submit(60);
            var latest = Latest()["submitCheck"]!["status"]!.GetValue<string>();
            var wrong = await Json(await Say(first["revision"]!.GetValue<int>(), false));
            var second = await Submit(75);
            var stale = await Say(first["revision"]!.GetValue<int>(), true);
            var incomplete = await Put("/api/problems/1/check", new JsonObject { ["revision"] = second["revision"]!.GetValue<int>() });
            await Mcp(http, "tools/call", new JsonObject { ["name"] = "save_check", ["arguments"] = new JsonObject
                { ["problemId"] = 1, ["revision"] = second["revision"]!.GetValue<int>(), ["traceCorrect"] = true, ["answersCorrect"] = true, ["agent"] = "Check" } });
            var right = (await Json(await http.GetAsync("/api/problems/1/check")))["check"]!;
            File.Delete(Path.Combine(work, "agent.json")); // the MCP check below starts without an agent
            await http.DeleteAsync("/api/problems/1/check");
            return first["status"]!.GetValue<string>() == "waiting" && latest == "waiting"
                && wrong["check"]!["status"]!.GetValue<string>() == "wrong" && wrong["check"]!["note"]!.GetValue<string>() == "Look at row 2."
                && stale.StatusCode == HttpStatusCode.BadRequest && incomplete.StatusCode == HttpStatusCode.BadRequest
                && right["status"]!.GetValue<string>() == "right" && right["seconds"]!.GetValue<int>() == 75;
        });
        await Check("timer: an agent's reply is read with text around it, and an unclear one isn't an answer", () => Task.FromResult(
            SubmitChecks.Read("Here:\n```json\n{\"trace\": true, \"answers\": false, \"note\": \"Question 2\"}\n```", 7, "Test") is { Revision: 7, TraceCorrect: true, AnswersCorrect: false, Note: "Question 2" }
            && SubmitChecks.Read("Looks good!", 7, "Test") is null && SubmitChecks.Read("{\"trace\": \"yes\"}", 7, "Test") is null));
        await Check("site: debug steps through an example, and refuses a test that doesn't exist", async () =>
        {
            var r = await Post("/api/problems/1/debug", new JsonObject { ["work"] = Work(await Revision(), TwoSum), ["test"] = "example-0" });
            var body = await Json(r);
            var missing = await Post("/api/problems/1/debug", new JsonObject { ["work"] = Work(await Revision(), TwoSum), ["test"] = "own-5" });
            return r.StatusCode == HttpStatusCode.OK && body["result"]!["tests"]!.AsArray().Count == 1 && missing.StatusCode == HttpStatusCode.BadRequest;
        });
        await Check("site: each language keeps its own code, the attempt goes on, and a task can't be switched", async () =>
        {
            const string url = "/api/problems/704", js = "function search(nums, target) { return nums.indexOf(target); }", cs = "public int Search(int[] nums, int target) => Array.IndexOf(nums, target);";
            async Task<JsonNode> Load() => await Json(await http.GetAsync(url));
            JsonNode With(JsonNode loaded, string code, string notes)
            {
                var w = loaded["work"]!.DeepClone();
                w["code"] = code; w["trace"] = notes; w["time"] = "O(n)"; w["space"] = "O(1)"; w["skipTrace"] = true;
                return w;
            }
            async Task<HttpResponseMessage> Switch(string lang, string at = url) =>
                await Post(at + "/language", new JsonObject { ["lang"] = lang, ["revision"] = (await Json(await http.GetAsync(at)))["work"]!["revision"]!.DeepClone() });
            string Status() => store.StatusOf(store.Problems[704], DateOnly.FromDateTime(DateTime.Today));

            var fresh = await Load();
            await Switch("javascript");
            var untouched = Status(); // looking at the other language isn't starting
            var inJs = await Load();
            var ran = await Json(await Post(url + "/run", new JsonObject { ["work"] = With(inJs, js, "my notes"), ["submit"] = true, ["today"] = today }));
            var latest = Latest();
            await Switch("csharp");
            var inCs = await Load();
            await Put(url + "/work", With(inCs, cs, "my notes"));
            await Switch("javascript");
            var back = await Load();
            var debugged = await Json(await Post(url + "/debug", new JsonObject { ["work"] = back["work"]!.DeepClone(), ["test"] = "example-0" }));
            var simulated = await Json(await Post(url + "/simulate", new JsonObject { ["test"] = "example-0", ["lang"] = "javascript" }));
            var stale = await Post(url + "/language", new JsonObject { ["lang"] = "csharp", ["revision"] = 0 });
            var unknown = await Switch("python");
            var task = await Switch("javascript", "/api/problems/9401");

            // A review starts blank in the chosen language; both solutions are kept.
            File.WriteAllText(Path.Combine(work, "704-binary-search", "review.json"), new JsonObject
                { ["firstSolved"] = DateTime.Today.AddDays(-3).ToString("yyyy-MM-dd"), ["stage"] = 0, ["due"] = today, ["started"] = false }.ToJsonString());
            await Post(url + "/start-review", new JsonObject { ["revision"] = (await Load())["work"]!["revision"]!.DeepClone(), ["today"] = today, ["lang"] = "csharp" });
            var review = await Load();
            await Switch("javascript");
            var other = await Load();
            var kept = Directory.GetFiles(Path.Combine(work, "704-binary-search", "attempts"), "*-before-review.json").Select(f => JsonNode.Parse(File.ReadAllText(f))!["code"]!.GetValue<string>()).ToList();

            return fresh["language"]!.GetValue<string>() == "csharp" && untouched == "new"
                && inJs["starter"]!.GetValue<string>().Contains("function search(") && inJs["work"]!["code"]!.GetValue<string>() == inJs["starter"]!.GetValue<string>()
                && ran["result"]!["status"]!.GetValue<string>() == "passed" && latest["language"]!.GetValue<string>() == "javascript"
                && inCs["work"]!["code"]!.GetValue<string>() == inCs["starter"]!.GetValue<string>() && inCs["work"]!["trace"]!.GetValue<string>() == "my notes"
                && back["work"]!["code"]!.GetValue<string>() == js && debugged["result"]!["status"]!.GetValue<string>() == "passed"
                && simulated["code"]!.GetValue<string>().StartsWith("function search")
                && stale.StatusCode == HttpStatusCode.Conflict && unknown.StatusCode == HttpStatusCode.BadRequest && task.StatusCode == HttpStatusCode.BadRequest
                && review["language"]!.GetValue<string>() == "csharp" && review["work"]!["code"]!.GetValue<string>() == review["starter"]!.GetValue<string>()
                && other["work"]!["code"]!.GetValue<string>() == other["starter"]!.GetValue<string>() && kept.Order().SequenceEqual(new[] { js, cs }.Order());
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
        await Check("site: no two of the page's scripts declare the same name, which would stop the second one from loading", async () =>
        {
            var scripts = System.Text.RegularExpressions.Regex.Matches(await http.GetStringAsync("/"), "<script src=\"([a-z0-9]+\\.js)\">").Select(m => m.Groups[1].Value).ToList();
            var names = new List<string>();
            foreach (var script in scripts)
                names.AddRange(System.Text.RegularExpressions.Regex.Matches(await http.GetStringAsync("/" + script), @"^(?:const|let|class|(?:async )?function) (\w+)",
                    System.Text.RegularExpressions.RegexOptions.Multiline).Select(m => m.Groups[1].Value));
            return scripts.Count > 15 && names.Count > 100 && names.Distinct().Count() == names.Count;
        });
        await Check("daily summary: a day's submits, with what helped, the failed tests and what's due", async () =>
        {
            var p = store.Problems[704];
            object Run(string status, int hints, params string[] failed) => new
            {
                Status = status, Seconds = 125, HintsUsed = Enumerable.Repeat("h", hints), FailedRuns = 3, SkippedTraceAndQuestions = true,
                Tests = failed.Select(f => new { Name = f, Status = "wrong-answer" })
            };
            store.SaveAttempt(p, Run("wrong-answer", 0, "Not there"));
            await Task.Delay(5);
            store.SaveAttempt(p, Run("passed", 2));
            store.SaveAttempt(p, new { Code = "old" }, beforeReview: true);
            var utcDay = DateOnly.FromDateTime(DateTime.UtcNow);
            var s = await Json(await http.GetAsync($"/api/summary?date={utcDay:yyyy-MM-dd}&timeZone=UTC"));
            var before = await Json(await http.GetAsync($"/api/summary?date={utcDay.AddDays(-1):yyyy-MM-dd}&timeZone=UTC"));
            var item = s["problems"]!.AsArray().Single(x => x!["id"]!.GetValue<int>() == 704)!;
            return item["solved"]!.GetValue<bool>() && item["help"]!.GetValue<bool>() && item["failedTests"]![0]!.GetValue<string>() == "Not there"
                && string.Join(", ", item["how"]!.AsArray()) == "2 hints, 2 failed runs, 1 wrong submit" && before["problems"]!.AsArray().Count == 0
                && s["skippedTrace"]!.GetValue<int>() >= 1;
        });
        await Check("daily summary: the sending time follows the time zone, also over a clock change", () =>
        {
            var zone = DailySummary.Zone("America/New_York");
            return Task.FromResult(DailySummary.Moment(new(2026, 1, 5), new(21, 0), zone) == new DateTime(2026, 1, 6, 2, 0, 0)
                && DailySummary.Moment(new(2026, 7, 5), new(21, 0), zone) == new DateTime(2026, 7, 6, 1, 0, 0)
                && DailySummary.Moment(new(2026, 3, 8), new(2, 30), zone) == new DateTime(2026, 3, 8, 7, 30, 0)
                && DailySummary.DayOf(new(2026, 1, 6, 2, 0, 0, DateTimeKind.Utc), zone) == new DateOnly(2026, 1, 5));
        });
        await Check("daily summary: the message escapes what you wrote, turns Markdown into Telegram's tags and is split when it's long", () =>
        {
            var day = new DateOnly(2026, 1, 5);
            var text = DailySummary.Message(new(day, [new(1, "A < B", "4. Prefix sum", true, true, ["1 hint"], 60, [], "")], [], [new(2, "Q", "4. Prefix sum", "3. Sliding window", false)],
                [new(3, "Next")], 0, new("## Watch\n- **Sums** in `a<b`", DateTime.UtcNow, null)));
            var parts = SummarySender.Parts(string.Join("\n", Enumerable.Repeat(new string('x', 99), 100)));
            return Task.FromResult(text.StartsWith("<b>Monday, 5 January</b>\n1 solved: 0 from memory, 1 with help") && text.Contains("• A &lt; B: 1 hint, 1 min")
                && text.Contains("• Q: Prefix sum, not Sliding window") && text.Contains("<b>Watch</b>\n• <b>Sums</b> in <code>a&lt;b</code>")
                && text.Contains("<b>Due by Tuesday, 6 January</b>\n• Next") && parts.Count == 3 && parts.All(x => x.Length <= 4000));
        });
        await Check("Telegram: a certificate that isn't trusted is refused, and the message says so", async () =>
        {
            using var key = System.Security.Cryptography.RSA.Create(2048);
            using var made = new System.Security.Cryptography.X509Certificates.CertificateRequest("CN=localhost", key,
                System.Security.Cryptography.HashAlgorithmName.SHA256, System.Security.Cryptography.RSASignaturePadding.Pkcs1).CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
            var builder = WebApplication.CreateBuilder();
            builder.Logging.ClearProviders();
            builder.WebHost.ConfigureKestrel(k => k.Listen(IPAddress.Loopback, 0, l => l.UseHttps(made)));
            await using var server = builder.Build();
            var called = false;
            server.MapFallback(() => { called = true; return "{}"; });
            await server.StartAsync();
            using var api = new TelegramApi(server.Urls.First());
            try { await api.CallAsync("1:x", "getMe", new { }); return false; }
            catch (TelegramException e) { return !called && e.Message.Contains("isn't trusted"); }
        });
        await Check("Telegram: connecting with a token and your code, sending once a day, late advice, and the token stays in the app", async () =>
        {
            const string token = "123456789:AAbbCCddEEffGGhhIIjjKKllMMnnOOpp";
            var sent = new List<string>();
            var updates = new JsonArray();
            var refuse = false;
            var builder = WebApplication.CreateBuilder();
            builder.Logging.ClearProviders();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            await using var telegram = builder.Build(); // stands in for api.telegram.org
            telegram.MapPost("/bot{token}/{method}", async (string token, string method, HttpRequest request) =>
            {
                var body = (await JsonNode.ParseAsync(request.Body))!;
                if (token != "123456789:AAbbCCddEEffGGhhIIjjKKllMMnnOOpp") return Results.Json(new { ok = false, error_code = 401, description = "Unauthorized" }, statusCode: 401);
                if (method == "getMe") return Results.Json(new { ok = true, result = new { username = "practice_test_bot" } });
                if (method == "getUpdates") return Results.Json(new { ok = true, result = updates });
                if (refuse) return Results.Json(new { ok = false, error_code = 403, description = "Forbidden" }, statusCode: 403);
                sent.Add($"{body["chat_id"]} {body["parse_mode"]} {body["text"]}");
                return Results.Json(new { ok = true, result = new { message_id = 1 } });
            });
            await telegram.StartAsync();
            using var api = new TelegramApi(telegram.Urls.First());
            var folder = Directory.CreateTempSubdirectory("telegram-check-").FullName;
            var own = new WorkStore(folder);
            using var sender = new SummarySender(own, api, Microsoft.Extensions.Logging.Abstractions.NullLogger<SummarySender>.Instance, new SummaryService());
            string State() => System.Text.Json.JsonSerializer.Serialize(sender.State());
            JsonObject Message(int update, string text, long chat, string type) => new()
            {
                ["update_id"] = update, ["message"] = new JsonObject { ["text"] = text, ["chat"] = new JsonObject { ["id"] = chat, ["type"] = type, ["first_name"] = "Dana" } }
            };

            var badToken = await sender.ConnectAsync("hello");
            var unknownToken = await sender.ConnectAsync("987654321:AAbbCCddEEffGGhhIIjjKKllMMnnOOpp");
            var tooEarly = await sender.SendNowAsync();
            await sender.ScheduleAsync(new("21:00", "UTC", true));
            var connected = await sender.ConnectAsync($" {token} ") is null;
            var code = JsonNode.Parse(State())!["Code"]!.GetValue<string>();
            updates.Add(Message(1, "/start", 66, "private")); // someone else
            updates.Add(Message(2, code, 77, "group"));
            await sender.CheckAsync();
            var waited = sent.Count == 0 && State().Contains("\"Connected\":false");
            updates.Add(Message(3, $"/start {code}", 88, "private"));
            await sender.CheckAsync();
            var welcomed = sent.Count == 1 && sent[0].StartsWith("88 HTML Connected") && State().Contains("\"Connected\":true");

            // From here on by the clock given: before the time, at it, again, and when Telegram refuses.
            var day = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(5);
            DateTime At(int days, int hour, int minute) => day.AddDays(days).ToDateTime(new(hour, minute), DateTimeKind.Utc);
            await sender.SendDueAsync(At(-1, 21, 0));
            var early = await sender.SendDueAsync(At(0, 20, 59));
            var onTime = await sender.SendDueAsync(At(0, 21, 0));
            var again = await sender.SendDueAsync(At(0, 21, 1));
            var one = sent.Count == 3 && sent[2].Contains("No practice today.");
            await sender.SaveAdviceAsync(day, new("Slow down.", "Test"));
            var lateAdvice = sent.Count == 4 && sent[3].Contains("Slow down.");
            refuse = true;
            var refused = await sender.SendDueAsync(At(1, 21, 0));
            refuse = false;
            var tooSoon = await sender.SendDueAsync(At(1, 21, 4));
            var retried = await sender.SendDueAsync(At(2, 9, 0)); // the next morning: still yesterday's
            var secret = !State().Contains(token);
            await sender.DisconnectAsync();
            var gone = !File.ReadAllText(Path.Combine(folder, "telegram.json")).Contains(token);
            Directory.Delete(folder, recursive: true);
            return badToken is not null && unknownToken!.Contains("BotFather") && !unknownToken.Contains("987654321") && tooEarly is not null && connected && waited && welcomed
                && !early && onTime && !again && one && lateAdvice && !refused && !tooSoon && retried && secret && gone;
        });
        await Check("summary service: Start connects, the next 7 days are uploaded only when they changed, and /stop or disconnecting ends it", async () =>
        {
            var calls = new List<(string Path, JsonNode? Body)>();
            string? key = null, lastSent = null;
            bool pressedStart = false, down = false;
            var direct = 0;
            var builder = WebApplication.CreateBuilder();
            builder.Logging.ClearProviders();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            await using var server = builder.Build(); // stands in for the service and for Telegram
            server.MapPost("/bot{token}/{method}", () => { direct++; return Results.Json(new { ok = true, result = new { } }); });
            server.MapPost("/connect", () => Results.Json(new { key = key = new string('a', 64), code = "abcdefghjk", bot = "service_bot" }));
            async Task<IResult> Known(HttpRequest r)
            {
                if (down) return Results.Json(new { error = "Down." }, statusCode: 500);
                if (key is null || r.Headers.Authorization != $"Bearer {key}") return Results.Json(new { error = "This app isn't connected to Telegram any more. Connect it again." }, statusCode: 401);
                calls.Add(($"{r.Method} {r.Path}", r.Method is "GET" or "DELETE" ? null : await JsonNode.ParseAsync(r.Body)));
                return Results.Json(new { connected = pressedStart, lastSent });
            }
            server.MapGet("/state", Known);
            server.MapPut("/days", Known);
            server.MapPost("/send", Known);
            server.MapDelete("/me", Known);
            await server.StartAsync();
            using var api = new TelegramApi(server.Urls.First());
            using var service = new SummaryService(server.Urls.First() + "/");
            var folder = Directory.CreateTempSubdirectory("service-check-").FullName;
            using var sender = new SummarySender(new WorkStore(folder), api, Microsoft.Extensions.Logging.Abstractions.NullLogger<SummarySender>.Instance, service);
            JsonNode State() => JsonNode.Parse(System.Text.Json.JsonSerializer.Serialize(sender.State()))!;
            bool Connected() => State()["Connected"]!.GetValue<bool>();
            async Task ConnectAsync() { pressedStart = false; await sender.ConnectServiceAsync(); pressedStart = true; await sender.CheckAsync(); }

            await sender.ScheduleAsync(new("21:00", "UTC", true));
            await sender.ConnectServiceAsync();
            var link = State()["Link"]?.GetValue<string>() == "https://t.me/service_bot?start=abcdefghjk" && State()["Qr"]!["Size"]!.GetValue<int>() > 30 && !State().ToJsonString().Contains(key!);
            await sender.CheckAsync();
            await sender.SendDueAsync(DateTime.UtcNow);
            var waits = !Connected() && calls.All(c => c.Path == "GET /state") && await sender.SendNowAsync() is not null;
            pressedStart = true;
            await sender.CheckAsync();
            var first = calls[^1].Path == "PUT /days" ? calls[^1].Body!["days"]!.AsArray() : [];
            var week = Connected() && first.Count == 7 && DateTimeOffset.FromUnixTimeMilliseconds(first[0]!["sendAt"]!.GetValue<long>()) > DateTimeOffset.UtcNow
                && first[1]!["sendAt"]!.GetValue<long>() - first[0]!["sendAt"]!.GetValue<long>() == 86_400_000;

            var count = calls.Count;
            await sender.SendDueAsync(DateTime.UtcNow.AddMinutes(3)); // nothing changed
            var quiet = calls.Count == count;
            var day = DateOnly.Parse(first[0]!["day"]!.GetValue<string>());
            await sender.SaveAdviceAsync(day, new("Slow down.", "Test"));
            var inMessage = calls[^1].Path == "PUT /days" && calls[^1].Body!["days"]![0]!["parts"]![0]!.GetValue<string>().Contains("Slow down.");
            lastSent = first[0]!["day"]!.GetValue<string>();
            await sender.SaveAdviceAsync(day, new("Trace by hand.", "Test"));
            var late = calls[^1].Path == "POST /send" && calls[^1].Body!["parts"]![0]!.GetValue<string>().Contains("Trace by hand.");
            await sender.SendNowAsync();
            var tried = calls[^1].Path == "POST /send" && calls[^1].Body!["parts"]![0]!.GetValue<string>().Contains("No practice today.");
            await sender.ScheduleAsync(new("20:00", "UTC", false));
            var off = calls[^1].Path == "PUT /days" && calls[^1].Body!["days"]!.AsArray().Count == 0;

            key = null; // you sent /stop to the bot
            await sender.ScheduleAsync(new("20:00", "UTC", true));
            var stopped = !Connected() && State()["Bot"] is null && State()["Error"]!.GetValue<string>().Contains("Connect it again");
            await ConnectAsync();
            await sender.DisconnectAsync();
            var left = !Connected() && calls[^1].Path == "DELETE /me" && State()["Error"] is null && State()["Time"]!.GetValue<string>() == "20:00";
            await ConnectAsync();
            down = true;
            await sender.DisconnectAsync();
            var leftOffline = !Connected() && State()["Error"]!.GetValue<string>().Contains("/stop");
            Directory.Delete(folder, recursive: true);
            return link && waits && week && quiet && inMessage && late && tried && off && stopped && left && leftOffline && direct == 0
                && SummaryService.Valid("http://example.com") is null && SummaryService.Valid("https://a:b@x.dev") is null && new SummaryService("").Address.StartsWith("https://");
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
            return new[] { "get_latest", "get_coding_problem", "get_written_answer", "save_feedback", "save_check" }.All(names.Contains)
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
        await Check("site: a lab is served without its hidden examples, keeps its code, and says when Claude Code isn't there", async () =>
        {
            var lab = await Json(await http.GetAsync("/api/labs/9291"));
            var code = lab["code"]!.GetValue<string>() + "// mine\n";
            Task<HttpResponseMessage> Save(int revision) => http.PutAsync("/api/labs/9291/code",
                new StringContent(new JsonObject { ["code"] = code, ["revision"] = revision }.ToJsonString(), Encoding.UTF8, "application/json"));
            var saved = await Save(0);
            var old = await http.PutAsync("/api/labs/9291/code", new StringContent("""{"code":"old","revision":0}""", Encoding.UTF8, "application/json"));
            var again = await Json(await http.GetAsync("/api/labs/9291"));
            var badModel = await Post("/api/labs/9291/run", new JsonObject { ["code"] = code, ["revision"] = 1, ["model"] = "x --tools all", ["submit"] = false });
            var errors = await Json(await Post("/api/lang/check", new JsonObject { ["code"] = code, ["problemId"] = 9291 }));
            var path = Environment.GetEnvironmentVariable("PATH");
            Environment.SetEnvironmentVariable("PATH", work); // no claude there
            string run;
            try { run = await (await Post("/api/labs/9291/run", new JsonObject { ["code"] = code, ["revision"] = 1, ["model"] = "haiku", ["submit"] = true })).Content.ReadAsStringAsync(); }
            finally { Environment.SetEnvironmentVariable("PATH", path); }
            var list = await Json(await http.GetAsync("/api/labs"));
            return lab["examples"]!.AsArray().Count < lab["total"]!.GetValue<int>() && lab["examples"]!.AsArray().All(e => !e!["hidden"]!.GetValue<bool>())
                && !lab.ToJsonString().Contains("TaskTests") && saved.IsSuccessStatusCode && old.StatusCode == HttpStatusCode.Conflict
                && again["code"]!.GetValue<string>() == code && again["revision"]!.GetValue<int>() == 1 && badModel.StatusCode == HttpStatusCode.BadRequest
                && errors.AsArray().Count == 0 && run.Contains("\"error\"") && run.Contains("claude command wasn") && !run.Contains("\"done\"")
                && list.AsArray().Single()!["best"] is null;
        });
        await Check("site: the design patterns are served", async () =>
            (await Json(await http.GetAsync("/design-patterns.json")))["patterns"]!.AsArray().Count >= 16);
        await Check("site: the architectures are served", async () =>
            (await Json(await http.GetAsync("/architectures.json")))["architectures"]!.AsArray().Count >= 12);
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
