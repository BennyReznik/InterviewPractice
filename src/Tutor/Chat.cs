using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace Practice;

public record ChatTurn(string From, string Text);
/// <summary>A message from the chat window. Lang: the app's language, "en" or "he" (Hebrew); the tutor answers in it.</summary>
public record ChatRequest(string Agent, string Message, List<ChatTurn>? History, string Kind, int Id, string? Lang = null);
/// <param name="Setup">How to install it and sign in, shown when it isn't installed. `code` marks commands.</param>
public record ChatAgent(string Id, string Name, bool Available, string[] Setup);

/// <summary>
/// What the chat window receives while the agent answers, sent to the page as server-sent events.
/// Type "text": more of the reply. "tool": the agent is using a tool (Text is what it's doing). "done": the reply
/// is complete. "error": it failed (Text says why).
/// </summary>
public record ChatEvent(string Type, string? Text = null);

/// <summary>
/// The chat window: sends your message to an AI agent's own command-line tool (Claude Code, Codex or Gemini),
/// which runs with your own account. The app has no AI of its own and needs no API key.
/// Your current work (problem, code, results, trace, answers) goes into the message. Claude Code streams its
/// reply and can also read through this app's tutor tools (not save_feedback: its review stays in the chat), and no
/// other tools. Codex and Gemini answer in one piece, without tools. Each runs in an empty folder.
/// </summary>
public static class Chat
{
    public const int MaxMessage = 4_000;
    const int MaxHistory = 12;
    static readonly TimeSpan Limit = TimeSpan.FromMinutes(5);

    static readonly (string Id, string Name, string Command, string[] Setup)[] Known =
    [
        ("claude-code", "Claude Code", "claude",
        [
            "Install Claude Code: see claude.com/claude-code, or with Node.js run `npm install -g @anthropic-ai/claude-code`.",
            "Open a terminal, run `claude` and sign in with your Claude account.",
        ]),
        ("codex", "Codex CLI", "codex",
        [
            "Install Codex CLI: with Node.js run `npm install -g @openai/codex`.",
            "Open a terminal, run `codex` and sign in with your ChatGPT account.",
        ]),
        ("gemini", "Gemini CLI", "gemini",
        [
            "Install Gemini CLI: with Node.js run `npm install -g @google/gemini-cli`.",
            "Open a terminal, run `gemini` and sign in with your Google account.",
        ]),
    ];

    public static List<ChatAgent> Agents(bool local) =>
        Known.Select(k => new ChatAgent(k.Id, k.Name, local && AgentSetup.FindOnPath(k.Command) is not null, k.Setup)).ToList();

    public static string? NameOf(string agentId) => Known.FirstOrDefault(k => k.Id == agentId).Name;

    const string Instructions = """
        You are an interview tutor inside InterviewPractice, an app for practicing coding interviews in C#
        or JavaScript (LeetCode-style problems; "language" says which) and written questions about AI and system design.
        The user's current work is below, followed by your conversation so far and their new message.
        - Answer their new message. Be short and concrete, as a tutor in a chat window would be.
        - Give hints and questions before answers. Show a full solution only when they ask for it.
        - When they ask you to check their solution, find the real problems: wrong results, missed edge cases,
          wrong complexity, trace rows that don't match the code. Say which input breaks it.
          When projectFiles isn't null, it's a real-world task without a trace table or complexities: review it like a
          colleague's pull request instead, against the rules in its description.
        - Simple Markdown is fine: short paragraphs, lists, **bold** and `code`, and short code blocks.
        """;

    const string WithTools = """
        - You have the interview-practice tools and no others. Everything about the open item is below, so you
          rarely need them. Your review goes in your reply: the chat is where they read it.
        """;

    const string WithoutTools = "- No tools are available; everything you need is below.";

    /// <summary>With the app in Hebrew: the problems stay in English, but the tutor answers in Hebrew.</summary>
    const string InHebrew = """
        - The app is in Hebrew: answer in Hebrew, even though the problem is in English. Keep code, identifiers and
          technical terms that Israeli developers say in English (such as two pointers, sliding window, edge case,
          O(n)) in English.
        """;

    /// <summary>The line about the language to answer in: only for Hebrew; otherwise nothing, and the tutor answers in English.</summary>
    public static string LanguageNote(string? lang) => lang == "he" ? "\n" + InHebrew.TrimEnd() : "";

    /// <summary>The whole prompt: instructions, the open problem or question with the user's work, the chat so far, and the message.</summary>
    public static string Prompt(WorkStore store, ChatRequest r, bool tools = false)
    {
        var text = new StringBuilder(Instructions).Append('\n').Append(tools ? WithTools : WithoutTools)
            .Append(LanguageNote(r.Lang))
            .Append("\n\n## The user's current work\n").Append(WorkSummary.ForChat(store, r.Kind, r.Id)).Append("\n\n");
        var history = (r.History ?? []).TakeLast(MaxHistory).ToList();
        if (history.Count > 0)
        {
            text.Append("## Conversation so far\n");
            foreach (var turn in history) text.Append(turn.From == "you" ? "User: " : "Tutor: ").Append(turn.Text).Append("\n\n");
        }
        return text.Append("## The user's new message\n").Append(r.Message).ToString();
    }

