using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Practice;

public record Diagnostic(int Line, int Column, string Message);
public record TestResult(string Name, string Status, string Input, string Expected, string? Actual, string? Error, string? Output, double Ms, bool Custom, List<DebugStep>? Steps = null);
public record JudgeResult(string Status, List<Diagnostic> Diagnostics, List<TestResult> Tests)
{
    public int Passed => Tests.Count(t => !t.Custom && t.Status == "passed");
    public int Total => Tests.Count(t => !t.Custom);
}

public record ChildRequest(string Assembly, string Method, List<JsonArray> Tests, int? ResultArg, bool Debug = false, bool Cycle = false, string Type = "Solution", JsCall? Js = null,
    bool Lab = false); // Lab: the code asks for model calls while it runs, see LabRunner
public record ChildReply(bool Ok, JsonNode? Result, string? Error, string? Output, double Ms, List<DebugStep>? Steps = null,
    bool TimedOut = false, string? Actual = null, // Actual: what to show when it isn't JSON (undefined)
    string? Ask = null); // Ask: not a result yet, but a lab's messages for the model, as JSON

public static class Judge
{
    static readonly TimeSpan TestLimit = TimeSpan.FromSeconds(2);
    static readonly TimeSpan StartLimit = TimeSpan.FromSeconds(15);

    const string Usings = "using System; using System.Collections.Generic; using System.Linq; using System.Text; ";

    internal static readonly MetadataReference[] References =
        ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
        .Split(Path.PathSeparator)
        .Where(p => Path.GetFileName(p) is var f && (f.StartsWith("System.") || f is "netstandard.dll" or "mscorlib.dll"))
        .Select(p => (MetadataReference)MetadataReference.CreateFromFile(p))
        .ToArray();

    public static async Task<JudgeResult> RunAsync(Problem problem, string code, bool submit, List<TestCase>? custom = null)
    {
        var (request, diagnostics) = Prepare(problem, code);
        if (request is null) return new("compile-error", diagnostics, []);

        // Own tests go last and never decide whether a solution passes: the prediction may be wrong.
        var tests = Problems.TestsFor(problem, submit).Concat(custom ?? []).ToList();
        var (results, syntax) = await ExecuteAsync(problem, request, tests);
        if (syntax is not null) return new("compile-error", [syntax], []);
        var status = results.FirstOrDefault(r => !r.Custom && r.Status != "passed")?.Status ?? "passed";
        return new(status, [], results);
    }

    /// <summary>Runs one test with every step recorded.</summary>
    public static async Task<JudgeResult> DebugAsync(Problem problem, string code, TestCase test)
    {
        var (request, diagnostics) = Prepare(problem, code);
        if (request is null) return new("compile-error", diagnostics, []);
        var (debugRequest, debugErrors) = Prepare(problem, code, debug: true);
        if (debugRequest is null)
            return new("debug-unsupported", [new(1, 1, "This code compiles, but the debugger can't follow it. " + debugErrors.FirstOrDefault()?.Message)], []);
        var (results, syntax) = await ExecuteAsync(problem, debugRequest, [test]);
        if (syntax is not null) return new("compile-error", [syntax], []);
        return new(results[0].Status, [], results);
    }

    /// <summary>
    /// Accepts either a bare method or a full "class Solution", as on LeetCode. Returns the full source
    /// and where the user's code starts in it. "#line 1" keeps line numbers the same as in the editor.
    /// In a project the code is a whole file, so it stays as it is.
    /// </summary>
    internal static (string Source, int CodeStart) Wrap(string code, Project? project = null)
    {
        bool hasClass = project is not null || CSharpSyntaxTree.ParseText(code).GetCompilationUnitRoot().Members
            .OfType<ClassDeclarationSyntax>().Any(c => c.Identifier.Text == "Solution");
        var before = hasClass ? $"{UsingsAsGlobal()}\n#line 1\n" : $"{Usings}public class Solution {{\n#line 1\n";
        var after = hasClass ? "" : "\n#line hidden\n}";
        return (before + code + after, before.Length);
    }

    /// <summary>Compiled with every solution, so linked list and tree problems can use ListNode and TreeNode as on LeetCode.</summary>
    internal static readonly SyntaxTree[] NodeTypes =
        [CSharpSyntaxTree.ParseText(Lists.Source, path: "ListNode.cs"), CSharpSyntaxTree.ParseText(Trees.Source, path: "TreeNode.cs")];

