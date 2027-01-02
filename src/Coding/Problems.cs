using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Practice;

public record TestCase(string Name, JsonArray Args, JsonNode? Expected, bool Example = false, bool Custom = false);

public record Problem(
    int Id, string Slug, string Title, string Lesson, string Description, string Method,
    string Starter, string TracePrompt, string Compare, List<TestCase> Tests, List<string>? Generated,
    List<string> TraceColumns, int TraceRows, int? ResultArg, int Order = 0, // Order: teaching order within the lesson
    List<string>? Questions = null, // follow-up questions an interviewer might ask, answered in the app
    List<string>? Hints = null, // shown one at a time, each after a warning; from a nudge to the key idea
    List<string>? TraceHelp = null, // what goes in each trace column, in the same order as TraceColumns
    List<string>? Variants = null, // the same problem told as an interview story, without naming the pattern
    PatternClue? Pattern = null, // why the lesson's pattern fits, for the pattern quiz
    Project? Project = null, // a real-world task: the project around the code you write
    bool Cycle = false, // each test's last argument is pos: the first list's last node links back to node pos (-1: none)
    Complexity? Complexity = null, // the answers Submit accepts for the complexity boxes
    JsTexts? Js = null, // what it says differently in JavaScript
    SimulationTexts? Simulation = null, // explains the reference solution's lines and variables, for the simulation
    List<Way>? Solutions = null) // the ways to solve it, from brute force to the best one (see Ways)
{
    /// <summary>The language this copy of the problem is in: see In.</summary>
    [JsonIgnore] public string Lang { get; init; } = Practice.Languages.CSharp;
    [JsonIgnore] public JsCall? Call { get; init; }

    /// <summary>The languages it can be solved in.</summary>
    [JsonIgnore] public string[] Languages => Project is null ? Practice.Languages.All : [Practice.Languages.CSharp];

    /// <summary>The problem in that language: its starter, the method's name, and texts that name types. A real-world task is always C#.</summary>
    public Problem In(string? lang) => lang == Practice.Languages.JavaScript && Lang != lang && Project is null ? JavaScript.Of(this) : this;

    public string Key => $"{Id}-{Slug}";

    /// <summary>The names the tests use, so the editor won't rename them.</summary>
    public List<string> Keep => Project?.Keep ?? [Method];
}

/// <summary>The time and space of the reference solution, as written inside O( ): the first of each is the one shown,
/// the rest are other ways to write it (and, for space, the same answer counted another way, such as with the output).
/// Space is the memory beyond the input.</summary>
public record Complexity(List<string> Time, List<string> Space)
{
    /// <summary>Whether each answer (such as "O(n log n)") matches; null for a real-world task, which has no boxes.</summary>
    public static ComplexityCheck? Check(Problem p, Work work) => p.Complexity is not { } c ? null
        : new(Grade(work.Time, c.Time), Grade(work.Space, c.Space));

    static ComplexityAnswer Grade(string answer, List<string> accepted) =>
        new(accepted.Any(a => Same(a, answer)), $"O({accepted[0]})");

    /// <summary>"O(N log2 N)", "n*logn" and "n log(n)" are the same answer: case, spaces, *, ·, the base of the log
    /// and the brackets around a log's argument don't matter, and n^2 is n².</summary>
    public static bool Same(string a, string b) => Normal(a) == Normal(b) && Normal(a) != "";

    static string Normal(string answer)
    {
        var s = answer.Trim().ToLowerInvariant();
        if (System.Text.RegularExpressions.Regex.Match(s, @"^o\s*\((.*)\)$") is { Success: true } m) s = m.Groups[1].Value;
        s = System.Text.RegularExpressions.Regex.Replace(s, @"[\s*·×⋅]", "");
        s = s.Replace("^2", "²").Replace("^3", "³").Replace("lg", "log").Replace("ln", "log");
        s = System.Text.RegularExpressions.Regex.Replace(s, @"log_?2", "log");
        return System.Text.RegularExpressions.Regex.Replace(s, @"log\((\w+)\)", "log$1");
    }
}

