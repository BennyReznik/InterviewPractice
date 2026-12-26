using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Jint;
using Jint.Native;
using Jint.Native.Object;
using Jint.Runtime;
using Jint.Runtime.Debugger;

namespace Practice;

/// <summary>The languages a coding problem can be solved in, as saved with your work. Real-world tasks are C# only.</summary>
public static class Languages
{
    public const string CSharp = "csharp", JavaScript = "javascript";
    public static readonly string[] All = [CSharp, JavaScript];
    public static string FileOf(string lang) => "Solution." + Extension(lang);
    public static string Extension(string lang) => lang == JavaScript ? "js" : "cs";
}

/// <summary>What a problem says differently in JavaScript. Hints and questions by index, counted from 0: only those that
/// name C# types. Starter: only when it can't be made from the C# one.</summary>
public record JsTexts(string? Starter = null, string? Description = null, Dictionary<int, string>? Hints = null, Dictionary<int, string>? Questions = null);

/// <summary>A solution in JavaScript for the child process: the code, the function to call, and which of its parameters
/// (and its result) are a "list" or a "tree"; the others are plain JSON.</summary>
public record JsCall(string Code, string Function, List<string> Params, string Result);

/// <summary>Turns a C# problem into its JavaScript version: the function's name, the starter and the types.</summary>
public static partial class JavaScript
{
    public static readonly TimeSpan TestLimit = TimeSpan.FromSeconds(3); // C# gets 2: Jint interprets the code, so it's slower

    record Signature(string Return, List<(string Type, string Name)> Params);

    [GeneratedRegex(@"^public (?<return>\S+) (?<name>\w+)\((?<params>[^)]*)\)", RegexOptions.Multiline)]
    private static partial Regex Header();

    /// <summary>TwoSum is twoSum in JavaScript.</summary>
    public static string NameOf(string method) => char.ToLowerInvariant(method[0]) + method[1..];

    static Signature SignatureOf(Problem p)
    {
        // Types have no spaces in the starters, so "int[] nums" splits at its space.
        var m = Header().Matches(p.Starter).FirstOrDefault(m => m.Groups["name"].Value == p.Method)
            ?? throw new InvalidDataException($"{p.Title}: the starter has no line \"public … {p.Method}(…)\"");
        return new(m.Groups["return"].Value, m.Groups["params"].Value.Split(", ").Select(x => x.Split(' ')).Select(x => (x[0], x[1])).ToList());
    }

    static string TypeName(string type)
    {
        if (type.EndsWith("[]")) return TypeName(type[..^2]) + "[]";
        if (type.StartsWith("IList<")) return TypeName(type[6..^1]) + "[]";
        return type switch
        {
            "int" or "double" or "long" => "number", "bool" => "boolean", "string" or "void" or "ListNode" or "TreeNode" => type,
            _ => throw new InvalidDataException($"No JavaScript type for {type}")
        };
    }

    static string KindOf(string type) => type switch { "ListNode" => "list", "TreeNode" => "tree", _ => "" };

    /// <summary>The problem with its JavaScript starter, function name and texts. The tests are the same.</summary>
    public static Problem Of(Problem p)
    {
        List<string>? With(List<string>? texts, Dictionary<int, string>? changed) => texts?.Select((x, i) => changed?.GetValueOrDefault(i) ?? x).ToList();
        return p with
        {
            Lang = Languages.JavaScript, Method = NameOf(p.Method), Starter = p.Js?.Starter ?? StarterFor(p),
            Description = p.Js?.Description ?? p.Description, Hints = With(p.Hints, p.Js?.Hints), Questions = With(p.Questions, p.Js?.Questions),
            Call = new("", NameOf(p.Method), SignatureOf(p).Params.Select(x => KindOf(x.Type)).ToList(), KindOf(SignatureOf(p).Return))
        };
    }

