using System.Text;
using System.Text.Json;

namespace Practice;

public record LabMessage(string Role, string Text);

/// <summary>A model's answer. Tokens and cost as Claude Code reports them: the tokens include its own short instructions, and
/// the cost is the API's list price, which a Claude plan doesn't charge.</summary>
public record LabReply(string Text, long InputTokens = 0, long OutputTokens = 0, double Cost = 0);

/// <summary>The model couldn't answer at all, for example because nobody is signed in: the run stops, and no example is counted as wrong.</summary>
public class LabModelException(string message) : Exception(message);

/// <summary>
/// The real model behind a lab: the claude command on this computer, with your own account and no API key. It gets your
/// messages and nothing else: no tools, no settings or files of yours, in an empty folder. Nothing of the session is kept.
/// </summary>
/// <param name="launcher">For checks only: a program and its first arguments to run instead of claude.</param>
public class ClaudeLabModel(string model, string[]? launcher = null)
{
    /// <summary>Claude Code's names for the newest model of each size, the cheapest first.</summary>
    public static readonly string[] Models = ["haiku", "sonnet", "opus"];
    static readonly TimeSpan Limit = TimeSpan.FromSeconds(120);

    public static bool Installed => AgentSetup.FindOnPath("claude") is not null;

    public async Task<LabReply> AskAsync(List<LabMessage> messages, CancellationToken token)
    {
        if ((launcher?[0] ?? AgentSetup.FindOnPath("claude")) is not { } program)
            throw new LabModelException("The claude command wasn't found. Install Claude Code and sign in to it, then try again.");
        var folder = Directory.CreateTempSubdirectory("interview-lab-");
        try
        {
            // The instructions go through a file and the messages through standard input, never on the command line, so
            // nothing in them is read by cmd.exe.
            var system = Path.Combine(folder.FullName, "system.txt");
            await File.WriteAllTextAsync(system, SystemText(messages), new UTF8Encoding(false), token);
            string[] args = ["-p", "--output-format", "json", "--model", model, "--system-prompt-file", system,
                "--tools", "", "--strict-mcp-config", "--setting-sources", "", "--no-session-persistence"];
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
            limit.CancelAfter(Limit);
            var output = new StringBuilder();
            int code;
            string error;
            try
            {
                (code, error) = await Chat.RunAsync(program, [.. launcher?[1..] ?? [], .. args], Prompt(messages), folder.FullName,
                    line => { output.Append(line).Append('\n'); return Task.CompletedTask; }, limit.Token);
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested)
            {
                throw new LabModelException($"The model took longer than {Limit.TotalSeconds:0} seconds, so the run was stopped.");
            }
            return Read(output.ToString(), code, error);
        }
        catch (System.ComponentModel.Win32Exception e)
        {
            throw new LabModelException($"Claude Code couldn't be started: {e.Message}");
        }
        finally
        {
            try { folder.Delete(recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    public static string SystemText(List<LabMessage> messages) =>
        string.Join("\n\n", messages.Where(m => m.Role == "System").Select(m => m.Text));

    /// <summary>One message is sent as it is. Claude Code takes one text, so a longer conversation is written out in it.</summary>
    public static string Prompt(List<LabMessage> messages)
    {
        var talk = messages.Where(m => m.Role != "System").ToList();
        if (talk.Count == 1) return talk[0].Text;
        return "The conversation so far:\n\n" + string.Join("\n\n", talk.SkipLast(1).Select(m => $"{m.Role}: {m.Text}"))
            + "\n\nAnswer this new message:\n\n" + talk[^1].Text;
    }

    /// <summary>Reads what `claude -p --output-format json` printed: one JSON object with the reply, the tokens and the cost.</summary>
    public static LabReply Read(string output, int code, string error)
    {
        JsonElement root = default;
        foreach (var line in output.Split('\n').Reverse())
        {
            try { root = JsonDocument.Parse(line).RootElement; }
            catch (JsonException) { continue; }
            if (root.ValueKind == JsonValueKind.Object) break;
        }
        var found = root.ValueKind == JsonValueKind.Object;
        var text = found && root.TryGetProperty("result", out var r) && r.ValueKind == JsonValueKind.String ? r.GetString()! : null;
        var failed = code != 0 || text is null || (found && root.TryGetProperty("is_error", out var e) && e.ValueKind == JsonValueKind.True);
        if (failed)
        {
            var why = text ?? (error.Length > 0 ? error : output);
            if (Chat.NotSignedIn(why)) throw new LabModelException("Claude Code isn't signed in on this computer. Open a terminal, run claude and sign in, then run the lab again.");
            why = why.Trim();
            throw new LabModelException("Claude Code didn't answer: " + (why.Length > 400 ? why[..400] + "…" : why.Length > 0 ? why : $"exit code {code}"));
        }
        long Tokens(string name) => root.TryGetProperty("usage", out var u) && u.ValueKind == JsonValueKind.Object
            && u.TryGetProperty(name, out var n) && n.TryGetInt64(out var v) ? v : 0;
        var cost = root.TryGetProperty("total_cost_usd", out var c) && c.ValueKind == JsonValueKind.Number ? c.GetDouble() : 0;
        return new(text!, Tokens("input_tokens") + Tokens("cache_creation_input_tokens") + Tokens("cache_read_input_tokens"), Tokens("output_tokens"), cost);
    }
}