    /// <summary>What is compiled next to the code: ListNode and TreeNode, or a project's other files with its tests.</summary>
    internal static SyntaxTree[] TreesAround(Project? project) => project is null ? NodeTypes
        : [.. project.Files.Append(new(Project.TestsFile, project.Tests)).Select(f => CSharpSyntaxTree.ParseText(f.Code, path: f.Name))];

    internal static CSharpCompilation CompilationFor(Project? project, params SyntaxTree[] trees) =>
        CSharpCompilation.Create("Submission_" + Guid.NewGuid().ToString("N"), [.. trees, .. TreesAround(project)], References,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, optimizationLevel: OptimizationLevel.Release));

    /// <summary>Errors only, in editor line numbers.</summary>
    internal static List<Diagnostic> Errors(IEnumerable<Microsoft.CodeAnalysis.Diagnostic> diagnostics, string code)
    {
        int lastLine = code.Split('\n').Length;
        return diagnostics
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .Select(d =>
            {
                var pos = d.Location.GetMappedLineSpan().StartLinePosition;
                // In another file of the project, the error comes from something this code lacks or declares again.
                if (d.Location.SourceTree?.FilePath is { Length: > 0 } file and not ("ListNode.cs" or "TreeNode.cs"))
                    return new Diagnostic(1, 1, (file == Project.TestsFile ? "The tests can't use this code. Keep the names and parameters from the starter code. " : $"In {file}: ")
                        + $"{d.Id}: {d.GetMessage()}");
                return new Diagnostic(Math.Clamp(pos.Line + 1, 1, lastLine), pos.Character + 1, $"{d.Id}: {d.GetMessage()}");
            })
            .Distinct().Take(20).ToList();
    }

    internal static (byte[]? Assembly, List<Diagnostic> Diagnostics) Compile(Project? project, string code, bool debug = false)
    {
        var tree = CSharpSyntaxTree.ParseText(Wrap(code, project).Source);
        SyntaxTree[] trees = debug
            ? [Instrumenter.Rewrite(tree, TreesAround(project), References), CSharpSyntaxTree.ParseText(Instrumenter.Recorder)]
            : [tree];
        using var stream = new MemoryStream();
        var emit = CompilationFor(project, trees).Emit(stream);
        return emit.Success ? (stream.ToArray(), []) : (null, Errors(emit.Diagnostics, code));
    }

    internal static string UsingsAsGlobal() => Usings.Replace("using ", "global using ");

    /// <summary>What the child process runs, without the tests. JavaScript isn't compiled: the child reports its syntax errors.</summary>
    static (ChildRequest? Request, List<Diagnostic> Diagnostics) Prepare(Problem problem, string code, bool debug = false)
    {
        var request = new ChildRequest("", problem.Method, [], problem.ResultArg, debug, problem.Cycle, problem.Project is null ? "Solution" : Project.TestsClass);
        if (problem.Call is { } call) return (request with { Js = call with { Code = code } }, []);
        var (assembly, diagnostics) = Compile(problem.Project, code, debug);
        return assembly is null ? (null, diagnostics) : (request with { Assembly = Convert.ToBase64String(assembly) }, []);
    }

    /// <summary>How to start this program as the child that runs submitted code (see Child), with a memory limit in bytes, in hexadecimal.</summary>
    internal static ProcessStartInfo ChildProcess(string memory)
    {
        var info = new ProcessStartInfo(Environment.ProcessPath!)
        {
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true
        };
        // Started with "dotnet InterviewPractice.dll" (Docker) the process is dotnet, which needs the dll;
        // the downloaded version is its own executable.
        if (Path.GetFileNameWithoutExtension(Environment.ProcessPath) == "dotnet")
            info.ArgumentList.Add(typeof(Judge).Assembly.Location);
        info.ArgumentList.Add("child");
        info.Environment["DOTNET_GCHeapHardLimit"] = memory;
        return info;
    }

    static async Task<(List<TestResult> Results, Diagnostic? Syntax)> ExecuteAsync(Problem problem, ChildRequest request, List<TestCase> tests)
    {
        // JavaScript code is timed in the child, without building its inputs, so here it only gets a limit for when the child hangs.
        bool js = request.Js is not null;
        var limit = js ? JavaScript.TestLimit : TestLimit;
        var wait = js ? StartLimit : TestLimit;
        var results = new List<TestResult>();
        using var process = Process.Start(ChildProcess(js ? "0x20000000" : "0x10000000"))!; // 512 MB for JavaScript, whose objects are bigger; 256 MB for C#
        var stderr = process.StandardError.ReadToEndAsync();
        string? failure = null;   // set once the process can't continue
        string failureStatus = "runtime-error";
        void TimedOut()
        {
            failureStatus = "time-limit";
            failure = $"Time limit exceeded ({limit.TotalSeconds} seconds). The loop may never end, or the algorithm may be too slow.";
        }
        try
        {
            try
            {
                await process.StandardInput.WriteLineAsync(JsonSerializer.Serialize(request with { Tests = tests.Select(t => t.Args).ToList() }, Problems.Json));
                process.StandardInput.Close();
            }
            catch (IOException) { /* the read below reports the crash */ }

            foreach (var test in tests)
            {
                if (failure is not null)
                {
                    results.Add(Result(problem, test, "not-run", null, null, null, 0));
                    continue;
                }
                string? line = null;
                try
                {
                    if (results.Count == 0) // "ready" line, sent once loading is finished
                        line = await process.StandardOutput.ReadLineAsync().WaitAsync(StartLimit);
                    if (results.Count == 0 && line?.StartsWith('{') == true) return ([], JsonSerializer.Deserialize<Diagnostic>(line, Problems.Json));
                    if (results.Count > 0 || line is not null)
                        line = await process.StandardOutput.ReadLineAsync().WaitAsync(wait);
                }
                catch (TimeoutException) { TimedOut(); }
                var reply = line?.StartsWith('{') == true ? JsonSerializer.Deserialize<ChildReply>(line, Problems.Json) : null;
                if (reply?.TimedOut == true) TimedOut();

                if (failure is null && reply is null)
                {
                    var detail = await Task.WhenAny(stderr, Task.Delay(1000)) == stderr ? stderr.Result : "";
                    failure = "Your code crashed the process. " + Short(detail, 600);
                }
                if (failure is not null)
                {
                    results.Add(Result(problem, test, failureStatus, null, failure, null, 0));
                    continue;
                }

                var status = !reply!.Ok ? "runtime-error"
                    : Comparer.Same(problem.Compare, test.Expected, reply.Result) ? "passed" : "wrong-answer";
                results.Add(Result(problem, test, status, reply.Ok ? reply.Actual ?? Text(reply.Result) : null, reply.Error, reply.Output, reply.Ms) with { Steps = reply.Steps });
            }
        }
        finally
        {
            try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
        }
        return (results, null);
    }

    // A task's inputs are objects, so they get more room and a line each.
    static TestResult Result(Problem p, TestCase t, string status, string? actual, string? error, string? output, double ms)
    {
        var (max, separator) = p.Project is null ? (300, ", ") : (2000, "\n");
        return new(t.Name, status, Short(string.Join(separator, t.Args.Select(Text)), max), Short(Text(t.Expected), max),
            actual is null ? null : Short(actual, max), error, output, ms, t.Custom);
    }

    static readonly JsonSerializerOptions Readable = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    static string Text(JsonNode? node) => node?.ToJsonString(Readable) ?? "null";
    static string Short(string s, int max) => s.Length <= max ? s : s[..max] + "…";
}