    /// <summary>As on LeetCode: the types in a comment, which the editor also reads, and an empty function.</summary>
    static string StarterFor(Problem p)
    {
        var (result, parameters) = SignatureOf(p);
        var s = new StringBuilder();
        var types = parameters.Select(x => x.Type).Append(result).ToList();
        if (types.Contains("ListNode")) s.Append("// ListNode is defined for you: new ListNode(val, next)\n");
        if (types.Contains("TreeNode")) s.Append("// TreeNode is defined for you: new TreeNode(val, left, right)\n");
        s.Append("/**\n");
        foreach (var (type, name) in parameters) s.Append($" * @param {{{TypeName(type)}}} {name}\n");
        s.Append($" * @return {{{TypeName(result)}}}\n */\nfunction {NameOf(p.Method)}({string.Join(", ", parameters.Select(x => x.Name))}) {{\n    \n}}\n");
        return s.ToString();
    }
}

/// <summary>
/// Runs a JavaScript solution in the child process with Jint, a JavaScript engine for .NET. The code can't reach .NET,
/// files or the network. Each test gets a new engine, so nothing is left over from the test before.
/// </summary>
public static class JsChild
{
    const int MaxDepth = 10_000;         // calls inside calls; Node.js stops at about the same depth
    const int StackSize = 768 << 20;     // room for MaxDepth calls: Jint uses the .NET stack
    const int MaxOutput = 2_000;
    const string Source = "solution.js"; // tells your code's lines from the app's own

    // The node classes. As properties, so pasting LeetCode's own definition over them works. Then test inputs and results as in Lists and Trees.
    const string Prelude = """
        globalThis.ListNode = class ListNode { constructor(val = 0, next = null) { this.val = val; this.next = next; } };
        globalThis.TreeNode = class TreeNode { constructor(val = 0, left = null, right = null) { this.val = val; this.left = left; this.right = right; } };
        """;

    const string Convert = """
        (() => {
            const MaxNodes = 2000000;
            const toList = values => {
                let head = null;
                for (let i = (values ?? []).length - 1; i >= 0; i--) head = new ListNode(values[i], head);
                return head;
            };
            const toTree = values => {
                if (!values || values.length === 0 || values[0] === null) return null;
                const root = new TreeNode(values[0]), nodes = [root];
                for (let i = 1, parent = 0; i < values.length; parent++) {
                    if (parent === nodes.length) throw new TypeError('The input is not a tree.');
                    const left = values[i++], right = i < values.length ? values[i++] : null;
                    if (left !== null) nodes.push(nodes[parent].left = new TreeNode(left));
                    if (right !== null) nodes.push(nodes[parent].right = new TreeNode(right));
                }
                return root;
            };
            const fromList = head => {
                const values = [];
                for (let node = head; node; node = node.next) {
                    if (values.length === MaxNodes) throw new TypeError("The list you returned never ends: some node's next points back to an earlier node.");
                    values.push(node.val);
                }
                return values;
            };
            const fromTree = root => {
                if (!root) return [];
                const values = [], waiting = [root], seen = new Set();
                for (let i = 0; i < waiting.length; i++) {
                    const node = waiting[i];
                    if (!node) { values.push(null); continue; }
                    if (seen.has(node)) throw new TypeError(`What you returned isn't a tree: the node ${node.val} can be reached in two ways.`);
                    seen.add(node);
                    values.push(node.val);
                    waiting.push(node.left, node.right);
                }
                while (values.length && values[values.length - 1] === null) values.pop();
                return values;
            };
            // As on LeetCode, an array of another kind (new Int32Array(n)) or a set is as good as an array.
            const plain = (key, value) => ArrayBuffer.isView(value) || value instanceof Set ? Array.from(value) : value;
            const stringify = JSON.stringify;
            return {
                input: (value, kind) => kind === 'list' ? toList(value) : kind === 'tree' ? toTree(value) : value,
                linkTail: (head, pos) => {
                    if (!head || pos < 0) return;
                    let target = null, node = head;
                    for (let i = 0; ; i++, node = node.next) {
                        if (i === pos) target = node;
                        if (!node.next) break;
                    }
                    node.next = target;
                },
                result: (value, kind) => stringify(kind === 'list' ? fromList(value) : kind === 'tree' ? fromTree(value) : value, plain)
            };
        })()
        """;

