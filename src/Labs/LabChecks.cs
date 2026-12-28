using System.Text.Json;
using System.Text.Json.Nodes;

namespace Practice;

/// <summary>Checks the labs without a real model: scripted answers, and a stand-in for the claude command. Part of verify.</summary>
public static class LabChecks
{
    public static async Task<List<(string, bool)>> RunAsync(string dir)
    {
        var labs = Labs.Load();
        var checks = new List<(string, bool)>();
        async Task Check(string name, Func<Task<bool>> test)
        {
            try { checks.Add((name, await test())); }
            catch (Exception e) { checks.Add(($"{name} ({e.GetType().Name}: {e.Message})", false)); }
        }

        var stages = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "wwwroot", "ai-path.json")))!["stages"]!.AsArray();
        var listed = stages.SelectMany(s => (s!["labs"]?.AsArray() ?? []).Select(id => (Id: id!.GetValue<int>(), Lesson: s["lesson"]!.GetValue<string>()))).ToList();
        await Check("labs: each is in its stage of the AI engineer path, with examples, hidden ones, hints and a pass mark", () => Task.FromResult(
            labs.Count > 0 && listed.Count == labs.Count && listed.All(l => labs.TryGetValue(l.Id, out var lab) && lab.Lesson == l.Lesson)
            && labs.Values.All(l => l.Cases.Count(c => !c.Hidden) >= 8 && l.Cases.Count(c => c.Hidden) >= 4 && l.Hints.Count > 0 && l.MaxCalls > 0
                && l.PassMark > l.Cases.Count / 2 && l.PassMark <= l.Cases.Count && l.Cases.Select(c => c.Id).Distinct().Count() == l.Cases.Count
                && l.Project!.Keep.All(k => l.Starter.Contains(k) && l.Project.Tests.Contains(k)))));
        await Check("labs: every starter compiles, and no lab has the id of a problem", () => Task.FromResult(
            labs.Values.All(l => LanguageService.Check(l.Starter, l.Project).Count == 0) && !labs.Keys.Intersect(Problems.Load().Keys).Any()));

        var sorter = labs[9291];
        var reference = File.ReadAllText(Path.Combine(dir, "labs", "9291.reference.cs")).ReplaceLineEndings("\n");
        async Task<(LabTotals? Totals, List<LabEvent> Events, int Calls)> Run(Lab lab, string code, bool submit, Func<List<LabMessage>, LabReply> answer)
        {
            var events = new List<LabEvent>();
            int calls = 0;
            var totals = await LabRunner.RunAsync(lab, code, submit, (m, _) => { Interlocked.Increment(ref calls); return Task.FromResult(answer(m)); },
                e => { events.Add(e); return Task.CompletedTask; }, default);
            return (totals, events, calls);
        }
        LabReply Right(List<LabMessage> m) => new("```json\n" + sorter.Cases.First(c => m.Any(x => x.Text == c.Text)).Expected.ToJsonString() + "\n```", 10, 5, 0.001);
        LabReply Fixed(string text) => new(text);
        var one = sorter with { Cases = [sorter.Cases[0]], PassMark = 1 };
        string Body(string body) => sorter.Starter.Split("        var reply")[0] + body + "\n    }\n}\n";
        static LabCaseResult Only((LabTotals?, List<LabEvent> Events, int) run) => run.Events.Single(e => e.Type == "case").Case!;

        await Check("labs: with right answers the reference solution gets every example right, and the calls, tokens and cost add up", async () =>
        {
            var (totals, events, calls) = await Run(sorter, reference, true, Right);
            return totals is { Reached: true, Submit: true } && totals.Passed == sorter.Cases.Count && totals.Calls == calls && calls == sorter.Cases.Count
                && totals.InputTokens == 10 * calls && totals.OutputTokens == 5 * calls && Math.Abs(totals.Cost - 0.001 * calls) < 1e-9
                && events.Count == sorter.Cases.Count + 1 && events[^1].Type == "done"
                && events.Where(e => e.Case?.Hidden == true).All(e => e.Case is { Text: null, Expected: null, Actual: null, Replies: null, Error: null, About.Length: > 0 });
        });
        await Check("labs: Run leaves the hidden examples out and never reaches the pass mark; a wrong answer isn't right", async () =>
        {
            var (totals, _, _) = await Run(sorter, reference, false, _ => Fixed("""{"category":"Other","urgent":false}"""));
            var visible = sorter.Cases.Where(c => !c.Hidden).ToList();
            return totals is { Reached: false } && totals.Total == visible.Count
                && totals.Passed == visible.Count(c => c.Expected["category"]!.GetValue<string>() == "Other" && !c.Expected["urgent"]!.GetValue<bool>());
        });
        await Check("labs: a second call sends the whole conversation, and one call too many is an error in the code", async () =>
        {
            var seen = new List<int>();
            var again = Only(await Run(one, reference, false, m => { seen.Add(m.Count); return m.Count == 2 ? Fixed("Billing, I think") : Right(m); }));
            var many = await Run(one, Body("        for (int i = 0; i < 3; i++) _model.Complete([new(Role.User, customerText)]);\n        return null;"), false, Right);
            return again.Passed && again.Calls == 2 && seen.SequenceEqual([2, 4]) && many.Calls == 2 && Only(many).Error!.Contains("at most 2 times");
        });
        await Check("labs: code that throws, crashes or never ends fails its example, not the run", async () =>
        {
            var runs = await Task.WhenAll(
                Run(one, sorter.Starter, false, _ => Fixed("It is about money.")),
                Run(one, Body("        Environment.Exit(3);\n        return null;"), false, Right),
                Run(one, Body("        while (true) { }"), false, Right));
            return runs.All(r => r.Totals is { Passed: 0, Total: 1 }) && Only(runs[0]).Error!.StartsWith("ArgumentException") && Only(runs[0]).Replies!.Single() == "It is about money."
                && Only(runs[1]).Error!.Contains("crashed") && Only(runs[2]).Error!.Contains("may never end");
        });
        await Check("labs: code that doesn't compile calls no model, and a model that can't answer ends the run without a score", async () =>
        {
            var broken = await Run(sorter, sorter.Starter.Replace("return new", "return nw"), true, Right);
            var down = await Run(sorter, reference, true, _ => throw new LabModelException("Claude Code isn't signed in"));
            return broken is { Totals: null, Calls: 0 } && broken.Events is [{ Type: "compile", Diagnostics.Count: > 0 }]
                && down.Totals is null && down.Events[^1] is { Type: "error" } last && last.Text!.Contains("isn't signed in");
        });
        await Check("labs: Claude Code gets the prompt in a file, the message on standard input, and no tools or settings", async () =>
        {
            var bin = Directory.CreateTempSubdirectory("lab-bin-").FullName;
            try
            {
                // Prints its arguments, the instructions file and its input as the reply. Only shell built-ins, as in Verify's stand-in.
                var script = Path.Combine(bin, "claude");
                File.WriteAllText(script, """
                    #!/bin/sh
                    args="$*"
                    while [ $# -gt 0 ]; do [ "$1" = --system-prompt-file ] && file=$2; shift; done
                    IFS= read -r system < "$file" || true
                    IFS= read -r input || true
                    printf '{"type":"result","is_error":false,"result":"%s|%s|%s","total_cost_usd":0.5,"usage":{"input_tokens":2,"cache_creation_input_tokens":30,"cache_read_input_tokens":4,"output_tokens":7}}\n' "$args" "$system" "$input"
                    """.ReplaceLineEndings("\n"));
                var reply = await new ClaudeLabModel("haiku", ["/bin/sh", script]).AskAsync([new("System", "Sort it & answer"), new("User", "Where is it?")], default);
                return reply.Text.EndsWith("|Sort it & answer|Where is it?") && reply.Text.Contains("--model haiku") && reply.Text.Contains("--tools  --strict-mcp-config --setting-sources  --no-session-persistence")
                    && reply is { InputTokens: 36, OutputTokens: 7, Cost: 0.5 };
            }
            finally { Directory.Delete(bin, recursive: true); }
        });
        await Check("labs: says when Claude Code isn't signed in or fails, and writes a longer conversation out", () =>
        {
            static string Why(string output, int code, string error)
            {
                try { ClaudeLabModel.Read(output, code, error); return ""; }
                catch (LabModelException e) { return e.Message; }
            }
            return Task.FromResult(Why("""{"type":"result","is_error":true,"result":"Not logged in · Please run /login"}""", 1, "").Contains("run claude and sign in")
                && Why("""{"type":"result","is_error":true,"result":"Usage limit reached"}""", 1, "").Contains("Usage limit reached") && Why("", 3, "").Contains("exit code 3")
                && ClaudeLabModel.Prompt([new("System", "S"), new("User", "One")]) == "One"
                && ClaudeLabModel.Prompt([new("User", "One"), new("Assistant", "Two"), new("User", "Three")]) is var talk && talk.Contains("Assistant: Two") && talk.EndsWith("Three"));
        });
        return checks;
    }
}