public static class Comparer
{
    public static bool Same(string mode, JsonNode? expected, JsonNode? actual) => mode switch
    {
        "unordered" => JsonNode.DeepEquals(Sorted(expected), Sorted(actual)),
        "unordered-groups" => JsonNode.DeepEquals(SortedGroups(expected), SortedGroups(actual)),
        "close" => Close(expected, actual),
        _ => JsonNode.DeepEquals(expected, actual)
    };

    // For answers like averages, where the last digits depend on the order of the additions.
    static bool Close(JsonNode? expected, JsonNode? actual) =>
        expected is JsonValue e && actual is JsonValue a && e.TryGetValue(out double x) && a.TryGetValue(out double y)
            ? Math.Abs(x - y) <= 1e-5 * Math.Max(1, Math.Abs(x))
            : JsonNode.DeepEquals(expected, actual);

    static JsonNode? Sorted(JsonNode? node) => node is JsonArray a
        ? new JsonArray(a.OrderBy(x => x?.ToJsonString(), StringComparer.Ordinal).Select(x => x?.DeepClone()).ToArray())
        : node;

    static JsonNode? SortedGroups(JsonNode? node) => node is JsonArray a
        ? Sorted(new JsonArray(a.Select(x => Sorted(x)?.DeepClone()).ToArray()))
        : node;
}
