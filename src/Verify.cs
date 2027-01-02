namespace Practice;

/// <summary>
/// Checks the tests themselves. Files are named "{id}.{label}.{expected status}.cs" (or .js for JavaScript),
/// for example "128.no-start-check.time-limit.cs".
/// </summary>
public static class Verify
{
    // A release as GitHub describes it: a Mac zip on GitHub, a Linux zip somewhere else (never offered), no Intel Mac zip.
    const string ReleaseWithZips = """
        {"tag_name":"v1.4.0","html_url":"https://github.com/o/r/releases/tag/v1.4.0","assets":[
          {"name":"InterviewPractice-osx-arm64.zip","browser_download_url":"https://github.com/o/r/releases/download/v1.4.0/InterviewPractice-osx-arm64.zip"},
          {"name":"InterviewPractice-linux-x64.zip","browser_download_url":"https://example.com/InterviewPractice-linux-x64.zip"}]}
        """;

    public static async Task<int> RunAsync(string dir)
    {
        var problems = Problems.Load();
        var withReference = new HashSet<(int, string)>();
        var withBad = new HashSet<int>();
        string[] statuses = ["passed", "wrong-answer", "time-limit", "runtime-error", "compile-error"];
        int failures = 0;

        foreach (var file in Directory.GetFiles(dir).Where(f => Path.GetExtension(f) is ".cs" or ".js").Order())
        {
            var parts = Path.GetFileNameWithoutExtension(file).Split('.');
            if (parts.Length < 3 || !int.TryParse(parts[0], out int id) || !problems.ContainsKey(id) || !statuses.Contains(parts[^1]))
            {
                failures++;
                Console.WriteLine($"FAIL {Path.GetFileName(file)}: name it {{problem id}}.{{label}}.{{{string.Join("|", statuses)}}}.cs or .js, for a problem that exists");
                continue;
            }
            var expected = parts[^1];
            var lang = Path.GetExtension(file) == ".js" ? Languages.JavaScript : Languages.CSharp;
            JudgeResult result;
            try
            {
                result = await Judge.RunAsync(problems[id].In(lang), File.ReadAllText(file), submit: true);
            }
            catch (Exception e)
            {
                failures++;
                Console.WriteLine($"FAIL {Path.GetFileName(file)}: the judge crashed: {e}");
                continue;
            }
            bool ok = result.Status == expected;
            if (!ok) failures++;
            if (ok && expected == "passed") withReference.Add((id, lang));
            if (ok && expected != "passed") withBad.Add(id);

            var slowest = result.Tests.Count == 0 ? 0 : result.Tests.Max(t => t.Ms);
            Console.WriteLine($"{(ok ? "OK  " : "FAIL")} {Path.GetFileName(file)}: {result.Status}, {result.Passed}/{result.Total} passed, slowest {slowest} ms");
            if (!ok)
            {
                foreach (var d in result.Diagnostics) Console.WriteLine($"       line {d.Line}: {d.Message}");
                foreach (var t in result.Tests.Where(t => t.Status != "passed")) Console.WriteLine($"       {t.Name}: {t.Status} {t.Error} expected {t.Expected} got {t.Actual}");
            }
        }
        foreach (var (p, lang) in problems.Values.SelectMany(p => p.Languages.Select(l => (p, l))).Where(x => !withReference.Contains((x.p.Id, x.l))))
        {
            failures++;
            Console.WriteLine($"FAIL {p.Title} has no passing reference solution in {lang}");
        }
        // A known-bad solution that the tests catch shows the tests can fail at all.
        foreach (var p in problems.Values.Where(p => !withBad.Contains(p.Id)))
        {
            failures++;
            Console.WriteLine($"FAIL {p.Title} has no known-bad solution that its tests catch");
        }
        List<(string, bool)> checks;
        try
        {
            checks = [.. await UnitChecks(problems, dir), .. await LabChecks.RunAsync(dir), .. await WebChecks.RunAsync()];
        }
        catch (Exception e)
        {
            checks = [($"the unit checks ran without crashing: {e}", false)];
        }
        foreach (var (name, ok) in checks)
        {
            if (!ok) failures++;
            Console.WriteLine($"{(ok ? "OK  " : "FAIL")} {name}");
        }
        Console.WriteLine(failures == 0 ? "All checks passed." : $"{failures} check(s) failed.");
        return failures == 0 ? 0 : 1;
    }

    // A stand-in for the claude command that prints its arguments and the last line of its input. It runs through
    // /bin/sh, because /tmp doesn't allow running files in the verify container. Only shell built-ins are used.
    // Unix line endings always: a Windows checkout gives this file CRLF, and sh fails on "done\r".
    static async Task<(bool Ok, string Reply, string WithTools, (bool Ok, string Text) Missing)> ChatWithStandIn()
    {
        var bin = Directory.CreateTempSubdirectory("chat-bin-").FullName;
        var script = Path.Combine(bin, "claude");
        File.WriteAllText(script, """
            #!/bin/sh
            printf 'args: %s\n' "$*"
            while IFS= read -r line || [ -n "$line" ]; do last=$line; done
            printf 'prompt: %s\n' "$last"

            """.ReplaceLineEndings("\n"));
        var path = Environment.GetEnvironmentVariable("PATH");
        Environment.SetEnvironmentVariable("PATH", bin);
        try
        {
            var (ok, reply) = await Chat.AskAsync("claude-code", "Instructions\n\n## The user's new message\nWhy does it fail?", default, ["/bin/sh", script]);
            // Found through PATH but not runnable (no execute permission): a message, not a crash.
            var blocked = await Chat.AskAsync("claude-code", "Hello", default);
            var missing = await Chat.AskAsync("codex", "Hello", default);
            var (_, withTools) = await Chat.AskAsync("claude-code", "Hello", default, ["/bin/sh", script], "http://localhost:5191/mcp");
            return (ok && !blocked.Ok && blocked.Text.Contains("couldn't be started"), reply, withTools, missing);
        }
        finally
        {
            Environment.SetEnvironmentVariable("PATH", path);
            Directory.Delete(bin, recursive: true);
        }
    }