public record ComplexityAnswer(bool Correct, string Expected);
public record ComplexityCheck(ComplexityAnswer Time, ComplexityAnswer Space);

public record ProjectFile(string Name, string Code);

/// <summary>The small project of a real-world task. Edit: the file you write in, which starts as the problem's Starter.
/// Files: the rest, read-only. Tests: hidden code whose TaskTests.Run builds the project and calls yours.</summary>
public record Project(string Edit, List<ProjectFile> Files, string Tests, List<string> Keep)
{
    public const string TestsFile = "Tests.cs", TestsClass = "TaskTests", TestsMethod = "Run";
}

public static class Problems
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static Dictionary<int, Problem> Load()
    {
        var dir = Path.Combine(AppContext.BaseDirectory, "problems");
        return Directory.GetFiles(dir, "*.json")
            .Select(f => JsonSerializer.Deserialize<Problem>(File.ReadAllText(f), Json)
                         ?? throw new InvalidDataException(f))
            .Concat(Directory.Exists(Path.Combine(dir, "projects")) ? Directory.GetDirectories(Path.Combine(dir, "projects")).Select(LoadProject) : [])
            .ToDictionary(p => p.Id);
    }

    /// <summary>A real-world task is a folder: task.json and the project's .cs files. Its "project" names the file to edit,
    /// the read-only files in the order to show them, and the names the tests use. A "lesson" puts it with a stage of the AI engineer path.</summary>
    static Problem LoadProject(string folder)
    {
        string Read(string name) => File.ReadAllText(Path.Combine(folder, name)).ReplaceLineEndings("\n");
        var task = JsonNode.Parse(Read("task.json"))!.AsObject();
        task.Remove("project", out var node);
        var project = node.Deserialize<ProjectNames>(Json) ?? throw new InvalidDataException(folder);
        return task.Deserialize<Problem>(Json)! with
        {
            Lesson = task["lesson"]?.GetValue<string>() ?? TasksLesson, Method = Project.TestsMethod, Starter = Read(project.Edit), TracePrompt = "", TraceColumns = [],
            Project = new(project.Edit, project.Files.Select(f => new ProjectFile(f, Read(f))).ToList(), Read(Project.TestsFile), project.Keep)
        };
    }

    record ProjectNames(string Edit, List<string> Files, List<string> Keep);
    public const string TasksLesson = "Real-world tasks"; // sorts after the numbered lessons

    public static List<TestCase> TestsFor(Problem p, bool submit)
    {
        var tests = p.Tests.Where(t => submit || t.Example).ToList();
        if (submit)
            tests.AddRange((p.Generated ?? []).Select(Generators.Create));
        return tests;
    }
}