    /// <summary>Whether the agent streams its reply and can use the tutor tools (only Claude Code so far).</summary>
    public static bool UsesTools(string agentId) => agentId == "claude-code";

    /// <summary>Runs the agent and returns its whole answer. For the checks.</summary>
    public static async Task<(bool Ok, string Text)> AskAsync(string agentId, string prompt, CancellationToken token, string[]? launcher = null, string? mcpUrl = null)
    {
        var reply = new StringBuilder();
        string? error = null;
        await StreamAsync(agentId, prompt, mcpUrl, e =>
        {
            if (e.Type == "text") reply.Append(e.Text);
            else if (e.Type == "error") error = e.Text;
            return Task.CompletedTask;
        }, token, launcher);
        return error is null ? (true, reply.ToString()) : (false, error);
    }

    /// <summary>
    /// Runs the agent's command with the prompt on standard input and passes on its reply as it comes.
    /// Ends with a "done" or an "error" event. mcpUrl: this app's MCP address, for Claude Code's tools.
    /// </summary>
    /// <param name="launcher">For checks only: a program and its first arguments to run instead of the agent's command.</param>
    public static async Task StreamAsync(string agentId, string prompt, string? mcpUrl, Func<ChatEvent, Task> emit, CancellationToken token, string[]? launcher = null)
    {
        var known = Known.FirstOrDefault(k => k.Id == agentId);
        if (known.Id is null) { await emit(new("error", "That agent can't be used in the chat. Choose Claude Code, Codex CLI or Gemini CLI.")); return; }
        if ((launcher?[0] ?? AgentSetup.FindOnPath(known.Command)) is not { } program)
        {
            await emit(new("error", $"The {known.Command} command wasn't found. Install {known.Name} and sign in to it, then try again."));
            return;
        }

        // An empty folder of its own, so the agent sees no files and no project settings.
        var folder = Directory.CreateTempSubdirectory("interview-chat-");
        var answerFile = Path.Combine(folder.FullName, "answer.txt");
        try
        {
            string[] args;
            if (UsesTools(agentId))
            {
                // No built-in tools, and of the MCP servers only this app's, which it may use without asking.
                args = ["-p", "--output-format", "stream-json", "--verbose", "--include-partial-messages", "--tools", "", "--strict-mcp-config"];
                if (mcpUrl is not null)
                {
                    var config = Path.Combine(folder.FullName, "mcp.json");
                    await File.WriteAllTextAsync(config, JsonSerializer.Serialize(new
                    {
                        mcpServers = new Dictionary<string, object> { ["interview-practice"] = new { type = "http", url = mcpUrl } }
                    }), token);
                    // Not save_feedback: the review is already in the chat, so it would show twice.
                    args = [.. args, "--mcp-config", config, "--allowedTools", "mcp__interview-practice",
                        "--disallowedTools", "mcp__interview-practice__save_feedback"];
                }
            }
            else args = agentId switch
            {
                // Read-only sandbox; the final message is written to a file, progress goes to stderr.
                "codex" => ["exec", "--skip-git-repo-check", "--sandbox", "read-only", "--output-last-message", answerFile, "-"],
                // Without an approval mode, nothing that needs approval runs.
                _ => ["-p", "Answer the user's new message above, as their tutor.", "--output-format", "text"],
            };

            var reader = new ClaudeStream();
            var output = new StringBuilder();
            var (code, error) = await RunAsync(program, [.. launcher?[1..] ?? [], .. args], prompt, folder.FullName, async line =>
            {
                if (!UsesTools(agentId)) { output.Append(line).Append('\n'); return; }
                foreach (var e in reader.Read(line)) await emit(e);
            }, token);

            if (code == -1) { await emit(new("error", $"{known.Name} took longer than {Limit.TotalMinutes:0} minutes and was stopped.")); return; }
            if (UsesTools(agentId))
            {
                if (reader.Finished) return; // its own done or error was passed on
                // Without stream-json (an older Claude Code, or a stand-in): plain text.
                if (code == 0 && reader.PlainText.Trim() is { Length: > 0 } plain) { await emit(new("text", plain)); await emit(new("done")); return; }
                await emit(new("error", NotSignedIn(error) ? SignIn(known) : $"{known.Name} didn't answer (exit code {code}). Check that it's installed and you're signed in.\n{Tail(error)}"));
                return;
            }

            var answer = agentId == "codex" && File.Exists(answerFile) ? await File.ReadAllTextAsync(answerFile, token) : output.ToString();
            if (code != 0 || string.IsNullOrWhiteSpace(answer))
            {
                await emit(new("error", NotSignedIn(error) ? SignIn(known) : $"{known.Name} didn't answer (exit code {code}). Check that it's installed and you're signed in.\n{Tail(error)}"));
                return;
            }
            await emit(new("text", answer.Replace("\r\n", "\n").Trim()));
            await emit(new("done"));
        }
        catch (System.ComponentModel.Win32Exception e)
        {
            await emit(new("error", $"{known.Name} couldn't be started: {e.Message}"));
        }
        finally
        {
            try { folder.Delete(recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    internal static bool NotSignedIn(string text) =>
        new[] { "Not logged in", "/login", "Authentication required", "not authenticated", "Invalid API key", "Please log in", "sign in" }
            .Any(s => text.Contains(s, StringComparison.OrdinalIgnoreCase));

    static string SignIn((string Id, string Name, string Command, string[] Setup) agent) =>
        $"{agent.Name} isn't signed in on this computer. Open a terminal, run {agent.Command} and sign in, then send your message again.";

    static string Tail(string text) => text.Length > 600 ? "…" + text[^600..] : text.Trim();

    /// <summary>Runs the program and hands each line of its output to onLine. Code -1: it took too long and was stopped.</summary>
    internal static async Task<(int Code, string Error)> RunAsync(string program, string[] args, string input, string folder, Func<string, Task> onLine, CancellationToken token)
    {
        // .cmd and .bat files (how npm installs commands on Windows) run through cmd.exe. The prompt goes on
        // standard input, never on the command line, so nothing in it is read by cmd.exe.
        var viaCmd = OperatingSystem.IsWindows() &&
            (program.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase) || program.EndsWith(".bat", StringComparison.OrdinalIgnoreCase));
        var info = new ProcessStartInfo(viaCmd ? "cmd.exe" : program)
        {
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false,
            WorkingDirectory = folder, StandardInputEncoding = new UTF8Encoding(false),
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8, CreateNoWindow = true,
        };
        if (viaCmd) { info.ArgumentList.Add("/c"); info.ArgumentList.Add(program); }
        foreach (var a in args) info.ArgumentList.Add(a);
        using var process = Process.Start(info)!;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(Limit);
        var error = process.StandardError.ReadToEndAsync(timeout.Token);
        try
        {
            var write = Task.Run(async () =>
            {
                try { await process.StandardInput.WriteAsync(input); process.StandardInput.Close(); }
                catch (IOException) { } // it stopped reading, for example because it failed to start
            });
            while (await process.StandardOutput.ReadLineAsync(timeout.Token) is { } line) await onLine(line);
            await write;
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
            token.ThrowIfCancellationRequested(); // the page stopped it or was closed: nobody is waiting
            return (-1, "");
        }
        return (process.ExitCode, await error);
    }
}

/// <summary>Reads `claude -p --output-format stream-json --include-partial-messages`, line by line.</summary>
public class ClaudeStream
{
    bool wroteText, textBlockOpen;
    readonly StringBuilder plain = new();

    /// <summary>True once Claude Code reported the end of its reply (done or error).</summary>
    public bool Finished { get; private set; }

    /// <summary>Lines that weren't its JSON, for a Claude Code that printed plain text.</summary>
    public string PlainText => plain.ToString();

    public IEnumerable<ChatEvent> Read(string line)
    {
        JsonElement root;
        try { root = JsonDocument.Parse(line).RootElement; }
        catch (JsonException) { plain.Append(line).Append('\n'); yield break; }
        if (root.ValueKind != JsonValueKind.Object) yield break;

        switch (Str(root, "type"))
        {
            case "stream_event" when root.TryGetProperty("event", out var ev):
                var kind = Str(ev, "type");
                if (kind == "content_block_start" && ev.TryGetProperty("content_block", out var block))
                {
                    if (Str(block, "type") == "text") textBlockOpen = true;
                    else if (Str(block, "type") is "tool_use" or "server_tool_use" && Str(block, "name") is { } tool)
                        yield return new("tool", Describe(tool));
                }
                else if (kind == "content_block_delta" && ev.TryGetProperty("delta", out var delta)
                    && Str(delta, "type") == "text_delta" && Str(delta, "text") is { Length: > 0 } text)
                {
                    // A new paragraph after a tool call, so two parts of the reply don't run together.
                    if (textBlockOpen && wroteText) text = "\n\n" + text.TrimStart();
                    textBlockOpen = false;
                    wroteText = true;
                    yield return new("text", text);
                }
                break;

            case "result":
                Finished = true;
                var result = Str(root, "result") ?? "";
                if (root.TryGetProperty("is_error", out var isError) && isError.ValueKind == JsonValueKind.True)
                    yield return new("error", Chat.NotSignedIn(result)
                        ? "Claude Code isn't signed in on this computer. Open a terminal, run claude and sign in, then send your message again."
                        : result.Length > 0 ? result : "Claude Code stopped with an error.");
                else
                {
                    if (!wroteText && result.Length > 0) yield return new("text", result);
                    yield return new("done");
                }
                break;
        }
    }

    /// <summary>What the agent is doing, shown in the chat while it works.</summary>
    public static string Describe(string tool) => tool.Replace("mcp__interview-practice__", "") switch
    {
        "get_latest" => "Reading your latest run",
        "get_coding_problem" => "Reading the problem and your work",
        "get_written_answer" => "Reading your answer",
        "list_items" => "Looking at the problems",
        "get_review_guide" => "Reading the review guide",
        "save_feedback" => "Saving the review next to your work",
        "save_check" => "Saving whether the trace and answers are right",
        _ => "Working"
    };

    static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