    /// <summary>GitHub's latest-release answer, v1.9.1, without the internet; counts the requests.</summary>
    class StubGitHub(Action asked) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            asked();
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent("""{"tag_name":"v1.9.1","html_url":"https://github.com/o/r/releases/tag/v1.9.1","assets":[]}""")
            });
        }
    }

    /// <summary>
    /// The in-app update, with files only (no download or new process): a release zip checked and unzipped, which old
    /// folders may be removed after an update, and the options the new version gets.
    /// </summary>
    static (List<(string, bool)> InApp, List<(string, bool)> Removal, (HandOver HandOver, string[] Options) HandOver) InAppUpdate(string scratch)
    {
        var program = Updater.ProgramName;
        void AppFiles(string dir)
        {
            Directory.CreateDirectory(Path.Combine(dir, "wwwroot"));
            Directory.CreateDirectory(Path.Combine(dir, "problems"));
            File.WriteAllText(Path.Combine(dir, program), "program");
            File.WriteAllText(Path.Combine(dir, "InterviewPractice.dll"), "library");
        }
        // A release zip: one InterviewPractice folder with the program, wwwroot and problems.
        var source = Path.Combine(scratch, "release", "InterviewPractice");
        AppFiles(source);
        var zip = Path.Combine(scratch, "release.zip");
        System.IO.Compression.ZipFile.CreateFromDirectory(source, zip, System.IO.Compression.CompressionLevel.Fastest, includeBaseDirectory: true);
        var sha = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(zip)));
        var versions = Directory.CreateDirectory(Path.Combine(scratch, "versions")).FullName;
        var first = Updater.Unzip(zip, versions, "2.0.0");
        var second = Updater.Unzip(zip, versions, "2.0.0");
        var noProgramZip = Path.Combine(scratch, "no-program.zip");
        using (var z = System.IO.Compression.ZipFile.Open(noProgramZip, System.IO.Compression.ZipArchiveMode.Create)) z.CreateEntry("InterviewPractice/readme.txt");
        string? noProgram = null;
        try { Updater.Unzip(noProgramZip, versions, "2.0.1"); } catch (UpdateException e) { noProgram = e.Message; }
        List<(string, bool)> inApp =
        [
            ("in-app update: the download is used only if its SHA-256 matches the release's",
                Updater.HashMatches(zip, sha) && Updater.HashMatches(zip, sha.ToUpperInvariant()) && !Updater.HashMatches(zip, new string('0', 64))),
            ("in-app update: the release is unzipped into a new InterviewPractice-{version} folder, never over one that's there",
                first == Path.Combine(versions, "InterviewPractice-2.0.0") && second == first + " (2)" && File.Exists(Path.Combine(first, program))
                && !Directory.EnumerateFileSystemEntries(versions).Any(e => Path.GetFileName(e).StartsWith('.'))),
            ("in-app update: a zip without the program is refused and leaves nothing behind",
                noProgram is not null && Directory.GetFileSystemEntries(versions).Length == 2),
        ];

        // Old versions' folders: only the app (plus files .NET and the system leave), or with something of yours in it.
        var workRoot = Directory.CreateDirectory(Path.Combine(scratch, "work-root")).FullName;
        string OldApp(string name, Action<string>? extra = null)
        {
            var dir = Path.Combine(scratch, "old", name);
            AppFiles(dir);
            File.WriteAllText(Path.Combine(dir, "Old.Library.dll"), "a library the new version no longer has");
            extra?.Invoke(dir);
            return dir;
        }
        var plain = OldApp("plain", d => File.WriteAllText(Path.Combine(d, ".DS_Store"), ""));
        var withNotes = OldApp("notes", d => File.WriteAllText(Path.Combine(d, "my notes.txt"), "mine"));
        var withPhotos = OldApp("photos", d => Directory.CreateDirectory(Path.Combine(d, "photos")));
        var withWork = OldApp("old-work", d => Directory.CreateDirectory(Path.Combine(d, "work", "1-two-sum")));
        var notApp = Directory.CreateDirectory(Path.Combine(scratch, "old", "not-app")).FullName;
        var holdsNew = OldApp("holds-new");
        var inside = Path.Combine(holdsNew, "InterviewPractice-2.0.0");
        AppFiles(inside);
        var holdsWork = OldApp("holds-work");
        var removed = Updater.RemoveOld(plain, first, workRoot);
        var kept = Updater.RemoveOld(withNotes, first, workRoot);
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        List<(string, bool)> removal =
        [
            ("in-app update: the old version's folder is removed when it holds only the app", removed.Contains(" was ") && !Directory.Exists(plain)),
            ("in-app update: an old folder with your own files or folders is left, and the message says why",
                kept.Contains("my notes.txt") && Directory.Exists(withNotes) && Updater.CanRemove(withPhotos, first, workRoot)?.Contains("photos") == true),
            ("in-app update: an old folder with saved work from versions up to 1.5 is left",
                Updater.CanRemove(withWork, first, workRoot)?.Contains("saved work") == true),
            ("in-app update: never a folder that isn't the app, holds the new version or the work, or is your home folder",
                Updater.CanRemove(notApp, first, workRoot) is not null && Updater.CanRemove(holdsNew, inside, workRoot)?.Contains("same folder") == true
                && Updater.CanRemove(holdsWork, first, Path.Combine(holdsWork, "work"))?.Contains("your work") == true
                && (home == "" || Updater.CanRemove(home, first, workRoot) is not null)),
        ];
        var handOver = HandOver.Parse(["--keep-running", HandOver.UpdatedFromOption, "/old/InterviewPractice", HandOver.AfterOption, "42", HandOver.RemoveOldOption]);
        return (inApp, removal, handOver);
    }

    static async Task<List<(string, bool)>> UnitChecks(Dictionary<int, Problem> problems, string dir)
    {
        var logRoot = Path.Combine(Path.GetTempPath(), "log-check-" + Guid.NewGuid().ToString("N"));
        using (var provider = new FileLoggerProvider(logRoot))
        {
            provider.CreateLogger("Practice.App").LogInformation("Run problem {Id}: {Status}", 1, "passed");
            provider.CreateLogger("Practice.App").LogError(new InvalidOperationException("boom"), "Something failed");
        }
        var logText = Directory.GetFiles(Path.Combine(logRoot, "logs")).Select(File.ReadAllText).FirstOrDefault() ?? "";

        // Agent setup, in a scratch folder standing in for the user's home.
        var fakeHome = Path.Combine(Path.GetTempPath(), "home-check-" + Guid.NewGuid().ToString("N"));
        var setup = new AgentSetup("http://localhost:5190/mcp", "/apps/InterviewPractice", local: true, testHome: fakeHome);
        var copilotFile = Path.Combine(fakeHome, ".copilot", "mcp-config.json");
        Directory.CreateDirectory(Path.GetDirectoryName(copilotFile)!);
        File.WriteAllText(copilotFile, "{ // mine\n \"mcpServers\": { \"other\": { \"type\": \"http\", \"url\": \"http://x\" } }, }");
        var copilotOk = setup.SetUp("vscode").Ok;
        var copilot = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(copilotFile))!;
        var geminiOk = setup.SetUp("gemini").Ok;
        var gemini = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(fakeHome, ".gemini", "settings.json")))!;
        var codexFile = Path.Combine(fakeHome, ".codex", "config.toml");
        Directory.CreateDirectory(Path.GetDirectoryName(codexFile)!);
        File.WriteAllText(codexFile, "model = \"x\"\n\n[mcp_servers.interview-practice]\nurl = \"http://old\"\nargs = [\"a\"]\n\n[mcp_servers.other]\ncommand = \"y\"\n");
        setup.SetUp("codex");
        setup.SetUp("codex");
        var codex = File.ReadAllText(codexFile);
        var brokenFile = Path.Combine(fakeHome, ".gemini", "settings.json");
        File.WriteAllText(brokenFile, "{ not json");
        var broken = setup.SetUp("gemini");
        var agentList = setup.List();
        var dockerSetup = new AgentSetup("http://localhost:5190/mcp", null, local: false, testHome: fakeHome).SetUp("vscode");
        var day = new DateOnly(2026, 1, 1);
        var first = Reviews.Solved(null, day);
        var started = first with { Started = true };
        var second = Reviews.Solved(started, day.AddDays(3));
        var late = Reviews.Solved(started, day.AddDays(10));
        var third = Reviews.Solved(second with { Started = true }, day.AddDays(7));
        var fourth = Reviews.Solved(third with { Started = true }, day.AddDays(17));
        var fifth = Reviews.Solved(fourth with { Started = true }, day.AddDays(37));
        var sixth = Reviews.Solved(fifth with { Started = true }, day.AddDays(67));
        var seventh = Reviews.Solved(sixth with { Started = true }, day.AddDays(127));
        var resumed = Reviews.Resume(new Review(day, 2, null), day.AddDays(7));
        Review Rated(Review before, int onDay, string rating) => Reviews.Solved(before with { Started = true }, day.AddDays(onDay), rating);
        var relearn = Rated(fourth, 37, Reviews.Solution);
        var relearned = Rated(relearn, 38, Reviews.Memory);
        var (good, goodError) = CustomTests.Parse(problems[1], [new("[1, 2]\n3", "[0, 1]"), new("", "")]);
        var (_, badJson) = CustomTests.Parse(problems[1], [new("[1, 2\n3", "[0, 1]")]);
        var (_, badCount) = CustomTests.Parse(problems[1], [new("[1, 2]", "[0, 1]")]);
        var (_, noGuess) = CustomTests.Parse(problems[1], [new("[1, 2]\n3", "")]);
        var (wrongGuess, _) = CustomTests.Parse(problems[128], [new("[1, 2]", "99")]);
        var reference = "public int LongestConsecutive(int[] n) { return n.Distinct().Count(x => !n.Contains(x)) + Run(n); } " +
                        "int Run(int[] n) { int m = 0; foreach (int x in n) { int l = 1; while (n.Contains(x + l)) l++; m = Math.Max(m, l); } return m; }";
        var judged = await Judge.RunAsync(problems[128], reference, submit: false, wrongGuess);
        var palindrome = "public bool IsPalindrome(string s)\n{\n    int left = 0, right = s.Length - 1;\n    while (left < right)\n    {\n        if (!char.IsLetterOrDigit(s[left])) left++;\n        else if (!char.IsLetterOrDigit(s[right])) right--;\n        else if (char.ToLower(s[left++]) != char.ToLower(s[right--])) return false;\n    }\n    return true;\n}\n";
        var traced = await Judge.DebugAsync(problems[125], palindrome, problems[125].Tests.First(t => t.Args[0]!.GetValue<string>() == "a,ba"));
        var steps = traced.Tests.FirstOrDefault()?.Steps ?? [];
        var forever = await Judge.DebugAsync(problems[125], "public bool IsPalindrome(string s) { int n = 0; while (true) n++; }", problems[125].Tests[0]);
        var fancy = await Judge.DebugAsync(problems[125], "public bool IsPalindrome(string s) { Span<char> a = stackalloc char[2]; foreach (var c in s) switch (c) { case ' ': continue; default: a[0] = c; break; } return Local(s); static bool Local(string x) { var t = x.Length; return t >= 0; } }", problems[125].Tests[0]);
        var reversed = await Judge.DebugAsync(problems[206], File.ReadAllText(Path.Combine(dir, "206.reference.passed.cs")), problems[206].Tests[0]);
        var queued = await Judge.DebugAsync(problems[102], File.ReadAllText(Path.Combine(dir, "102.reference.passed.cs")), problems[102].Tests[0]);
        var inverted = await Judge.DebugAsync(problems[226], File.ReadAllText(Path.Combine(dir, "226.reference.passed.cs")), problems[226].Tests[0]);
        var shared = await Judge.RunAsync(problems[226], "public TreeNode InvertTree(TreeNode root) { if (root != null) root.left = root.right = root; return root; }", submit: false);
        var (oddTree, _) = CustomTests.Parse(problems[104], [new("[1, null, null, 4]", "1")]);
        var unattached = await Judge.RunAsync(problems[104], File.ReadAllText(Path.Combine(dir, "104.reference.passed.cs")), submit: false, oddTree);
        var looped = await Judge.DebugAsync(problems[141], File.ReadAllText(Path.Combine(dir, "141.reference.passed.cs")), problems[141].Tests[0]);
        // Every coding problem has a simulation: its reference solution, laid out one statement to a line, runs with the debugger.
        var notSimulated = new List<string>();
        var unexplained = new List<string>();
        foreach (var p in problems.Values.Where(p => p.Project is null).OrderBy(p => p.Id).SelectMany(p => p.Languages.Select(p.In)))
        {
            var file = Path.Combine(dir, $"{p.Id}.reference.passed.{Languages.Extension(p.Lang)}");
            var code = !File.Exists(file) ? null : p.Lang == Languages.JavaScript ? File.ReadAllText(file).ReplaceLineEndings("\n") : Simulation.Format(File.ReadAllText(file));
            var sim = code is null ? null : await Judge.DebugAsync(p, code, p.Tests.FirstOrDefault(t => t.Example) ?? p.Tests[0]);
            if (sim?.Tests.FirstOrDefault() is not { Status: "passed", Steps.Count: > 1 }) notSimulated.Add($"{p.Id} {p.Lang} ({sim?.Status ?? "no reference"})");
            if (code is not null) unexplained.AddRange(Simulation.Unexplained(p, code, (sim?.Tests.FirstOrDefault()?.Steps ?? []).SelectMany(s => s.Vars).Select(v => v.Name)));
        }
        // The ways to solve each coding problem: code in both languages (run above), one reference solution with the accepted
        // complexities, and a word on what the next one improves for all but the last. Every way-* file is in a list.
        var waysMissing = new List<string>();
        foreach (var p in problems.Values.Where(p => p.Project is null).OrderBy(p => p.Id))
        {
            var ways = p.Solutions ?? [];
            bool ok = ways.Count >= 2 && p.Languages.All(l => Ways.Of(p.In(l), dir).Count == ways.Count)
                && ways.Count(w => w.File is null) == 1 && ways[0].File is not null
                && ways.Single(w => w.File is null) is var best && p.Complexity!.Time.Contains(best.Time) && p.Complexity.Space.Contains(best.Space)
                && ways.SkipLast(1).All(w => !string.IsNullOrWhiteSpace(w.Better)) && ways[^1].Better is null
                && ways.All(w => new[] { w.Name, w.Time, w.Space, w.Idea }.All(s => !string.IsNullOrWhiteSpace(s)));
            var files = Directory.GetFiles(dir, $"{p.Id}.way-*").Select(f => Path.GetFileName(f).Split('.')[1]["way-".Length..]).Distinct();
            if (!ok || files.Except(ways.Select(w => w.File!)).Any()) waysMissing.Add($"{p.Id}");
        }
        // JavaScript: the same problems, run by Jint.
        Problem Js(int id) => problems[id].In(Languages.JavaScript);
        Task<JudgeResult> DebugJs(int id) => Judge.DebugAsync(Js(id), File.ReadAllText(Path.Combine(dir, $"{id}.reference.passed.js")), Js(id).Tests[0]);
        var jsProblems = problems.Values.Where(p => p.Project is null).Select(p => p.In(Languages.JavaScript)).ToList();
        var csharpWords = new System.Text.RegularExpressions.Regex(@"Dictionary|HashSet|int\[|int\.M|\.Length|\.Count\b|Math\.M|char\.|Peek|\bdict\b|[^=!]==[^=]|\b(?!Number|ListNode|TreeNode)[A-Z]\w+\((?!\))|\(double\)|\b[=!]= ?null");
        var csharpTexts = jsProblems.Where(p => p.Hints!.Concat(p.Questions!).Append(p.Description).Append(p.Starter).Any(csharpWords.IsMatch)).Select(p => p.Id).ToList();
        var jsSum = await DebugJs(1);
        var jsGroups = await DebugJs(49);
        var jsList = await DebugJs(206);
        var jsLoop = await DebugJs(141);
        var jsTree = await DebugJs(226);
        var jsQueue = await DebugJs(102);
        var jsClosure = await DebugJs(543);
        var jsStack = await DebugJs(155);
        var jsForever = await Judge.DebugAsync(Js(125), "function isPalindrome(s) { let n = 0; while (true) n++; }", problems[125].Tests[0]);
        var jsSyntax = await Judge.RunAsync(Js(1), "function twoSum(nums, target) {\n    let x = ;\n}", submit: false);
        var jsThrown = await Judge.RunAsync(Js(1), "function twoSum(nums, target) {\n    console.log('n =', nums.length, [1, 'ab'], { a: 1 });\n    return nums.none.length;\n}", submit: false);
        var jsUndefined = await Judge.RunAsync(Js(1), "function twoSum(nums, target) { }", submit: false);
        var jsOwnNode = await Judge.RunAsync(Js(206), "class ListNode { constructor(val, next) { this.val = val; this.next = next; } }\n" + File.ReadAllText(Path.Combine(dir, "206.reference.passed.js")), submit: false);
        var jsNet = await Judge.RunAsync(Js(1), "function twoSum() { return [typeof System, typeof importNamespace, typeof require, typeof process, typeof fetch].filter(x => x !== 'undefined').length ? [9] : [8]; }", submit: false);
        bool ShowsVar(JudgeResult r, string text) => r.Tests.FirstOrDefault()?.Steps?.Any(s => s.Vars.Any(v => v.Value.Contains(text))) == true;
        var colorCode = "public int F(int[] a)\n{\n    IList<int> list = new List<int>();\n    Array.Sort(a);\n    return list.Count;\n}";
        var colors = (await LanguageService.ClassifyAsync(new(colorCode), default))
            .ToDictionary(t => colorCode.Split('\n')[t[0]].Substring(t[1], t[2]) + "@" + t[0], t => LanguageService.TokenTypes[t[3]]);
        var messy = await LanguageService.FormatAsync(new("public int F(int a){\n  if(a>0)\n{\nreturn a+1;\n        }\nreturn 0;}\n"), default);
        var classMessy = await LanguageService.FormatAsync(new("public class Solution{\npublic int F(int a){return a*2;}\n}"), default);
        var dictionaryCode = "public int F(string s)\n{\n    var d = new Dictionary<string, int>();\n    d.\n}";
        var dictionary = (await LanguageService.CompleteAsync(new(dictionaryCode, 4, 7), default)).Items.Select(i => i.Insert).ToList();
        var text = (await LanguageService.CompleteAsync(new("public int F(string s)\n{\n    return s.Le\n}", 3, 16), default)).Items.Select(i => i.Insert).ToList();
        var withClass = (await LanguageService.CompleteAsync(new("public class Solution\n{\n    public int F(int[] a) { return a.Le }\n}", 3, 39), default)).Items.Select(i => i.Insert).ToList();
        var listMembers = (await LanguageService.CompleteAsync(new("public int F(List<int> a)\n{\n    a.\n}", 3, 7), default)).Items;
        var typeNames = (await LanguageService.CompleteAsync(new("public class Node { }\npublic int F(int a)\n{\n    No\n}", 4, 7), default)).Items.Select(i => i.Insert).ToList();
        var stringMembers = (await LanguageService.CompleteAsync(new("public int F(string s)\n{\n    s.\n}", 3, 7), default)).Items.Select(i => i.Insert).ToList();
        var hint = await LanguageService.SignatureAsync(new("public int F(string s)\n{\n    var d = new Dictionary<string, int>();\n    d.TryGetValue(s, \n}", 4, 22), default);
        var errors = LanguageService.Check("public int F(string s)\n{\n    int x = \"a\";\n    return 0;\n}");
        var clean = LanguageService.Check("public int F(string s)\n{\n    return s.Length;\n}");
        var renameCode = "public int F(int[] nums)\n{\n    int sum = 0;\n    for (int i = 0; i < nums.Length; i++) sum += nums[i];\n    for (int i = 0; i < 2; i++) { }\n    return sum + Math.Max(1, 2);\n}\n";
        var renamedI = await LanguageService.RenameAsync(new(renameCode, 4, 14, "j"), default);
        var renamedMath = await LanguageService.RenameAsync(new(renameCode, 6, 20, null), default);
        var renamedClash = await LanguageService.RenameAsync(new(renameCode, 3, 10, "nums"), default);
        var (chatOk, chatReply, chatTools, chatMissing) = await ChatWithStandIn();
        // Claude Code's stream: text in pieces, a tool call, more text after it, then the result.
        var stream = new ClaudeStream();
        var streamed = new[]
        {
            """{"type":"system","subtype":"init","session_id":"s"}""",
            """{"type":"stream_event","event":{"type":"content_block_start","content_block":{"type":"text","text":""}}}""",
            """{"type":"stream_event","event":{"type":"content_block_delta","delta":{"type":"text_delta","text":"Line 3 "}}}""",
            """{"type":"stream_event","event":{"type":"content_block_delta","delta":{"type":"text_delta","text":"is off by one."}}}""",
            """{"type":"stream_event","event":{"type":"content_block_start","content_block":{"type":"tool_use","name":"mcp__interview-practice__save_feedback"}}}""",
            """{"type":"stream_event","event":{"type":"content_block_start","content_block":{"type":"text","text":""}}}""",
            """{"type":"stream_event","event":{"type":"content_block_delta","delta":{"type":"text_delta","text":"Saved."}}}""",
            """{"type":"result","subtype":"success","is_error":false,"result":"Saved."}""",
        }.SelectMany(stream.Read).ToList();
        var signedOut = new ClaudeStream().Read("""{"type":"result","is_error":true,"result":"Not logged in · Please run /login"}""").ToList();
        // Closing the page: a clock that only moves when the check says so.
        var t0 = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        var never = new PageWatch(TimeSpan.FromSeconds(10));
        var reload = new PageWatch(TimeSpan.FromSeconds(10));
        reload.Opened("a", t0); reload.Closed("a", t0); reload.Opened("b", t0.AddSeconds(2));
        var twoTabs = new PageWatch(TimeSpan.FromSeconds(10));
        twoTabs.Opened("a", t0); twoTabs.Opened("b", t0); twoTabs.Closed("a", t0);
        var closed = new PageWatch(TimeSpan.FromSeconds(10));
        closed.Opened("a", t0); closed.Closed("a", t0.AddSeconds(5));
        // Updating the downloaded version: two older copies in Downloads, and a "work" folder that isn't the app's.
        var downloads = Directory.CreateTempSubdirectory("old-copies-").FullName;
        string OldCopy(string folder, string file, DateTime changed)
        {
            var app = Directory.CreateDirectory(Path.Combine(downloads, folder, "InterviewPractice")).FullName;
            File.WriteAllText(Path.Combine(app, "InterviewPractice.exe"), "");
            var path = Path.Combine(app, "work", file);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, file);
            File.SetLastWriteTimeUtc(path, changed);
            return Path.Combine(app, "work");
        }
        OldCopy("InterviewPractice-win-x64", Path.Combine("1-two-sum", "Solution.cs"), t0);
        var newest = OldCopy("InterviewPractice-win-x64 (1)", "latest.json", t0.AddDays(2));
        Directory.CreateDirectory(Path.Combine(newest, "logs"));
        File.WriteAllText(Path.Combine(newest, "logs", "a.log"), "log");
        Directory.CreateDirectory(Path.Combine(downloads, "notes", "work"));
        File.WriteAllText(Path.Combine(downloads, "notes", "work", "x.txt"), "not the app's");
        var foundOld = WorkFolder.FindOld([downloads], depth: 3);
        var copiedTo = Path.Combine(downloads, "fixed");
        if (foundOld is not null) WorkFolder.Copy(foundOld, copiedTo);
        var onlyLogs = Directory.CreateDirectory(Path.Combine(downloads, "only-logs", "logs")).Parent!.FullName;
        var (inApp, removal, handOver) = InAppUpdate(downloads);
        // An app left running: GitHub is asked on the first check, not again within 6 hours, and again after.
        var githubAsked = 0;
        var clockNow = t0;
        var stayingUp = new Updates(new HttpClient(new StubGitHub(() => githubAsked++)), new Version(1, 9, 0), "win-x64", () => clockNow);
        var firstCheck = await stayingUp.CheckAsync();
        clockNow = t0.AddHours(5);
        await stayingUp.CheckAsync();
        var askedWithin6Hours = githubAsked;
        clockNow = t0.AddHours(6);
        var laterCheck = await stayingUp.CheckAsync();
        // The pattern guide: a pattern for each lesson, and the problems it names are in that lesson.
        var guide = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "wwwroot", "patterns.json")))!["patterns"]!.AsArray();
        var guideLessons = guide.Select(p => p!["lesson"]!.GetValue<string>()).ToList();
        var guideProblemsKnown = guide.All(p => p!["variations"]!.AsArray().All(v => problems.Values.Any(q =>
            q.Lesson == p["lesson"]!.GetValue<string>() && q.Title.StartsWith(v![2]!.GetValue<string>()))));
        // The pattern quiz: each problem says why its pattern fits; the stories don't name a pattern themselves; and a
        // round asks missed problems first, then new ones, with the patterns mixed.
        var tasks = problems.Values.Where(p => p.Project is not null).ToList();
        var exercises = problems.Values.Where(p => p.Project is null).ToList();
        var quizLessons = PatternQuiz.Lessons(problems.Values);
        var clueProblems = exercises.Where(p => string.IsNullOrWhiteSpace(p.Pattern?.Why)
            || (p.Pattern.Also ?? []).Concat(p.Pattern.Not ?? []).Any(c => !quizLessons.Contains(c.Key) || c.Key == p.Lesson || string.IsNullOrWhiteSpace(c.Value))
            || (p.Pattern.Also ?? []).Keys.Intersect((p.Pattern.Not ?? []).Keys).Any()).Select(p => p.Id).ToList();
        var giveaways = exercises.SelectMany(p => p.Variants!.Select((_, i) => (p.Id, Story: PatternQuiz.StoryOf(p, i))))
            .Where(s => s.Story == "" || System.Text.RegularExpressions.Regex.IsMatch(s.Story,
                @"\b(stack|window|prefix|hash\w*|dictionary|pointers?|linked|binary|trees?)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase)).Select(s => s.Id).ToList();
        var quizDay = new DateOnly(2026, 1, 10);
        var quizPool = exercises;
        QuizResult Asked(int daysAgo, string last) => new(1, last == PatternQuiz.Wrong ? 0 : 1, quizDay.AddDays(-daysAgo), last, null, 0);
        // Everything was asked: 3Sum and Two Sum were missed, and Koko's right answer is the oldest.
        var quizPast = quizPool.ToDictionary(p => p.Id, p => Asked(p.Id == 875 ? 30 : 2, p.Id is 1 or 15 ? PatternQuiz.Wrong : PatternQuiz.Right));
        var quizRounds = Enumerable.Range(0, 50).Select(seed => PatternQuiz.Round(quizPool, quizPast, new Random(seed))).ToList();
        var newFirst = PatternQuiz.Round(quizPool, quizPast.Where(r => r.Key != 20).ToDictionary(), new Random(1));
        // The AI engineer path: every stage's tasks and questions exist, and every AI task is in its stage.
        var pathStages = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "wwwroot", "ai-path.json")))!["stages"]!.AsArray().Select(s => s!).ToList();
        var aiQuestions = Written.Load()["ai"].Items.Select(i => i.Id).ToHashSet();
        // Design patterns: every page is complete, and every example compiles on its own.
        var design = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "wwwroot", "design-patterns.json")))!;
        var designGroups = design["groups"]!.AsArray().Select(g => g!.GetValue<string>()).ToList();
        var designPatterns = design["patterns"]!.AsArray().Select(p => p!).ToList();
        static int Count(System.Text.Json.Nodes.JsonNode p, string name) => p[name]!.AsArray().Count;
        var web = Path.Combine(AppContext.BaseDirectory, "wwwroot");
        var hebrewMissing = HebrewMissing(web);
        var hebrewGuides = HebrewGuideDifferences(web);
        // Architectures: the same, with who created each one and when, a picture, its folders and links to read more.
        var architectures = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "wwwroot", "architectures.json")))!;
        var archGroups = architectures["groups"]!.AsArray().Select(g => g!.GetValue<string>()).ToList();
        var archPages = architectures["architectures"]!.AsArray().Select(a => a!).ToList();
        static List<string> ExampleErrors(List<System.Text.Json.Nodes.JsonNode> pages) => pages.SelectMany(p => Judge.Errors(Judge.CompilationFor(null, Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(
            Judge.UsingsAsGlobal() + "\n" + p["code"]!.GetValue<string>())).GetDiagnostics(), "").Select(e => $"{p["name"]}: {e.Message}")).ToList();
        var designErrors = ExampleErrors(designPatterns);
        var archErrors = ExampleErrors(archPages);
        static List<int> Ids(System.Text.Json.Nodes.JsonNode stage, string name) => stage[name]!.AsArray().Select(i => i!.GetValue<int>()).ToList();
        // Real-world tasks: the code is one file of a small project, and the compiler knows the other files.
        string Solution(string name) => File.ReadAllText(Path.Combine(dir, name)).ReplaceLineEndings("\n");
        var starterErrors = tasks.SelectMany(t => LanguageService.Check(t.Starter, t.Project).Select(e => $"{t.Id}: {e.Message}")).ToList();
        var fileErrors = exercises.SelectMany(p => LanguageService.Check(p.Starter)).Count(e => e.Message.Contains("In "));
        var pricing = problems[9002].Project;
        var pricingStart = problems[9002].Starter.Split("        throw")[0];
        async Task<List<string>> Offered(string line) => (await LanguageService.CompleteAsync(
            new(pricingStart + line + "\n    }\n}\n", pricingStart.Split('\n').Length, line.Length + 1), default, pricing)).Items.Select(i => i.Insert).ToList();
        var orderMembers = await Offered("        order.");
        var fieldMembers = await Offered("        _customers.");
        var projectTypes = await Offered("        Cust");
        var alone = LanguageService.Check(problems[9002].Starter);
        var fileColors = await LanguageService.ClassifyAsync(new(pricing!.Files[0].Code), default, pricing);
        var renameOrder = await LanguageService.RenameAsync(new(pricingStart + "        order.Lines.Clear();\n    }\n}\n", pricingStart.Split('\n').Length, 10, null), default, pricing);
        var renameLines = await LanguageService.RenameAsync(new(pricingStart + "        order.Lines.Clear();\n    }\n}\n", pricingStart.Split('\n').Length, 16, null), default, pricing);
        var renamedClass = await Judge.RunAsync(problems[9002], problems[9002].Starter.Replace("PricingService", "Prices"), submit: false);
        var limiterDebug = await Judge.DebugAsync(problems[9004], Solution("9004.reference.passed.cs"), problems[9004].Tests[0]);
        var debugProblems = new List<string>();
        foreach (var t in tasks)
            foreach (var (file, example) in Directory.GetFiles(dir, $"{t.Id}.*.passed.cs").SelectMany(f => t.Tests.Where(x => x.Example).Select(x => (f, x))))
            {
                var debugged = await Judge.DebugAsync(t, Solution(Path.GetFileName(file)), example);
                if (debugged.Status != "passed" || debugged.Tests[0].Steps is not { Count: > 0 })
                    debugProblems.Add($" {Path.GetFileName(file)} {example.Name}: {debugged.Status} {debugged.Diagnostics.FirstOrDefault()?.Message}");
            }
        // A task that works with JSON, which the automatic usings don't include.
        var readerStart = problems[9202].Starter.Split("        throw")[0];
        var jsonMembers = (await LanguageService.CompleteAsync(new(readerStart + "        JsonSerializer.\n    }\n}\n", readerStart.Split('\n').Length, 24), default, problems[9202].Project)).Items.Select(i => i.Insert).ToList();
        var nodeSteps = await Judge.DebugAsync(problems[9202], Solution("9202.json-node.passed.cs"), problems[9202].Tests[0]);
        var failedTask = await Judge.RunAsync(problems[9003], Solution("9003.never-saves.wrong-answer.cs"), submit: false);
        List<(string, bool)> results =
        [
            ("tasks: every starter compiles with its project" + string.Concat(starterErrors.Select(e => " " + e)), tasks.Count >= 4 && starterErrors.Count == 0 && fileErrors == 0),
            ("tasks: each has its files, at least two examples, and the names that its tests use",
                tasks.All(t => (t.Lesson == Problems.TasksLesson || pathStages.Any(s => s["lesson"]!.GetValue<string>() == t.Lesson)) && t.Project!.Files.Count > 0 && t.Tests.Count(x => x.Example) >= 2
                    && t.Project.Keep.Count > 0 && t.Project.Keep.All(k => t.Starter.Contains(k) && t.Project.Tests.Contains(k)))),
            ("AI engineer path: each stage has a lesson, its own tasks and known questions", pathStages.Count > 0 && pathStages.All(s =>
                s["sections"]!.AsArray().Count >= 3 && Ids(s, "questions") is { Count: >= 5 } asks && asks.Distinct().Count() == asks.Count && asks.All(aiQuestions.Contains)
                && Ids(s, "tasks").SequenceEqual(tasks.Where(t => t.Lesson == s["lesson"]!.GetValue<string>()).OrderBy(t => t.Order).Select(t => t.Id))
                && Ids(s, "tasks").Count > 0)),
            ("design patterns: each has its group, problem, when to use it, an example, .NET uses, mistakes and an interview question",
                designPatterns.Count >= 16 && designPatterns.Select(p => p["name"]!.GetValue<string>()).Distinct().Count() == designPatterns.Count
                && designPatterns.All(p => designGroups.Contains(p["group"]!.GetValue<string>()) && p["summary"]!.GetValue<string>().Length > 0
                    && Count(p, "problem") > 0 && Count(p, "use") > 0 && Count(p, "avoid") > 0 && Count(p, "dotnet") > 0 && Count(p, "mistakes") > 0
                    && p["interview"]!["question"]!.GetValue<string>().EndsWith('?') && Count(p["interview"]!, "points") >= 3)
                && design["overview"]!["sections"]![0]!["table"]!["rows"]!.AsArray().Count == designPatterns.Count),
            ("design patterns: every example compiles" + string.Concat(designErrors.Select(e => " " + e)), designErrors.Count == 0),
            ("architectures: each has its group, who and when, the idea, a picture, folders, an example, mistakes, an interview question and links",
                archPages.Count >= 12 && archPages.Select(a => a["name"]!.GetValue<string>()).Distinct().Count() == archPages.Count
                && archPages.All(a => archGroups.Contains(a["group"]!.GetValue<string>())
                    && new[] { "year", "who", "summary", "tree" }.All(name => a[name]!.GetValue<string>().Length > 0)
                    && Count(a, "history") > 0 && Count(a, "idea") > 0 && Count(a, "use") > 0 && Count(a, "avoid") > 0 && Count(a, "mistakes") > 0
                    && a["picture"]!["direction"]!.GetValue<string>() is "rows" or "columns" && Count(a["picture"]!, "parts") >= 3
                    && a["interview"]!["question"]!.GetValue<string>().EndsWith('?') && Count(a["interview"]!, "points") >= 3
                    && Count(a, "sources") > 0 && a["sources"]!.AsArray().All(s => s!["url"]!.GetValue<string>().StartsWith("https://")))
                && architectures["overview"]!["sections"]![0]!["table"]!["rows"]!.AsArray().Select(r => r![0]!.GetValue<string>())
                    .SequenceEqual(archPages.Select(a => a["name"]!.GetValue<string>()))),
            ("architectures: every example compiles" + string.Concat(archErrors.Select(e => " " + e)), archErrors.Count == 0),
            ("Hebrew: every text of the page and every t('…') in the scripts has a translation in he.js" + string.Concat(hebrewMissing.Select(k => $" \"{k}\"")),
                hebrewMissing.Count == 0),
            ("Hebrew: each guide has a Hebrew copy with the same parts, and the same code, names, lessons and ids" + string.Concat(hebrewGuides.Select(d => " " + d)),
                hebrewGuides.Count == 0),
            ("Hebrew: the tutor is asked to answer in Hebrew only when the app is in Hebrew",
                Chat.LanguageNote("he").Contains("answer in Hebrew") && Chat.LanguageNote("en") == "" && Chat.LanguageNote(null) == ""),
            ("tasks: no trace table or complexities are needed to submit", tasks.All(t => CodingPractice.SubmitError(t, new Work("", "", "", "", 0, 0)) is null)
                && CodingPractice.SubmitError(problems[1], new Work("", "", "", "", 0, 0)) is not null),
            ("submit: every problem has its time and space complexity, and the answer is checked however it's written",
                problems.Values.Where(p => p.Project is null).All(p => p.Complexity is { Time.Count: > 0, Space.Count: > 0 })
                && tasks.All(t => t.Complexity is null && Complexity.Check(t, new Work("", "O(n)", "O(1)", "", 0, 0)) is null)
                && Complexity.Check(problems[1], new Work("", "O(N)", "o( n )", "", 0, 0)) is { Time.Correct: true, Space.Correct: true }
                && Complexity.Check(problems[1], new Work("", "O(n²)", "O(1)", "", 0, 0)) is { Time: { Correct: false, Expected: "O(n)" }, Space.Correct: false }
                && Complexity.Check(problems[853], new Work("", "O(n * log(n))", "O(n)", "", 0, 0)) is { Time.Correct: true }
                && Complexity.Check(problems[15], new Work("", "O(n^2)", "O(1)", "", 0, 0)) is { Time.Correct: true, Space.Correct: true }
                && Complexity.Check(problems[74], new Work("", "O(log(m*n))", "O(1)", "", 0, 0)) is { Time.Correct: true }
                && Complexity.Check(problems[704], new Work("", "O(log2 n)", "", "", 0, 0)) is { Time.Correct: true, Space.Correct: false }),
            ("submit: skipping the trace and questions still needs both complexities, but no trace rows",
                CodingPractice.SubmitError(problems[1], new Work("", "O(n)", "O(n)", "", 0, 0, SkipTrace: true)) is null
                && CodingPractice.SubmitError(problems[1], new Work("", "", "O(n)", "", 0, 0, SkipTrace: true)) is not null
                && CodingPractice.SubmitError(problems[1], new Work("", "O(n)", "O(n)", "", 0, 0)) is not null),
            ("tasks: the editor offers the members and types of the project's other files",
                orderMembers.Contains("Lines") && orderMembers.Contains("CouponCode") && !orderMembers.Contains("Deconstruct")
                && fieldMembers.Contains("Find") && projectTypes.Contains("CustomerLevel") && alone.Count > 0),
            ("tasks: a read-only file is colored too", fileColors.Any(c => LanguageService.TokenTypes[c[3]] == "class")),
            ("tasks: rename changes your own names, not those of the project", renameOrder is { Error: null, Name: "order", Ranges.Count: 2 } && renameLines.Error is not null),
            ("tasks: when the tests can't find your class, the error says to keep its name",
                renamedClass.Status == "compile-error" && renamedClass.Diagnostics[0].Message.Contains("Keep the names")),
            ("tasks: the debugger shows the state in the class's fields, and what a dictionary holds",
                limiterDebug.Status == "passed" && limiterDebug.Tests[0].Steps!.Any(s => s.Vars.Any(v => v.Name == "_allowed" && v.Value.Contains("ana")))),
            ("tasks: the debugger steps through every task's solution" + string.Concat(debugProblems), debugProblems.Count == 0),
            ("tasks: JSON works in the editor and the debugger", jsonMembers.Contains("Deserialize")
                && nodeSteps.Tests[0].Steps!.Any(s => s.Vars.Any(v => v.Name == "node" && v.Value.Contains("Charged twice")))),
            ("tasks: a failed test shows each input on its own line, and enum values by name",
                failedTask.Tests.First(t => t.Status == "wrong-answer") is { } shown && shown.Input.Contains("\n[{\"room\"") && shown.Actual!.Contains("\"Accepted\"")),
            ("format (Ctrl+K Ctrl+D) lays out a method as Visual Studio does, without adding a class around it",
                messy == "public int F(int a)\n{\n    if (a > 0)\n    {\n        return a + 1;\n    }\n    return 0;\n}\n"),
            ("format leaves a class that you wrote in place, and formats inside it",
                classMessy == "public class Solution\n{\n    public int F(int a) { return a * 2; }\n}"),
            ("work folder: an update finds the newest older copy of the app and copies its work, without the logs",
                foundOld == newest && File.Exists(Path.Combine(copiedTo, "latest.json")) && !Directory.Exists(Path.Combine(copiedTo, "logs"))
                && File.Exists(Path.Combine(newest, "latest.json"))),
            ("work folder: a folder with only logs isn't saved work, and nothing is found where no copy is",
                !WorkFolder.HasWork(onlyLogs) && WorkFolder.FindOld([Path.Combine(downloads, "notes")], depth: 3) is null),
            ("pattern guide: every lesson has a pattern, in the lessons' order", guideLessons.SequenceEqual(exercises.Select(p => p.Lesson).Distinct().Order(StringComparer.Ordinal))),
            ("pattern guide: every pattern says when to use it, for the quiz", guide.All(p => !string.IsNullOrWhiteSpace(p!["sign"]?.GetValue<string>()))),
            ("pattern guide: each problem it names is in that lesson", guideProblemsKnown),
            ("pattern quiz: every problem says why its pattern fits, and its other patterns are known lessons" + (clueProblems.Count > 0 ? $" ({string.Join(", ", clueProblems)})" : ""), clueProblems.Count == 0),
            ("pattern quiz: no story names a pattern" + (giveaways.Count > 0 ? $" ({string.Join(", ", giveaways)})" : ""), giveaways.Count == 0),
            ("pattern quiz: a round has 10 different problems, at most 2 of each pattern, with the missed and oldest ones in it",
                quizRounds.All(r => r.Select(q => q.Id).Distinct().Count() == 10 && r.GroupBy(q => problems[q.Id].Lesson).All(g => g.Count() <= 2)
                    && new[] { 1, 15, 875 }.All(id => r.Any(q => q.Id == id))) && newFirst.Any(q => q.Id == 20)),
            ("pattern quiz: a problem asked before gets its other story, and few problems make a short round",
                quizRounds.All(r => r.All(q => q.Story == 1 && q.Text == PatternQuiz.StoryOf(problems[q.Id], 1) && !q.Text.Contains("In the code")))
                && PatternQuiz.Round(quizPool.Take(3).ToList(), [], new Random(1)).Count == 3 && PatternQuiz.Round([], [], new Random(1)).Count == 0),
            ("pattern quiz: the best pattern is right, another that solves it works, a tempting one is wrong with why",
                PatternQuiz.Grade(problems[643], "3. Sliding window") == ("right", null)
                && PatternQuiz.Grade(problems[643], "4. Prefix sum") is ("works", { Length: > 0 })
                && PatternQuiz.Grade(problems[560], "3. Sliding window") is ("wrong", { Length: > 0 })
                && PatternQuiz.Grade(problems[560], "6. Stack") == ("wrong", null) && PatternQuiz.Grade(problems[560], null) == ("wrong", null)),
            ("the app keeps running until a page has opened", !never.ShouldStop(t0.AddHours(1))),
            ("the app keeps running through a reload, and while another tab is open",
                !reload.ShouldStop(t0.AddMinutes(5)) && !twoTabs.ShouldStop(t0.AddMinutes(5))),
            ("the app stops 10 seconds after its last page closed",
                !closed.ShouldStop(t0.AddSeconds(14)) && closed.ShouldStop(t0.AddSeconds(15))),
            ("updates: a newer GitHub release is offered, the same or an older one isn't",
                Updates.Newer("""{"tag_name":"v1.4.0","html_url":"https://github.com/BennyReznik/InterviewPractice/releases/tag/v1.4.0"}""", new Version(1, 3, 0, 0), "win-x64") is { Version: "1.4.0" }
                && Updates.Newer("""{"tag_name":"v1.3","html_url":"https://github.com/x"}""", new Version(1, 3, 0, 0), "win-x64") is null
                && Updates.Newer("""{"tag_name":"v1.2.2","html_url":"https://github.com/x"}""", new Version(1, 3, 0), "win-x64") is null),
            ("updates: an odd tag or a link outside GitHub isn't offered",
                Updates.Newer("""{"tag_name":"latest","html_url":"https://github.com/x"}""", new Version(1, 3, 0), "win-x64") is null
                && Updates.Newer("""{"tag_name":"v9.0.0","html_url":"https://example.com/x"}""", new Version(1, 3, 0), "win-x64") is null),
            ("updates: the download is this computer's zip, straight from GitHub; none if the release lacks it",
                Updates.Newer(ReleaseWithZips, new Version(1, 3, 0), "osx-arm64") is { Download: "https://github.com/o/r/releases/download/v1.4.0/InterviewPractice-osx-arm64.zip" }
                && Updates.Newer(ReleaseWithZips, new Version(1, 3, 0), "osx-x64") is { Download: null }
                && Updates.Newer(ReleaseWithZips, new Version(1, 3, 0), "linux-x64") is { Download: null }),
            ("updates: the download's SHA-256 comes from GitHub's digest, lowercase; a malformed digest gives none",
                Updates.Newer(ReleaseWithZips.Replace("\"name\":\"InterviewPractice-osx-arm64.zip\"", $"\"name\":\"InterviewPractice-osx-arm64.zip\",\"digest\":\"sha256:{new string('A', 64)}\""),
                    new Version(1, 3, 0), "osx-arm64") is { Sha256: var sha } && sha == new string('a', 64)
                && Updates.Newer(ReleaseWithZips.Replace("\"name\":\"InterviewPractice-osx-arm64.zip\"", "\"name\":\"InterviewPractice-osx-arm64.zip\",\"digest\":\"md5:abc\""),
                    new Version(1, 3, 0), "osx-arm64") is { Sha256: null }),
            .. inApp,
            .. removal,
            ("version label: a release shows its number; Docker shows the release and commits after it, or just the commit",
                WebApp.BuildLabel(new Version(1, 9, 2), "v1.9.1 2 6a357f3") is ("v1.9.2", _)
                && WebApp.BuildLabel(Updates.Unreleased, "v1.9.1 2 6a357f3") is ("v1.9.1+2", var title) && title.Contains("6a357f3")
                && WebApp.BuildLabel(Updates.Unreleased, "v1.9.1 0 6a357f3") is ("v1.9.1", _)
                && WebApp.BuildLabel(Updates.Unreleased, "- 0 6a357f3") is ("6a357f3", _)
                && WebApp.BuildLabel(Updates.Unreleased, "- 0 -") is null && WebApp.BuildLabel(Updates.Unreleased, null) is null),
            ("updates: an app left running asks GitHub again after 6 hours, not on every page load",
                firstCheck is { Version: "1.9.1" } && askedWithin6Hours == 1 && githubAsked == 2 && laterCheck is { Version: "1.9.1" }),
            ("updates: the new version gets the old folder, process and removal choice, and the other options stay",
                handOver.HandOver == new HandOver("/old/InterviewPractice", 42, true) && handOver.Options.SequenceEqual(["--keep-running"])),
            ("page ids are short letters, digits and dashes", PageWatch.IsValidId(Guid.NewGuid().ToString()) && !PageWatch.IsValidId("../x") && !PageWatch.IsValidId(new string('a', 65))),
            ("chat runs the agent's command with the prompt on standard input and its tools off",
                chatOk && chatReply.Contains("args: -p --output-format stream-json --verbose --include-partial-messages --tools  --strict-mcp-config") && chatReply.Contains("prompt: Why does it fail?")),
            ("chat gives Claude Code this app's tutor tools and no others, but not save_feedback (its review is in the chat)",
                chatTools.Contains("--tools  --strict-mcp-config --mcp-config ") && chatTools.Contains("--allowedTools mcp__interview-practice")
                && chatTools.Contains("--disallowedTools mcp__interview-practice__save_feedback")),
            ("chat streams Claude Code's reply, says which tool it uses, and starts a new paragraph after it",
                string.Concat(streamed.Where(e => e.Type == "text").Select(e => e.Text)) == "Line 3 is off by one.\n\nSaved." &&
                streamed.Any(e => e is { Type: "tool", Text: "Saving the review next to your work" }) && streamed[^1].Type == "done" && stream.Finished),
            ("chat tells you to sign in when Claude Code isn't signed in", signedOut is [{ Type: "error" } signIn] && signIn.Text!.Contains("run claude and sign in")),
            ("chat says when the agent's command isn't installed", !chatMissing.Ok && chatMissing.Text.Contains("codex command wasn't found")),
            ("completion after a dot shows the members of that type", dictionary.Contains("ContainsKey") && dictionary.Contains("TryGetValue") && dictionary.Contains("GetValueOrDefault") && !dictionary.Contains("Length")),
            ("completion keeps common LINQ and drops rare LINQ and plumbing",
                listMembers.Any(i => i.Insert == "Where") && listMembers.All(i => i.Insert is not ("Aggregate" or "AsParallel" or "GetHashCode" or "EnsureCapacity"))),
            ("completion shows Count and Max once, not also the LINQ copies", listMembers.Count(i => i.Insert == "Count") == 1 && listMembers.Count(i => i.Insert == "Max") == 1),
            ("completion keeps string methods that .NET also offers as extensions", new[] { "EndsWith", "TrimEnd", "StartsWith", "ToLower", "LastIndexOf", "IndexOf" }.All(stringMembers.Contains)),
            ("completion shows your own types but not rare .NET types",
                typeNames.Contains("Node") && !typeNames.Contains("NotSupportedException") && !typeNames.Contains("NormalizationForm")),
            ("completion filters by the word being typed", text.Contains("Length") && !text.Contains("Substring")),
            ("completion works with a full class Solution", withClass.Contains("Length")),
            ("parameter hints show the overload and the current parameter", hint?.Items.Any(s => s.Label.Contains("TryGetValue(string key, out int value)")) == true && hint.ActiveParameter == 1),
            ("coloring knows interfaces, classes, methods and locals by line",
                colors.GetValueOrDefault("IList@2") == "interface" && colors.GetValueOrDefault("List@2") == "class" &&
                colors.GetValueOrDefault("Array@3") == "class" && colors.GetValueOrDefault("Sort@3") == "method" &&
                colors.GetValueOrDefault("a@3") == "parameter" && colors.GetValueOrDefault("list@4") == "variable"),
            ("errors while typing use editor line numbers", errors is [{ Line: 3 }] && clean.Count == 0),
            ("javascript: every coding problem has a starter with the function the tests call, and the tasks stay in C#",
                jsProblems.Count == 44 && jsProblems.All(p => p.Starter.Contains($"function {p.Method}(") && p.Keep[0] == p.Method)
                && Js(1).Starter.Contains("@param {number[]} nums") && Js(15).Starter.Contains("@return {number[][]}") && Js(206).Starter.Contains("@param {ListNode} head")
                && problems[9001].In(Languages.JavaScript).Lang == Languages.CSharp),
            ($"javascript: no hint, question or starter names a C# type{(csharpTexts.Count > 0 ? ": " + string.Join(", ", csharpTexts) + " do" : "")}", csharpTexts.Count == 0),
            ("javascript: the debugger shows maps, lists, cycles, trees, queues and an outer function's variables",
                jsSum.Tests[0].Steps![0] is { Line: 2, Vars: [{ Name: "nums" }, { Name: "target" }] } && ShowsVar(jsSum, "{3: 0") && ShowsVar(jsGroups, "{\"aet\": [\"eat\"") && ShowsVar(jsList, "2 → 1") && ShowsVar(jsLoop, "(back to node 1)")
                && ShowsVar(jsTree, "tree [4, 7, 2, 9, 6, 3, 1]") && ShowsVar(jsQueue, "[9, 20]")
                && ShowsVar(jsStack, "[-2, 0, -3]") && jsStack.Tests[0].Steps!.Any(s => s.Vars.Any(v => v.Name == "this.stack"))
                && jsClosure.Tests[0].Steps!.Any(s => s.Vars.Any(v => v.Name == "best") && s.Vars.Any(v => v.Name == "node"))),
            ("javascript: the debugger stops an endless loop", jsForever.Tests.FirstOrDefault()?.Error?.Contains("Stopped after") == true),
            ("javascript: a syntax error has its line, and a thrown error its line and the output before it",
                jsSyntax is { Status: "compile-error", Diagnostics: [{ Line: 2 }] } && jsThrown.Tests[0].Error is { } thrown && thrown.StartsWith("TypeError") && thrown.EndsWith("(line 3)")
                && jsThrown.Tests[0].Output?.Trim() == "n = 4 [1, \"ab\"] {'a': 1}"),
            ("javascript: a missing return shows as undefined", jsUndefined.Tests[0] is { Status: "wrong-answer", Actual: "undefined" }),
            ("javascript: a list problem works with LeetCode's own ListNode pasted in", jsOwnNode.Status == "passed"),
            ("javascript: the code can't reach .NET, files or the network", jsNet.Tests[0].Actual == "[8]"),
            ("debugger records lines and changing values", traced.Status == "passed" && steps.Count >= 6 &&
                steps[0].Line == 3 && steps.Any(s => s.Line == 6) && steps.Any(s => s.Vars.Any(v => v.Name == "left" && v.Value == "1"))),
            ("debugger keeps line numbers for statements without braces", steps.Any(s => s.Line == 8)),
            ("debugger stops an endless loop", forever.Tests.FirstOrDefault()?.Error?.Contains("Stopped after") == true),
            ("debugger handles switch, Span and local functions", fancy.Status == "passed" && fancy.Tests[0].Steps!.Count > 0),
            ("debugger shows a linked list as 1 → 2 → 3", reversed.Status == "passed" && ShowsVar(reversed, "2 → 1")),
            ("debugger shows where a cycle goes back to", looped.Status == "passed" && ShowsVar(looped, "(back to node 1)")),
            ("debugger shows a tree level by level, and a queue of nodes as their values", inverted.Status == "passed" && ShowsVar(inverted, "tree [4, 7, 2, 9, 6, 3, 1]") && ShowsVar(inverted, "tree [4, 7, 7, 6, 9, 6, 9]")
                && queued.Status == "passed" && ShowsVar(queued, "tree [3, 9, 20, null, null, 15, 7]") && queued.Tests[0].Steps!.Any(s => s.Vars.Any(v => v.Name == "queue" && v.Value == "[9, 20]"))),
            ("trees: a returned tree whose nodes loop is an error, not an endless run", shared.Status == "runtime-error" && shared.Tests[0].Error!.Contains("isn't a tree")),
            ("trees: an own test with values under a missing node is refused", unattached.Tests[^1] is { Custom: true, Status: "runtime-error" } odd && odd.Error!.Contains("does not match")),
            ("every problem has at least two follow-up questions", problems.Values.All(p => p.Questions is { Count: >= 2 } q && q.All(s => !string.IsNullOrWhiteSpace(s)))),
            ("written questions load, with unique ids and at least three key points each", Written.Load() is { Count: > 0 } tracks &&
                tracks.Values.All(t => t.Items.Count > 0 && t.Items.Select(i => i.Id).Distinct().Count() == t.Items.Count &&
                    t.Items.All(i => i.Points.Count >= 3 && !string.IsNullOrWhiteSpace(i.Question) && !string.IsNullOrWhiteSpace(i.Group)))),
            ("diagrams: arrows to missing boxes and unknown box types are refused, and reviews list the arrows",
                Written.CheckDiagram(new([new("a", "service", "API", 0, 0)], [new("a", "b", "")])) is not null &&
                Written.CheckDiagram(new([new("a", "spaceship", "API", 0, 0)], [])) is not null &&
                Written.CheckDiagram(new([new("a", "service", "API", 0, 0), new("b", "database", "Orders", 0, 0)], [new("a", "b", "writes")])) is null &&
                Written.Describe(new([new("a", "service", "API", 0, 0), new("b", "database", "Orders", 0, 0), new("c", "cache", "Redis", 0, 0)], [new("a", "b", "writes")]))
                    is ["API (service) → Orders (database): writes", "Redis (cache), not connected"]),
            ("the log file gets messages with their level, and errors with the exception",
                logText.Contains("INFO  App: Run problem 1: passed") && logText.Contains("ERROR App: Something failed") && logText.Contains("boom")),
            ("agent setup adds the server to a JSON config, keeps other servers and makes a backup",
                copilotOk && copilot["mcpServers"]?["interview-practice"]?["type"]?.GetValue<string>() == "http" &&
                copilot["mcpServers"]?["other"] is not null && Directory.GetFiles(Path.GetDirectoryName(copilotFile)!, "*.bak-*").Length == 1),
            ("agent setup uses each agent's own keys (Gemini: httpUrl)",
                geminiOk && gemini["mcpServers"]?["interview-practice"]?["httpUrl"]?.GetValue<string>() == "http://localhost:5190/mcp"),
            ("Codex setup replaces its own TOML table once and keeps the rest",
                codex.Split("[mcp_servers.interview-practice]").Length == 2 && !codex.Contains("http://old") && !codex.Contains("args = [\"a\"]") &&
                codex.Contains("[mcp_servers.other]") && codex.Contains("model = \"x\"") && codex.Contains("url = \"http://localhost:5190/mcp\"")),
            ("agent setup leaves an invalid config file alone, and Docker can't set up agents",
                !broken.Ok && File.ReadAllText(brokenFile) == "{ not json" && !dockerSetup.Ok),
            ("agents without a confirmed format get steps, not automatic setup",
                agentList.Single(a => a.Id == "cursor") is { CanSetUp: false } cursor && cursor.Steps.Contains("http://localhost:5190/mcp") &&
                agentList.Single(a => a.Id == "vscode").Configured && agentList.Single(a => a.Id == "claude-desktop").Steps.Contains("/apps/InterviewPractice")),
            ("every problem has at least two interview versions", exercises.All(p => p.Variants is { Count: >= 2 } v && v.All(s => s.Contains("In the code:")))),
            ("every trace column has a description", exercises.All(p => p.TraceHelp?.Count == p.TraceColumns.Count && p.TraceHelp.All(s => !string.IsNullOrWhiteSpace(s)))),
            ("every problem has at least two hints", problems.Values.All(p => p.Hints is { Count: >= 2 } h && h.All(s => !string.IsNullOrWhiteSpace(s)))),
            ("first solve is due in 3 days", first.Due == day.AddDays(3)),
            ("solving again without starting a review changes nothing", Reviews.Solved(first, day.AddDays(3)) == first),
            ("first review leads to day 7", second.Due == day.AddDays(7) && !second.Started),
            ("a late first review still leaves 3 days", late.Due == day.AddDays(13)),
            ("later reviews come 10, 20, 30, then every 60 days", third.Due == day.AddDays(17) && fourth.Due == day.AddDays(37) &&
                fifth.Due == day.AddDays(67) && sixth.Due == day.AddDays(127) && seventh.Due == day.AddDays(187) && seventh.Stage == 6),
            ("a schedule that used to stop resumes 10 days after it finished", resumed.Due == day.AddDays(17)),
            ("a review with help repeats the gap that led to it: 3, 4, 10, then 60 days",
                Rated(started, 3, Reviews.Help) is { Stage: 0 } help0 && help0.Due == day.AddDays(6) &&
                Rated(second, 7, Reviews.Help) is { Stage: 1 } help1 && help1.Due == day.AddDays(11) &&
                Rated(third, 17, Reviews.Help) is { Stage: 2 } help2 && help2.Due == day.AddDays(27) &&
                Rated(seventh, 187, Reviews.Help).Due == day.AddDays(247)),
            ("after seeing the solution, it comes back the next day, and then the gaps start over",
                relearn.Due == day.AddDays(38) && relearned.Due == day.AddDays(41) && Rated(relearned, 41, Reviews.Memory).Due == day.AddDays(44) &&
                Rated(Rated(relearned, 41, Reviews.Memory), 44, Reviews.Memory).Due == day.AddDays(54) &&
                Rated(relearn, 38, Reviews.Help).Due == day.AddDays(39)),
            ("a first solve after seeing the solution is due the next day, and has no 'with help'",
                Reviews.Rate(first, Reviews.Solution, day)?.Due == day.AddDays(1) && Reviews.Rate(first, Reviews.Help, day) is null && Reviews.Choices(first).Count == 2),
            ("changing the answer starts from the same place, however often it's changed",
                Reviews.Rate(Reviews.Rate(fourth, Reviews.Solution, day.AddDays(17)), Reviews.Memory, day.AddDays(17)) == fourth),
            ("the answer can't change on a later day, during a review, or to something unknown",
                Reviews.Rate(fourth, Reviews.Help, day.AddDays(18)) is null && Reviews.Rate(fourth with { Started = true }, Reviews.Help, day.AddDays(17)) is null &&
                Reviews.Rate(fourth, "easy", day.AddDays(17)) is null && Reviews.Choices(new Review(day, 2, day)).Count == 0),
            ("hints or 3 failed runs in a review suggest 'with help', and say why",
                Reviews.Suggest(started, 0, 2) == (Reviews.Memory, null) && Reviews.Suggest(started, 1, 3) == (Reviews.Help, "you used 1 hint and 3 runs failed") &&
                Reviews.Suggest(null, 3, 9).Rating == Reviews.Memory &&
                Reviews.Suggest(started, 2, 4, noteShown: true).Why == "you used 2 hints, 4 runs failed and you opened your note"),
            ("watching the simulation suggests 'with help', and showing its code 'saw the solution', even on a first solve",
                Reviews.Suggest(started, 0, 0, simulated: true) == (Reviews.Help, "you watched the simulation") &&
                Reviews.Suggest(null, 0, 0, simulated: true, solutionShown: true).Rating == Reviews.Solution && Reviews.Suggest(started, 1, 0, solutionShown: true).Rating == Reviews.Solution),
            ("a slower solution suggests 'with help', but not on a first solve",
                Reviews.Suggest(started, 0, 0, slowerShown: true) == (Reviews.Help, "you looked at a slower solution") && Reviews.Suggest(null, 0, 0, slowerShown: true).Rating == Reviews.Memory),
            ($"every coding problem has solutions from brute force to the best one, in both languages{(waysMissing.Count > 0 ? ": not " + string.Join(", ", waysMissing) : "")}", waysMissing.Count == 0),
            ("the solutions before the reference one's speed are help, and the others the full answer",
                string.Join(",", Ways.Of(problems[1], dir).Select(w => $"{w.Time} {w.Full} {w.Passes}")) == "n² False False,n log n False True,n True True" &&
                Ways.Of(problems[49], dir).Select(w => w.Full).SequenceEqual([false, true, true])),
            ("the simulation lays out one statement to a line, and keeps a short list on one line",
                Simulation.Format("public int[] F(int[] a) { if (a.Length > 1) return new[] { a[0], a[1] }; return new int[] { 1, 2 }; }")
                    == "public int[] F(int[] a)\n{\n    if (a.Length > 1)\n        return new[] { a[0], a[1] };\n    return new int[] { 1, 2 };\n}\n"),
            ($"every coding problem's reference solution runs in the simulation{(notSimulated.Count > 0 ? ": not " + string.Join(", ", notSimulated) : "")}", notSimulated.Count == 0),
            ($"the simulation explains every line and variable of each reference solution{(unexplained.Count > 0 ? ": not " + string.Join(", ", unexplained) : "")}", unexplained.Count == 0),
            ("own test is parsed and an empty one skipped", goodError is null && good.Count == 1 && good[0].Args.Count == 2),
            ("own test with bad JSON is refused", badJson is not null),
            ("own test with a missing parameter is refused", badCount is not null),
            ("own test needs a prediction", noGuess is not null),
            ("a wrong prediction doesn't fail the solution", judged.Status == "passed" && judged.Tests[^1] is { Custom: true, Status: "wrong-answer" }),
            ("rename changes one loop's i, not the other loop's", renamedI.Error is null && renamedI.Ranges.Count == 4 && renamedI.Ranges.All(r => r[0] == 3)),
            ("rename refuses names from .NET, such as Math", renamedMath.Error is not null),
            ("rename refuses a name that's already used", renamedClash.Error is not null)
        ];
        foreach (var scratch in new[] { logRoot, fakeHome })
            try { Directory.Delete(scratch, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        return results;
    }

    /// <summary>The interface texts without a Hebrew translation: each t('…') in the scripts, and each text, title, placeholder
    /// and aria-label of index.html (i18n.js translates those when the page loads). Texts built at run time aren't seen here.</summary>
    static List<string> HebrewMissing(string web)
    {
        var he = File.ReadAllText(Path.Combine(web, "he.js"));
        int start = he.IndexOf("\nconst HE = ") + "\nconst HE = ".Length, end = he.IndexOf("\n};", start) + 2;
        var known = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(he[start..end])!;
        var keys = new HashSet<string>();
        static string Unescape(string s) => System.Text.RegularExpressions.Regex.Replace(s, @"\\(.)", "$1");
        foreach (var file in Directory.GetFiles(web, "*.js").Where(f => Path.GetFileName(f) != "he.js"))
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(file),
                @"\bt\(\s*(?:'((?:[^'\\\n]|\\.)*)'|""((?:[^""\\\n]|\\.)*)"")"))
                keys.Add(Unescape(m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value));
        var html = System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(Path.Combine(web, "index.html")), @"<script[\s\S]*?</script>|<style[\s\S]*?</style>", "");
        static bool Words(string s) => System.Text.RegularExpressions.Regex.IsMatch(s, "[A-Za-z]{2}");
        foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(html, ">([^<]+)<"))
            if (System.Net.WebUtility.HtmlDecode(System.Text.RegularExpressions.Regex.Replace(m.Groups[1].Value, @"\s+", " ").Trim()) is var text && Words(text)) keys.Add(text);
        foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(html, "(?:title|placeholder|aria-label)=\"([^\"]+)\""))
            if (Words(m.Groups[1].Value)) keys.Add(System.Net.WebUtility.HtmlDecode(m.Groups[1].Value));
        return keys.Where(k => !known.ContainsKey(k)).Order().ToList();
    }

    /// <summary>Where a guide's Hebrew copy (patterns.he.json and the others) differs from the English one in what must stay
    /// the same: its shape, and the code, names, lessons and ids that the page and the checks look things up by.</summary>
    static List<string> HebrewGuideDifferences(string web)
    {
        string[] same = ["lesson", "template", "templateJs", "code", "name", "group", "groups", "tasks", "questions", "year", "tree", "direction", "boxes", "arrow", "source", "url"];
        var differences = new List<string>();
        void Walk(System.Text.Json.Nodes.JsonNode? a, System.Text.Json.Nodes.JsonNode? b, string path, string key)
        {
            switch (a)
            {
                case System.Text.Json.Nodes.JsonArray list when b is System.Text.Json.Nodes.JsonArray other && list.Count == other.Count:
                    for (int i = 0; i < list.Count; i++) Walk(list[i], other[i], $"{path}[{i}]", key);
                    break;
                case System.Text.Json.Nodes.JsonObject obj when b is System.Text.Json.Nodes.JsonObject other && obj.Select(p => p.Key).SequenceEqual(other.Select(p => p.Key)):
                    foreach (var (name, value) in obj) Walk(value, other[name], $"{path}.{name}", name);
                    break;
                case System.Text.Json.Nodes.JsonValue when b is System.Text.Json.Nodes.JsonValue:
                    if ((same.Contains(key) || a.GetValueKind() != System.Text.Json.JsonValueKind.String) && a.ToJsonString() != b.ToJsonString()) differences.Add(path);
                    break;
                default:
                    differences.Add(path);
                    break;
            }
        }
        foreach (var name in new[] { "patterns", "design-patterns", "architectures", "ai-path" })
        {
            var hePath = Path.Combine(web, name + ".he.json");
            if (!File.Exists(hePath)) { differences.Add(name + ".he.json is missing"); continue; }
            var en = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(web, name + ".json")));
            var he = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(hePath));
            Walk(en, he, name, "");
            if (differences.Count > 0) continue;
            // The problems a lesson's table links to, and the patterns the overview links to, are found by their English names.
            if (name == "patterns")
                differences.AddRange(en!["patterns"]!.AsArray().SelectMany((p, i) => p!["variations"]!.AsArray().Select((v, j) => (i, j, v)))
                    .Where(x => x.v![2]!.GetValue<string>() != he!["patterns"]![x.i]!["variations"]![x.j]![2]!.GetValue<string>()).Select(x => $"{name}: problem {x.v![2]}"));
            if (name is "design-patterns" or "architectures")
                differences.AddRange(en!["overview"]!["sections"]![0]!["table"]!["rows"]!.AsArray().Select((r, i) => (i, r))
                    .Where(x => x.r![0]!.GetValue<string>() != he!["overview"]!["sections"]![0]!["table"]!["rows"]![x.i]![0]!.GetValue<string>()).Select(x => $"{name}: overview row {x.i}"));
        }
        return differences;
    }
}