/// <summary>Large inputs, built in code so they don't have to be stored.</summary>
public static class Generators
{
    public static TestCase Create(string name) => name switch
    {
        "two-sum-large" => TwoSum(200_000),
        "anagram-large" => Anagram(200_000),
        "palindrome-large" => Case("Large palindrome", true, new string('a', 100_000) + "," + new string('A', 100_000)),
        "group-large" => Group(10_000),
        "consecutive-long-run" => LongRun(100_000),
        "consecutive-duplicates" => Duplicates(100_000),
        "two-sum-sorted-large" => TwoSumSorted(200_000),
        "move-zeroes-large" => MoveZeroes(400_000),
        "three-sum-large" => ThreeSum(3_000),
        "three-sum-zeroes" => Case("Many zeroes", new[] { new[] { 0, 0, 0 } }, new int[3_000]),
        "container-large" => Container(200_000),
        "average-large" => Average(400_000, 150_000),
        "stock-large" => Stock(200_000),
        "substring-large" => Case("Large input: checking every substring is too slow",
            95, new string(Enumerable.Range(0, 200_000).Select(i => (char)(' ' + i % 95)).ToArray())),
        "min-subarray-large" => Case("Large input: restarting from each start is too slow", 100_000, 100_000, Enumerable.Repeat(1, 200_000).ToArray()),
        "replacement-large" => Replacement(200_000, 1_000),
        "permutation-large" => Permutation(10_000, 190_000),
        "running-large" => Running(200_000),
        "range-sum-large" => RangeSum(100_000, 100_000),
        "pivot-large" => Case("Large input: adding up both sides for every index is too slow", 99_999, Enumerable.Repeat(1, 199_999).ToArray()),
        "product-large" => Product(200_000),
        "subarray-sum-large" => SubarraySum(200_000, 7),
        "contiguous-large" => Contiguous(200_000),
        "koko-large" => Koko(100_000),
        "parentheses-large" => Parentheses(100_000),
        "min-stack-large" => MinStack(200_000),
        "rpn-large" => Rpn(100_000),
        "temperatures-large" => Temperatures(300_000),
        "reverse-large" => Case("Large input: walking to the end for each node is too slow",
            Enumerable.Range(1, 100_000).Reverse().ToArray(), Enumerable.Range(1, 100_000).ToArray()),
        "merge-large" => Case("Large input: two long lists",
            Enumerable.Range(0, 200_000).ToArray(),
            Enumerable.Range(0, 100_000).Select(i => 2 * i).ToArray(), Enumerable.Range(0, 100_000).Select(i => 2 * i + 1).ToArray()),
        "reorder-large" => Reorder(200_000),
        "diameter-large" => Diameter(4_000, 20),
        "kth-smallest-large" => KthSmallest(17),
        "rate-limit-large" => RateLimit(200_000, 60_000),
        _ => throw new InvalidDataException($"Unknown generator '{name}'")
    };

    static TestCase Case(string name, object expected, params object[] args) =>
        new(name, new JsonArray(args.Select(a => JsonSerializer.SerializeToNode(a)).ToArray()),
            JsonSerializer.SerializeToNode(expected));

    // One user with a high limit and a window that never ends: going through all earlier requests each time is too slow.
    static TestCase RateLimit(int n, int max) => Case("Large input: checking every earlier request each time is too slow",
        Enumerable.Range(0, n).Select(i => i < max).ToArray(), new { maxRequests = max, windowSeconds = 1_000_000 },
        Enumerable.Range(0, n).Select(i => new { user = "ana", second = i / 100 }).ToArray());

    // Every number is even except the last, so only one pair has an odd sum.
    static TestCase TwoSum(int n)
    {
        var nums = Enumerable.Range(0, n).Select(i => 2 * i).ToArray();
        nums[n - 1] = 1;
        return Case("Large input: O(n²) is too slow", new[] { n - 2, n - 1 }, nums, nums[n - 2] + 1);
    }

    // Sorted and even, except the last number, so only one pair has an odd sum.
    static TestCase TwoSumSorted(int n)
    {
        var nums = Enumerable.Range(0, n).Select(i => 2 * i).ToArray();
        nums[n - 1]++;
        return Case("Large input: O(n²) is too slow", new[] { n - 1, n }, nums, nums[n - 2] + nums[n - 1]);
    }

    static TestCase MoveZeroes(int n)
    {
        var nums = Enumerable.Range(0, n).Select(i => i % 2 == 0 ? 0 : i).ToArray();
        return Case("Large input: shifting for each zero is too slow", nums.Where(x => x != 0).Concat(new int[n / 2]).ToArray(), nums);
    }

