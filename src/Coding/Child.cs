using System.Diagnostics;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Practice;

/// <summary>Runs submitted code in its own process and prints one JSON line per test.</summary>
public static class Child
{
    // For the objects in a real-world task: names as in JSON (customerId), and enum values by name.
    static readonly JsonSerializerOptions Values = new()
    {
        PropertyNameCaseInsensitive = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() }
    };

    public static int Run()
    {
        var request = JsonSerializer.Deserialize<ChildRequest>(Console.In.ReadLine()!, Problems.Json)!;
        using var reply = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true };
        if (request.Js is not null) return JsChild.Run(request, reply);
        var type = Assembly.Load(Convert.FromBase64String(request.Assembly)).GetType(request.Type);
        var method = type?.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static)
            .FirstOrDefault(m => m.Name == request.Method);
        var steps = new List<DebugStep>();
        if (request.Debug)
        {
            Action<int, object?[]> record = (line, pairs) =>
            {
                if (steps.Count >= Instrumenter.MaxSteps) throw new StepLimitException();
                var vars = new List<DebugVar>();
                for (int i = 0; i + 1 < pairs.Length; i += 2) vars.Add(new((string)pairs[i]!, Snapshot.Describe(pairs[i + 1])));
                steps.Add(new(line, vars));
            };
            type?.Assembly.GetType("__Dbg")?.GetField("OnStep")?.SetValue(null, record);
        }
        // A lab's code calls a model: the messages go to the app, which makes the call and writes the reply back.
        if (request.Lab)
        {
            var answers = Console.In;
            Console.SetIn(TextReader.Null);
            type?.GetField("Ask")?.SetValue(null, (Func<string, string>)(messages =>
            {
                lock (answers)
                {
                    reply.WriteLine(JsonSerializer.Serialize(new ChildReply(false, null, null, null, 0, Ask: messages), Problems.Json));
                    var answer = JsonNode.Parse(answers.ReadLine() ?? throw new IOException("The app stopped answering."))!;
                    return answer["text"]?.GetValue<string>() ?? throw new InvalidOperationException(answer["error"]!.GetValue<string>());
                }
            }));
        }
        reply.WriteLine("ready");

        foreach (var args in request.Tests)
        {
            var output = new StringWriter();
            Console.SetOut(output);
            var watch = new Stopwatch();
            ChildReply result;
            try
            {
                if (method is null) throw new MissingMethodException($"Method '{request.Method}' was not found. Keep the name from the starter code.");
                var parameters = method.GetParameters();
                int expected = request.Cycle ? args.Count - 1 : args.Count; // a cycle test ends with pos, which isn't passed
                if (parameters.Length != expected) throw new MissingMethodException($"'{request.Method}' should take {expected} parameter(s).");
                var values = parameters.Select((p, i) => Lists.IsList(p.ParameterType) ? Lists.FromJson(args[i], p.ParameterType)
                    : Trees.IsTree(p.ParameterType) ? Trees.FromJson(args[i], p.ParameterType)
                    : args[i].Deserialize(p.ParameterType, Values)).ToArray();
                if (request.Cycle) Lists.LinkTail(values[0], args[^1]!.GetValue<int>());
                var instance = method.IsStatic ? null : Activator.CreateInstance(type!);

                watch.Start();
                var value = method.Invoke(instance, values);
                watch.Stop();
                // In-place problems are judged by what the method did to an argument.
                var (answer, answerType) = request.ResultArg is { } index
                    ? (values[index], parameters[index].ParameterType)
                    : (value, method.ReturnType == typeof(void) ? typeof(object) : method.ReturnType);
                var json = Lists.IsList(answerType) ? Lists.ToJson(answer)
                    : Trees.IsTree(answerType) ? Trees.ToJson(answer)
                    : JsonSerializer.SerializeToNode(answer, answerType, Values);
                result = new(true, json, null, null, 0);
            }
            catch (TargetInvocationException e) when (e.InnerException is StepLimitException)
            {
                watch.Stop();
                result = new(false, null, e.InnerException.Message, null, 0);
            }
            catch (TargetInvocationException e)
            {
                var inner = e.InnerException!;
                result = new(false, null, $"{inner.GetType().Name}: {inner.Message}", null, 0);
            }
            catch (JsonException)
            {
                result = new(false, null, "The input or result does not match the parameter types.", null, 0);
            }
            catch (Exception e)
            {
                result = new(false, null, $"{e.GetType().Name}: {e.Message}", null, 0);
            }
            var text = output.ToString();
            result = result with { Output = text.Length > 2000 ? text[..2000] + "…" : text, Ms = Math.Round(watch.Elapsed.TotalMilliseconds, 2), Steps = request.Debug ? steps : null };
            reply.WriteLine(JsonSerializer.Serialize(result, Problems.Json));
        }
        return 0;
    }
}