    public static int Run(ChildRequest request, StreamWriter reply)
    {
        int code = 0;
        var thread = new Thread(() => code = RunHere(request, reply), StackSize);
        thread.Start();
        thread.Join();
        return code;
    }

    static int RunHere(ChildRequest request, StreamWriter reply)
    {
        var call = request.Js!;
        Prepared<Acornima.Ast.Script> script;
        try
        {
            script = Engine.PrepareScript(call.Code, Source, options: new() { ParsingOptions = new() { Tolerant = false } });
        }
        catch (ScriptPreparationException e)
        {
            var (line, column, message) = e.InnerException is Acornima.ParseErrorException p ? (p.LineNumber, p.Column, p.Description) : (1, 0, e.Message);
            reply.WriteLine(JsonSerializer.Serialize(new Diagnostic(Math.Clamp(line, 1, call.Code.Split('\n').Length), column + 1, "SyntaxError: " + message), Problems.Json));
            return 0;
        }
        var prelude = Engine.PrepareScript(Prelude);
        var convert = Engine.PrepareScript(Convert);
        // Jint loads much of itself on first use: that shouldn't count in the first test.
        new Engine().Execute(prelude).Evaluate(convert);
        reply.WriteLine("ready");

        foreach (var args in request.Tests)
        {
            var result = RunTest(request, call, args, script, prelude, convert);
            reply.WriteLine(JsonSerializer.Serialize(result, Problems.Json));
            if (result.TimedOut) break;
        }
        return 0;
    }