    static TestCase ThreeSum(int n)
    {
        var random = new Random(42);
        var nums = Enumerable.Range(0, n).Select(_ => random.Next(-1_000_000, 1_000_001)).ToArray();
        var sorted = nums.Distinct().Order().ToArray();
        var count = nums.GroupBy(x => x).ToDictionary(g => g.Key, g => g.Count());
        var expected = new List<int[]>();
        for (int i = 0; i < sorted.Length; i++)
        for (int j = i; j < sorted.Length; j++)
        {
            int c = -sorted[i] - sorted[j];
            if (c < sorted[j] || !count.ContainsKey(c)) continue;
            int[] triple = [sorted[i], sorted[j], c];
            if (triple.GroupBy(x => x).All(g => g.Count() <= count[g.Key])) expected.Add(triple);
        }
        return Case("Large input: three loops are too slow", expected, nums);
    }

    static TestCase Container(int n)
    {
        // Heights of 1 with two tall lines, so the best area is known without solving the problem.
        var heights = Enumerable.Repeat(1, n).ToArray();
        heights[1] = heights[n - 2] = 10_000;
        return Case("Large input: O(n²) is too slow", (n - 3) * 10_000, heights);
    }

    static TestCase Average(int n, int k)
    {
        var random = new Random(42);
        var nums = Enumerable.Range(0, n).Select(_ => random.Next(-10_000, 10_001)).ToArray();
        long sum = nums.Take(k).Sum(x => (long)x), best = sum;
        for (int i = k; i < n; i++) best = Math.Max(best, sum += nums[i] - nums[i - k]);
        return Case("Large input: adding up every window is too slow", (double)best / k, nums, k);
    }

    static TestCase Stock(int n)
    {
        var random = new Random(7);
        var prices = Enumerable.Range(0, n).Select(_ => random.Next(0, 10_001)).ToArray();
        int low = int.MaxValue, best = 0;
        foreach (var p in prices) { low = Math.Min(low, p); best = Math.Max(best, p - low); }
        return Case("Large input: trying every pair of days is too slow", best, prices);
    }

    // Mostly 'A' with a 'B' every 100 characters, so the best window is long.
    static TestCase Replacement(int n, int k)
    {
        var s = new string(Enumerable.Range(0, n).Select(i => i % 100 == 99 ? 'B' : 'A').ToArray());
        int left = 0, most = 0, best = 0;
        var count = new int[26];
        for (int right = 0; right < n; right++)
        {
            most = Math.Max(most, ++count[s[right] - 'A']);
            while (right - left + 1 - most > k) count[s[left++] - 'A']--;
            best = Math.Max(best, right - left + 1);
        }
        return Case("Large input: growing a window from every start is too slow", best, s, k);
    }

    // s2 is all 'z' until a shuffled copy of s1 at the very end.
    static TestCase Permutation(int m, int filler)
    {
        var s1 = Enumerable.Range(0, m).Select(i => (char)('a' + i % 25)).ToArray();
        var copy = (char[])s1.Clone();
        new Random(42).Shuffle(copy);
        return Case("Large input: sorting every window is too slow", true, new string(s1), new string('z', filler) + new string(copy));
    }

    static TestCase Running(int n)
    {
        var random = new Random(11);
        var nums = Enumerable.Range(0, n).Select(_ => random.Next(-100, 101)).ToArray();
        var sums = (int[])nums.Clone();
        for (int i = 1; i < n; i++) sums[i] += sums[i - 1];
        return Case("Large input: adding up from the start for every index is too slow", sums, nums);
    }

    // Long ranges, so adding up each range is about n × q steps.
    static TestCase RangeSum(int n, int q)
    {
        var random = new Random(12);
        var nums = Enumerable.Range(0, n).Select(_ => random.Next(-1_000, 1_001)).ToArray();
        var prefix = new int[n + 1];
        for (int i = 0; i < n; i++) prefix[i + 1] = prefix[i] + nums[i];
        var queries = Enumerable.Range(0, q).Select(_ => { int l = random.Next(0, n / 10); return new[] { l, random.Next(n - n / 10, n) }; }).ToArray();
        return Case("Large input: adding up each range is too slow", queries.Select(r => prefix[r[1] + 1] - prefix[r[0]]).ToArray(), nums, queries);
    }

