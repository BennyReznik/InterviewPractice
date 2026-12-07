using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace Practice;

public record ChatTurn(string From, string Text);
public record ChatRequest(string Agent, string Message, List<ChatTurn>? History, string Kind, int Id);
public record ChatAgent(string Id, string Name, bool Available);

/// <summary>
/// The chat window: sends your message to an AI agent's own command-line tool (Claude Code, Codex or Gemini),
/// which runs with your own account. The app has no AI of its own and needs no API key.
/// Your current work (problem, code, results, trace, answers) goes into the message, so the agent needs no
/// tools: it runs in an empty folder, with its tools turned off where the command allows it.
/// </summary>
public static class Chat
{
    public const int MaxMessage = 4_000;
    const int MaxHistory = 12;
    static readonly TimeSpan Limit = TimeSpan.FromMinutes(3);

    static readonly (string Id, string Name, string Command)[] Known =
    [
        ("claude-code", "Claude Code", "claude"),
        ("codex", "Codex CLI", "codex"),
        ("gemini", "Gemini CLI", "gemini"),
    ];

    public static List<ChatAgent> Agents(bool local) =>
        Known.Select(k => new ChatAgent(k.Id, k.Name, local && AgentSetup.FindOnPath(k.Command) is not null)).ToList();

    const string Instructions = """
        You are an interview tutor inside InterviewPractice, an app for practising coding interviews in C#
        (LeetCode-style problems) and written questions about AI and system design.
        The user's current work is below, followed by your conversation so far and their new message.
        - Answer their new message. Be short and concrete, as a tutor in a chat window would be.
        - Give hints and questions before answers. Show a full solution only when they ask for it.
        - When they ask you to check their solution, find the real problems: wrong results, missed edge cases,
          wrong complexity, trace rows that don't match the code. Say which input breaks it.
        - Plain text. Short code snippets are fine. No tools are available; everything you need is below.
        """;

    /// <summary>The whole prompt: instructions, the open problem or question with the user's work, the chat so far, and the message.</summary>
    public static string Prompt(WorkStore store, ILogger<TutorTools> log, ChatRequest r)
    {
        var context = r.Kind == "coding"
            ? TutorTools.GetCodingProblem(store, log, r.Id) + LatestRun(store, r.Id)
            : TutorTools.GetWrittenAnswer(store, log, r.Kind, r.Id);
        var text = new StringBuilder(Instructions).Append("\n\n## The user's current work\n").Append(context).Append("\n\n");
        var history = (r.History ?? []).TakeLast(MaxHistory).ToList();
        if (history.Count > 0)
        {
            text.Append("## Conversation so far\n");
            foreach (var turn in history) text.Append(turn.From == "you" ? "User: " : "Tutor: ").Append(turn.Text).Append("\n\n");
        }
        return text.Append("## The user's new message\n").Append(r.Message).ToString();
    }

    // The newest run (not only submissions), when it's for this problem.
    static string LatestRun(WorkStore store, int id)
    {
        if (store.Latest() is not { } latest) return "";
        try
        {
            using var doc = JsonDocument.Parse(latest);
            var root = doc.RootElement;
            if (!root.TryGetProperty("problemId", out var pid) || pid.GetInt32() != id) return "";
            var tests = root.TryGetProperty("tests", out var t) ? t.ToString() : "[]";
            return $"\n\nTheir newest run ({(root.TryGetProperty("submit", out var s) && s.GetBoolean() ? "submit" : "run")}, " +
                $"status {root.GetProperty("status")}): tests {tests}";
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException) { return ""; }
    }

    /// <summary>Runs the agent's command with the prompt on standard input and returns its answer.</summary>
    /// <param name="launcher">For checks only: a program and its first arguments to run instead of the agent's command.</param>
    public static async Task<(bool Ok, string Text)> AskAsync(string agentId, string prompt, CancellationToken token, string[]? launcher = null)
    {
        var known = Known.FirstOrDefault(k => k.Id == agentId);
        if (known.Id is null) return (false, "That agent can't be used in the chat. Choose Claude Code, Codex CLI or Gemini CLI.");
        if ((launcher?[0] ?? AgentSetup.FindOnPath(known.Command)) is not { } program)
            return (false, $"The {known.Command} command wasn't found. Install {known.Name} and sign in to it, then try again.");

        // An empty folder of its own, so the agent sees no files and no project settings.
        var folder = Directory.CreateTempSubdirectory("interview-chat-");
        var answerFile = Path.Combine(folder.FullName, "answer.txt");
        string[] args = agentId switch
        {
            // No built-in tools, and no MCP servers from your settings.
            "claude-code" => ["-p", "--output-format", "text", "--tools", "", "--strict-mcp-config"],
            // Read-only sandbox; the final message is written to a file, progress goes to stderr.
            "codex" => ["exec", "--skip-git-repo-check", "--sandbox", "read-only", "--output-last-message", answerFile, "-"],
            // Without an approval mode, nothing that needs approval runs.
            _ => ["-p", "Answer the user's new message above, as their tutor.", "--output-format", "text"],
        };
        try
        {
            var (code, output, error) = await RunAsync(program, [.. launcher?[1..] ?? [], .. args], prompt, folder.FullName, token);
            if (code == -1) return (false, $"{known.Name} took longer than {Limit.TotalMinutes:0} minutes and was stopped.");
            var answer = agentId == "codex" && File.Exists(answerFile) ? await File.ReadAllTextAsync(answerFile, token) : output;
            if (code != 0 || string.IsNullOrWhiteSpace(answer))
                return (false, $"{known.Name} didn't answer (exit code {code}). Check that it's installed and you're signed in.\n{Tail(error)}");
            return (true, answer.Replace("\r\n", "\n").Trim());
        }
        catch (System.ComponentModel.Win32Exception e)
        {
            return (false, $"{known.Name} couldn't be started: {e.Message}");
        }
        finally
        {
            try { folder.Delete(recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    static string Tail(string text) => text.Length > 600 ? "…" + text[^600..] : text.Trim();

    static async Task<(int Code, string Output, string Error)> RunAsync(string program, string[] args, string input, string folder, CancellationToken token)
    {
        // .cmd and .bat files (how npm installs commands on Windows) run through cmd.exe. The prompt goes on
        // standard input, never on the command line, so nothing in it is read by cmd.exe.
        var viaCmd = OperatingSystem.IsWindows() &&
            (program.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase) || program.EndsWith(".bat", StringComparison.OrdinalIgnoreCase));
        var info = new ProcessStartInfo(viaCmd ? "cmd.exe" : program)
        {
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false,
            WorkingDirectory = folder, StandardInputEncoding = new UTF8Encoding(false),
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
        };
        if (viaCmd) { info.ArgumentList.Add("/c"); info.ArgumentList.Add(program); }
        foreach (var a in args) info.ArgumentList.Add(a);
        using var process = Process.Start(info)!;
        var output = process.StandardOutput.ReadToEndAsync(token);
        var error = process.StandardError.ReadToEndAsync(token);
        await process.StandardInput.WriteAsync(input);
        process.StandardInput.Close();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(Limit);
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            token.ThrowIfCancellationRequested(); // the page was closed: nobody is waiting
            return (-1, "", "");
        }
        return (process.ExitCode, await output, await error);
    }
}