    static ChildReply RunTest(ChildRequest request, JsCall call, JsonArray args, Prepared<Acornima.Ast.Script> script,
        Prepared<Acornima.Ast.Script> prelude, Prepared<Acornima.Ast.Script> convert)
    {
        var output = new StringBuilder();
        var steps = new List<DebugStep>();
        var watch = new Stopwatch();
        var limit = new CancellationTokenSource();
        var engine = new Engine(o =>
        {
            o.LimitRecursion(MaxDepth);
            o.CancellationToken(limit.Token); // only your code is timed, not building a tree of a million nodes
            if (request.Debug) { o.Debugger.Enabled = true; o.Debugger.InitialStepMode = StepMode.Into; }
        });
        ChildReply Reply(bool ok, string? json = null, string? error = null, bool timedOut = false, string? actual = null) =>
            new(ok, json is null ? null : JsonNode.Parse(json), error, output.Length > MaxOutput ? output.ToString(0, MaxOutput) + "…" : output.ToString(),
                Math.Round(watch.Elapsed.TotalMilliseconds, 2), request.Debug ? steps : null, timedOut, actual);
        try
        {
            engine.Execute(prelude);
            var io = engine.Evaluate(convert).AsObject();
            AddConsole(engine, output);
            var parser = new Jint.Native.Json.JsonParser(engine);
            // A cycle test ends with pos, which isn't passed.
            var values = args.Take(request.Cycle ? args.Count - 1 : args.Count)
                .Select((a, i) => io.Get("input").Call(parser.Parse(a?.ToJsonString() ?? "null"), call.Params.ElementAtOrDefault(i) ?? "")).ToArray();
            if (request.Cycle) io.Get("linkTail").Call(values[0], args[^1]!.GetValue<int>());

            // "let i = 0" in a for loop is part of the loop's own step.
            var inLoop = new HashSet<Acornima.Ast.Node>(ReferenceEqualityComparer.Instance);
            if (request.Debug)
                engine.Debugger.Step += (_, e) =>
                {
                    if (e.Location.SourceFile != Source || !IsStep(e.CurrentNode) || inLoop.Contains(e.CurrentNode!)) return StepMode.Into;
                    if (e.CurrentNode switch
                        {
                            Acornima.Ast.ForStatement f => f.Init, Acornima.Ast.ForOfStatement f => f.Left, Acornima.Ast.ForInStatement f => f.Left, _ => null
                        } is { } declaration) inLoop.Add(declaration);
                    if (steps.Count >= Instrumenter.MaxSteps) throw new StepLimitException();
                    steps.Add(new(e.Location.Start.Line, JsSnapshot.Variables(e)));
                    return StepMode.Into;
                };
            limit.CancelAfter(JavaScript.TestLimit);
            watch.Start();
            engine.Execute(script);
            var function = engine.Evaluate($"typeof {call.Function} === 'function' ? {call.Function} : null");
            if (function.IsNull()) return Reply(false, error: $"The function '{call.Function}' was not found. Keep the name from the starter code.");
            steps.Clear(); // the steps start inside the function, where its parameters are
            var returned = engine.Call(function, JsValue.Undefined, values);
            watch.Stop();
            limit.CancelAfter(Timeout.Infinite);
            // In-place problems are judged by what the function did to an argument.
            var (answer, kind) = request.ResultArg is { } index ? (values[index], call.Params[index]) : (returned, call.Result);
            if (answer.IsUndefined()) return Reply(true, actual: "undefined");
            var json = io.Get("result").Call(answer, kind);
            return Reply(true, json.IsString() ? json.AsString() : null);
        }
        catch (Exception e)
        {
            watch.Stop();
            return e switch
            {
                ExecutionCanceledException => Reply(false, timedOut: true),
                RecursionDepthOverflowException => Reply(false, error: "RangeError: Maximum call stack size exceeded. The recursion may never end."),
                StepLimitException => Reply(false, error: e.Message),
                JavaScriptException js => Reply(false, error: Describe(js)),
                _ => Reply(false, error: $"{e.GetType().Name}: {e.Message}")
            };
        }
    }

    static string Describe(JavaScriptException e)
    {
        var text = e.Error is ObjectInstance o && o.HasProperty("message") ? $"{o.Get("name")}: {o.Get("message")}" : $"Uncaught {JsSnapshot.Describe(e.Error)}";
        return e.Location.SourceFile == Source ? $"{text} (line {e.Location.Start.Line})" : text;
    }

    // Blocks and functions only hold the steps.
    static bool IsStep(Acornima.Ast.Node? node) => node is Acornima.Ast.Statement
        and not (Acornima.Ast.BlockStatement or Acornima.Ast.FunctionDeclaration or Acornima.Ast.ClassDeclaration or Acornima.Ast.EmptyStatement);

    static void AddConsole(Engine engine, StringBuilder output)
    {
        var console = new JsObject(engine);
        foreach (var name in new[] { "log", "info", "warn", "error", "debug" })
            console.Set(name, new Jint.Runtime.Interop.ClrFunction(engine, name, (_, values) =>
            {
                if (output.Length <= MaxOutput)
                    output.AppendLine(string.Join(' ', values.Select(v => v.IsString() ? v.AsString() : JsSnapshot.Describe(v))));
                return JsValue.Undefined;
            }));
        engine.SetValue("console", console);
    }
}

/// <summary>JavaScript values as short text, in the same form as Snapshot, so the page draws both the same way.</summary>
public static class JsSnapshot
{
    const int MaxItems = 40, MaxLength = 300, MaxNesting = 4;