    // Mostly 1s, with some -1s and twenty 2s, so every product fits in an int.
    static TestCase Product(int n)
    {
        var random = new Random(13);
        var nums = Enumerable.Range(0, n).Select(_ => random.Next(10) == 0 ? -1 : 1).ToArray();
        for (int i = 0; i < 20; i++) nums[random.Next(n)] = 2;
        var answer = new int[n];
        long left = 1;
        for (int i = 0; i < n; i++) { answer[i] = (int)left; left *= nums[i]; }
        long right = 1;
        for (int i = n - 1; i >= 0; i--) { answer[i] = (int)(answer[i] * right); right *= nums[i]; }
        return Case("Large input: multiplying everything else for every index is too slow", answer, nums);
    }

    static TestCase SubarraySum(int n, int k)
    {
        var random = new Random(14);
        var nums = Enumerable.Range(0, n).Select(_ => random.Next(-10, 11)).ToArray();
        var seen = new Dictionary<int, int> { [0] = 1 };
        long count = 0;
        int sum = 0;
        foreach (var x in nums)
        {
            sum += x;
            count += seen.GetValueOrDefault(sum - k);
            seen[sum] = seen.GetValueOrDefault(sum) + 1;
        }
        return Case("Large input: trying every start and end is too slow", checked((int)count), nums, k);
    }

    // Walking to the last node for each step is O(n²).
    static TestCase Reorder(int n)
    {
        var nums = Enumerable.Range(1, n).ToArray();
        var expected = new int[n];
        for (int i = 0, lo = 0, hi = n - 1; i < n; i++) expected[i] = nums[i % 2 == 0 ? lo++ : hi--];
        return Case("Large input: walking to the end for each step is too slow", expected, nums);
    }

    // A long chain of single nodes with a full tree at its end: measuring the height again at each chain node walks the
    // whole tree every time. The longest path goes from the top of the chain to a leaf.
    static TestCase Diameter(int chain, int levels)
    {
        var tree = new List<int?>();
        for (int i = 0; i < chain; i++) { tree.Add(i % 100); if (i > 0) tree.Add(null); }
        tree.Add(0);
        tree.Add(null);
        tree.AddRange(Enumerable.Range(1, (1 << levels) - 2).Select(i => (int?)(i % 100)));
        return Case("Large input: measuring the height again at every node is too slow", chain + levels - 1, tree);
    }

    // A full search tree of 3, 6, 9, …: searching it again for each next number is too slow.
    static TestCase KthSmallest(int levels)
    {
        int n = (1 << levels) - 1, k = n / 2;
        // Level by level, each row's values are evenly spaced.
        var tree = Enumerable.Range(0, levels).SelectMany(level =>
        {
            int step = 1 << (levels - level);
            return Enumerable.Range(0, 1 << level).Select(i => 3 * (step / 2 + i * step));
        }).ToArray();
        return Case("Large input: searching the whole tree for each next number is too slow", 3 * k, tree, k);
    }

    // Deeply nested, so removing one innermost pair per pass ("()" → "") takes n passes.
    static TestCase Parentheses(int n)
    {
        var s = new char[2 * n];
        for (int i = 0; i < n; i++)
        {
            s[i] = "([{"[i % 3];
            s[2 * n - 1 - i] = ")]}"[i % 3];
        }
        return Case("Large input: removing one pair per pass is too slow", true, new string(s));
    }

