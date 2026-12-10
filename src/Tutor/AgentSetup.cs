using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Practice;

/// <summary>What the app can do for one AI agent: set it up automatically, or show the steps.</summary>
public record AgentChoice(string Id, string Name, bool CanSetUp, bool Configured, string Does, string Steps, string? Note);

/// <summary>
/// Connects the user's AI agent to this app's MCP server, as an installer would: it writes the agent's own MCP
/// config file (keeping a backup) or runs the agent's setup command. Each format comes from the agent's
/// documentation; agents whose current format couldn't be confirmed get steps instead of an automatic setup.
/// Only the downloaded version can do this: in Docker, the app can't reach the user's home folder.
/// </summary>
/// <param name="testHome">For tests: a folder that stands in for the user's home (and %APPDATA% below it).</param>
public class AgentSetup(string mcpUrl, string? executable, bool local, string? testHome = null)
{
    public const string ServerName = "interview-practice";
    readonly string home = testHome ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    string AppData => testHome is null ? Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData) : Home("AppData", "Roaming");

    string Home(params string[] parts) => Path.Combine([home, .. parts]);

    // Config files, per the agents' documentation.
    string ClaudeDesktopFile =>
        OperatingSystem.IsWindows() ? Path.Combine(AppData, "Claude", "claude_desktop_config.json")
        : OperatingSystem.IsMacOS() ? Home("Library", "Application Support", "Claude", "claude_desktop_config.json")
        : Home(".config", "Claude", "claude_desktop_config.json");
    string CopilotFile => Path.Combine(
        testHome is null && Environment.GetEnvironmentVariable("COPILOT_HOME") is { Length: > 0 } copilotHome ? copilotHome : Home(".copilot"),
        "mcp-config.json");
    string GeminiFile => Home(".gemini", "settings.json");
    string CodexFile => Home(".codex", "config.toml");
    string DevinFile => OperatingSystem.IsWindows() ? Path.Combine(AppData, "devin", "mcp_config.json") : Home(".config", "devin", "mcp_config.json");
    string ClaudeCodeFile => Home(".claude.json");

    string Json(object value) => JsonSerializer.Serialize(value, new JsonSerializerOptions { WriteIndented = true });

    public List<AgentChoice> List()
    {
        string dockerNote = "Automatic setup needs the downloaded version of InterviewPractice; with Docker, follow the steps.";
        AgentChoice File(string id, string name, string file, object entry, string restart) => new(id, name, local, HasServer(file),
            $"Adds \"{ServerName}\" to {file} (other servers stay, and a backup of the file is kept). {restart}",
            $"Add this under \"mcpServers\" in {file}:\n{Json(new Dictionary<string, object> { [ServerName] = entry })}\n{restart}",
            local ? null : dockerNote);

        var claudeCode = $"claude mcp add --transport http --scope user {ServerName} {mcpUrl}";
        var list = new List<AgentChoice>
        {
            new("claude-code", "Claude Code", local, HasServer(ClaudeCodeFile),
                $"Runs: {claudeCode}",
                $"Run this in a terminal:\n{claudeCode}",
                local ? null : dockerNote),
            executable is null
                ? new("claude-desktop", "Claude Desktop", false, false, "",
                    "Claude Desktop starts MCP servers as programs, so it needs the downloaded version of InterviewPractice.", null)
                : File("claude-desktop", "Claude Desktop", ClaudeDesktopFile, new { command = executable, args = new[] { "mcp" } },
                    "Then quit and reopen Claude Desktop."),
            File("vscode", "VS Code (GitHub Copilot)", CopilotFile, new { type = "http", url = mcpUrl, tools = new[] { "*" } },
                "Then reload VS Code."),
            new("codex", "Codex CLI", local, HasCodexServer(),
                $"Adds [mcp_servers.{ServerName}] to {CodexFile} (a backup is kept). Then start a new Codex session.",
                $"Add this to {CodexFile}:\n[mcp_servers.{ServerName}]\nurl = \"{mcpUrl}\"\nThen start a new Codex session.",
                local ? null : dockerNote),
            File("gemini", "Gemini CLI", GeminiFile, new { httpUrl = mcpUrl }, "Then start a new Gemini session."),
            File("devin", "Devin Desktop (formerly Windsurf) and Devin CLI", DevinFile, new { url = mcpUrl, transport = "http" },
                "Then restart Devin."),
            new("cursor", "Cursor", false, false, "",
                $"In Cursor, open Settings, then MCP, and add a new MCP server with this address (Streamable HTTP):\n{mcpUrl}\n" +
                $"Name it \"{ServerName}\".",
                "Cursor's current setup format couldn't be confirmed from its documentation, so the app doesn't change Cursor's files."),
            new("windsurf", "Windsurf (older versions)", false, false, "",
                $"In Windsurf, open the MCP settings (Cascade, then the MCP icon), add a server, and use this address (Streamable HTTP):\n{mcpUrl}\n" +
                $"Name it \"{ServerName}\". Newer versions are called Devin Desktop: choose that instead.",
                "Windsurf's documentation now points to Devin Desktop, so the app doesn't change Windsurf's files."),
            new("other", "Another agent", false, false, "",
                $"Add an MCP server with this address (Streamable HTTP):\n{mcpUrl}" +
                (executable is null ? "" : $"\nOr, for agents that start a program (stdio):\n{executable} mcp"), null),
        };
        return list;
    }

    /// <summary>Sets up one agent. Returns what happened, for the user.</summary>
    public (bool Ok, string Message) SetUp(string id)
    {
        if (!local) return (false, "Automatic setup needs the downloaded version of InterviewPractice. Follow the steps instead.");
        try
        {
            return id switch
            {
                "claude-code" => RunClaudeCode(),
                "claude-desktop" when executable is not null =>
                    AddJson(ClaudeDesktopFile, new JsonObject { ["command"] = executable, ["args"] = new JsonArray("mcp") }, "Quit and reopen Claude Desktop to load it."),
                "vscode" => AddJson(CopilotFile, new JsonObject { ["type"] = "http", ["url"] = mcpUrl, ["tools"] = new JsonArray("*") }, "Reload VS Code to load it."),
                "gemini" => AddJson(GeminiFile, new JsonObject { ["httpUrl"] = mcpUrl }, "Start a new Gemini session to load it."),
                "devin" => AddJson(DevinFile, new JsonObject { ["url"] = mcpUrl, ["transport"] = "http" }, "Restart Devin to load it."),
                "codex" => AddCodex(),
                _ => (false, "This agent can't be set up automatically. Follow the steps instead.")
            };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return (false, $"Couldn't change the file: {e.Message}");
        }
    }

    // JSON config files: merge our server into "mcpServers", keeping everything else, after a backup.
    (bool, string) AddJson(string file, JsonObject entry, string next)
    {
        JsonObject root;
        if (File.Exists(file))
        {
            try
            {
                root = JsonNode.Parse(File.ReadAllText(file), documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }) as JsonObject
                    ?? throw new JsonException("not a JSON object");
            }
            catch (JsonException)
            {
                return (false, $"{file} isn't valid JSON, so it wasn't changed. Fix it, or follow the steps.");
            }
            Backup(file);
        }
        else root = [];
        if (root["mcpServers"] is not JsonObject servers) root["mcpServers"] = servers = [];
        servers[ServerName] = entry;
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        WorkStore.Write(file, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        return (true, $"Added \"{ServerName}\" to {file}. {next}");
    }

    // Codex uses TOML: replace our own table if it's there, otherwise add it at the end.
    (bool, string) AddCodex()
    {
        var text = File.Exists(CodexFile) ? File.ReadAllText(CodexFile) : "";
        if (text != "") Backup(CodexFile);
        text = string.Join("\n", WithoutOwnCodexTable(text.Replace("\r\n", "\n").Split('\n'))).TrimEnd();
        text += (text == "" ? "" : "\n\n") + $"[mcp_servers.{ServerName}]\nurl = \"{mcpUrl}\"\n";
        Directory.CreateDirectory(Path.GetDirectoryName(CodexFile)!);
        WorkStore.Write(CodexFile, text);
        return (true, $"Added [mcp_servers.{ServerName}] to {CodexFile}. Start a new Codex session to load it.");
    }

    // Drops our table: from its header line up to the next table header ("[...]" at the start of a line).
    static IEnumerable<string> WithoutOwnCodexTable(IEnumerable<string> lines)
    {
        var inOurs = false;
        foreach (var line in lines)
        {
            var trimmed = line.TrimStart();
            if (trimmed.StartsWith('[')) inOurs = trimmed.StartsWith($"[mcp_servers.{ServerName}]");
            if (!inOurs) yield return line;
        }
    }

    // Claude Code has its own command, which knows where its settings are.
    (bool, string) RunClaudeCode()
    {
        if (FindOnPath("claude") is not { } claude)
            return (false, $"The claude command wasn't found. Install Claude Code, or run this yourself:\nclaude mcp add --transport http --scope user {ServerName} {mcpUrl}");
        Run(claude, ["mcp", "remove", ServerName, "--scope", "user"]); // in case an older address is registered
        var (code, output) = Run(claude, ["mcp", "add", "--transport", "http", "--scope", "user", ServerName, mcpUrl]);
        return code == 0
            ? (true, $"Claude Code is set up. Start a new Claude Code session to load it.")
            : (false, $"claude mcp add failed: {output.Trim()}");
    }

    static (int Code, string Output) Run(string program, string[] args)
    {
        // .cmd and .bat files (how npm installs commands on Windows) run through cmd.exe.
        var viaCmd = OperatingSystem.IsWindows() &&
            (program.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase) || program.EndsWith(".bat", StringComparison.OrdinalIgnoreCase));
        var info = new ProcessStartInfo(viaCmd ? "cmd.exe" : program) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        if (viaCmd) { info.ArgumentList.Add("/c"); info.ArgumentList.Add(program); }
        foreach (var a in args) info.ArgumentList.Add(a);
        using var process = Process.Start(info)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(30_000)) { process.Kill(entireProcessTree: true); return (-1, "It took too long."); }
        return (process.ExitCode, output.Result + error.Result);
    }

    /// <summary>
    /// Finds a program on the PATH, or in the folders installers usually put it in: a program started from the
    /// desktop doesn't always get the PATH a terminal has, for example right after installing Claude Code.
    /// </summary>
    internal static string? FindOnPath(string name)
    {
        var extensions = OperatingSystem.IsWindows() ? new[] { ".exe", ".cmd", ".bat" } : [""];
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var usual = OperatingSystem.IsWindows()
            ? new[] { Path.Combine(home, ".local", "bin"), Path.Combine(home, ".claude", "local"), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "npm") }
            : [Path.Combine(home, ".local", "bin"), Path.Combine(home, ".claude", "local"), "/usr/local/bin", "/opt/homebrew/bin"];
        var dirs = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(d => d.Trim('"')).Concat(home == "" ? [] : usual);
        foreach (var dir in dirs)
            foreach (var ext in extensions)
                if (File.Exists(Path.Combine(dir, name + ext))) return Path.Combine(dir, name + ext);
        return null;
    }

    static void Backup(string file) => File.Copy(file, $"{file}.bak-{DateTime.Now:yyyyMMdd-HHmmss}", overwrite: true);

    // Whether our server is already in a JSON config file.
    static bool HasServer(string file)
    {
        try
        {
            return File.Exists(file) && JsonNode.Parse(File.ReadAllText(file), documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true })
                ?["mcpServers"]?[ServerName] is not null;
        }
        catch (Exception e) when (e is JsonException or IOException or InvalidOperationException) { return false; }
    }

    bool HasCodexServer() => File.Exists(CodexFile) && File.ReadAllText(CodexFile).Contains($"[mcp_servers.{ServerName}]");
}