    /// <summary>The variables your code can see at a step: parameters and locals, from the outermost function in.</summary>
    public static List<DebugVar> Variables(DebugInformation e)
    {
        var vars = new List<DebugVar>();
        // In a method of your own class, such as MinStack, its object's fields too.
        if (e.CurrentCallFrame?.This is ObjectInstance self && self is not (JsArray or Jint.Native.Global.GlobalObject))
            foreach (var (key, property) in self.GetOwnProperties())
                if (key.IsString() && property.Enumerable && self.Get(key) is not Jint.Native.Function.Function and var field) vars.Add(new("this." + key.AsString(), Describe(field)));
        foreach (var scope in e.CurrentScopeChain.Reverse())
        {
            if (scope.ScopeType is DebugScopeType.Global) continue;
            foreach (var name in scope.BindingNames)
            {
                if (name is "arguments" or "this" or "ListNode" or "TreeNode") continue;
                JsValue? value;
                try { value = scope.GetBindingValue(name); }
                catch (JavaScriptException) { continue; } // declared further down
                if (value is null || value.IsUndefined() || value is Jint.Native.Function.Function) continue;
                vars.RemoveAll(v => v.Name == name); // an inner variable hides the outer one
                vars.Add(new(name, Describe(value)));
            }
        }
        return vars;
    }

    public static string Describe(JsValue value) => Describe(value, 0);

    static string Describe(JsValue value, int depth)
    {
        var text = value switch
        {
            // One character is shown as a character, like a char in C#.
            _ when value.IsString() => value.AsString() is { Length: 1 } c ? $"'{c}'" : JsonSerializer.Serialize(value.AsString(), Options),
            JsArray a => Collection(a.Select(x => Item(x, depth)), "[", "]"),
            JsSet set => Collection(set.Select(x => Item(x, depth)), "[", "]"),
            JsMap map => Collection(map.Select(e => $"{Item(e.Key, depth)}: {Item(e.Value, depth)}"), "{", "}"),
            JsTypedArray typed => Collection(Enumerable.Range(0, (int)typed.Length).Select(i => typed[i].ToString()), "[", "]"),
            Jint.Native.Function.Function => "function",
            ObjectInstance o when Has(o, "val", "next") => Lists.Describe(o, x => ((ObjectInstance)x).Get("val").ToString(), x => Node(x, "next"), MaxItems),
            ObjectInstance o when Has(o, "val", "left", "right") => Trees.Describe(o, TreeFields, MaxItems),
            ObjectInstance o when o.HasOwnProperty("message") && o.HasProperty("stack") => $"{o.Get("name")}: {o.Get("message")}",
            ObjectInstance o => Collection(o.GetOwnProperties().Where(x => x.Key.IsString() && x.Value.Enumerable)
                .Select(x => $"{Key(x.Key.AsString())}: {Item(o.Get(x.Key), depth)}"), "{", "}"),
            _ => value.ToString()
        };
        return text.Length <= MaxLength ? text : text[..MaxLength] + "…";
    }

    static readonly JsonSerializerOptions Options = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    static readonly TreeFields TreeFields = new(x => ((ObjectInstance)x).Get("val").ToString(), x => Node(x, "left"), x => Node(x, "right"));

    static object? Node(object node, string field) => ((ObjectInstance)node).Get(field) as ObjectInstance;
    static bool Has(ObjectInstance o, params string[] names) => names.All(n => o.HasOwnProperty(n));

    // The key of an object: 'a' for one letter, so it reads like the same key in a Map.
    static string Key(string key) => long.TryParse(key, out _) ? key : Describe(key);

    // A queue or stack of tree nodes shows each node's value, not the whole tree under it.
    static string Item(JsValue value, int depth) => value is ObjectInstance o && Has(o, "val", "left", "right") ? o.Get("val").ToString()
        : depth >= MaxNesting && value is ObjectInstance ? "…" : Describe(value, depth + 1);

    static string Collection(IEnumerable<string> items, string open, string close)
    {
        var list = items.Take(MaxItems + 1).ToList();
        return open + string.Join(", ", list.Take(MaxItems)) + (list.Count > MaxItems ? ", …" : "") + close;
    }
}