    // n pushes, then getMin and pop in turn: scanning the stack for each getMin is O(n²).
    static TestCase MinStack(int n)
    {
        var random = new Random(17);
        var ops = new List<string>();
        var values = new List<int>();
        var mins = new Stack<int>();
        var answers = new List<int>();
        for (int i = 0; i < n; i++)
        {
            int v = random.Next(-1_000_000, 1_000_001);
            ops.Add("push"); values.Add(v);
            mins.Push(mins.Count == 0 ? v : Math.Min(v, mins.Peek()));
        }
        for (int i = 0; i < n; i++)
        {
            ops.Add("getMin"); values.Add(0); answers.Add(mins.Peek());
            ops.Add("pop"); values.Add(0); mins.Pop();
        }
        return Case("Large input: scanning the stack for each getMin is too slow", answers, ops, values);
    }

    static TestCase Rpn(int n)
    {
        var tokens = new List<string> { "1" };
        for (int i = 0; i < n; i++) tokens.AddRange(["1", "+"]);
        return Case("Large input: a long chain of additions", n + 1, tokens);
    }

    // Falling all the way, then one warm day at the end: checking every later day is O(n²).
    static TestCase Temperatures(int n)
    {
        var temps = Enumerable.Range(0, n).Select(i => n - i).Append(n + 1).ToArray();
        var expected = Enumerable.Range(0, n).Select(i => n - i).Append(0).ToArray();
        return Case("Large input: checking every later day is too slow", expected, temps);
    }

    static TestCase Koko(int n)
    {
        var random = new Random(16);
        var piles = Enumerable.Range(0, n).Select(_ => random.Next(1, 1_000_000_001)).ToArray();
        int h = n + n / 2;
        long Hours(int speed) => piles.Sum(p => (p + (long)speed - 1) / speed);
        int low = 1, high = piles.Max();
        while (low < high)
        {
            int speed = low + (high - low) / 2;
            if (Hours(speed) <= h) high = speed;
            else low = speed + 1;
        }
        return Case("Large input: trying every speed is too slow", low, piles, h);
    }

    static TestCase Contiguous(int n)
    {
        var random = new Random(15);
        var nums = Enumerable.Range(0, n).Select(_ => random.Next(2)).ToArray();
        var first = new Dictionary<int, int> { [0] = -1 };
        int balance = 0, best = 0;
        for (int i = 0; i < n; i++)
        {
            balance += nums[i] == 1 ? 1 : -1;
            if (first.TryGetValue(balance, out int j)) best = Math.Max(best, i - j);
            else first[balance] = i;
        }
        return Case("Large input: counting every run is too slow", best, nums);
    }

    static TestCase Anagram(int n)
    {
        var s = string.Create(n, 0, (span, _) => { for (int i = 0; i < span.Length; i++) span[i] = (char)('a' + i % 26); });
        var t = s.ToCharArray();
        Array.Reverse(t);
        return Case("Large input", true, s, new string(t));
    }

    static TestCase Group(int pairs)
    {
        var words = new List<string>();
        var expected = new List<string[]>();
        for (int a = 0; a < 26; a++)
        for (int b = a + 1; b < 26; b++)
        for (int c = b + 1; c < 26; c++)
        for (int d = c + 1; d < 26; d++)
        {
            if (expected.Count == pairs) break;
            var chars = new[] { (char)('a' + a), (char)('a' + b), (char)('a' + c), (char)('a' + d) };
            var word = new string(chars);
            Array.Reverse(chars);
            expected.Add([word, new string(chars)]);
        }
        words.AddRange(expected.Select(p => p[0]));
        words.AddRange(expected.Select(p => p[1]));
        return Case("Many groups: comparing every pair is too slow", expected, words);
    }

    static TestCase LongRun(int n)
    {
        var nums = Enumerable.Range(0, n).ToArray();
        new Random(42).Shuffle(nums);
        return Case("One long run: counting from every number is too slow", n, nums);
    }

    static TestCase Duplicates(int n)
    {
        var nums = Enumerable.Repeat(1, n).Concat(Enumerable.Range(2, n - 1)).ToArray();
        return Case("Many copies of the start: counting each copy is too slow", n, nums);
    }
}
