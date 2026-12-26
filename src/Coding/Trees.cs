using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Practice;

/// <summary>How to read a tree node, in C# or JavaScript.</summary>
public record TreeFields(Func<object, string> Val, Func<object, object?> Left, Func<object, object?> Right);

/// <summary>
/// Tree problems use TreeNode, as on LeetCode. It is compiled with every solution, like ListNode. Tests write a tree
/// level by level, with null where a child is missing: [3, 9, 20, null, null, 15, 7]. A missing node's own children
/// aren't written, and neither are the nulls at the end.
/// </summary>
public static class Trees
{
    public const string Source = """
        public class TreeNode
        {
            public int val;
            public TreeNode left;
            public TreeNode right;
            public TreeNode(int val = 0, TreeNode left = null, TreeNode right = null)
            {
                this.val = val;
                this.left = left;
                this.right = right;
            }
        }
        """;

    public static bool IsTree(Type type) => type.Name == "TreeNode" && type.GetField("left") is not null && type.GetField("right") is not null;

    /// <summary>The root of the tree written as [3, 9, 20, null, null, 15, 7]; [] and null become null.</summary>
    public static object? FromJson(JsonNode? node, Type type)
    {
        var values = node?.Deserialize<int?[]>() ?? [];
        if (values.Length == 0 || values[0] is null) return null;
        var (_, left, right) = Fields(type);
        var constructor = type.GetConstructors().Single(c => c.GetParameters().Length == 3); // looked up once: a test can have a million nodes
        object New(int value) => constructor.Invoke([value, null, null]);
        var root = New(values[0]!.Value);
        var parents = new Queue<object>([root]);
        int i = 1;
        while (i < values.Length)
        {
            // Values left over with no node to hang them on: not a tree in this form.
            if (!parents.TryDequeue(out var parent)) throw new JsonException();
            foreach (var side in new[] { left, right })
            {
                if (i < values.Length && values[i++] is { } value)
                {
                    var child = New(value);
                    side.SetValue(parent, child);
                    parents.Enqueue(child);
                }
            }
        }
        return root;
    }

    public static JsonNode ToJson(object? root)
    {
        if (root is null) return new JsonArray();
        var (values, _) = Levels(root, FieldsOf(root), int.MaxValue, value =>
            throw new InvalidOperationException($"What you returned isn't a tree: the node {value} can be reached in two ways."));
        return new JsonArray(values.Select(v => v is null ? null : (JsonNode?)JsonValue.Create(int.Parse(v))).ToArray());
    }

    /// <summary>"tree [3, 9, 20, null, null, 15, 7]" for the debugger; the page draws it (sim.js). In the middle of a swap
    /// a node can hang in two places, and shows in both. If the nodes loop, maxItems ends it.</summary>
    public static string Describe(object root, int maxItems) => Describe(root, FieldsOf(root), maxItems);

    public static string Describe(object root, TreeFields fields, int maxItems)
    {
        var (values, more) = Levels(root, fields, maxItems);
        var text = string.Join(", ", values.Select(v => v ?? "null"));
        return $"tree [{text}{(more ? ", …" : "")}]";
    }

    /// <summary>One node on its own, for a collection of nodes such as a queue: its value.</summary>
    public static string DescribeNode(object node) => Convert.ToString(Fields(node.GetType()).Val.GetValue(node))!;

    // Level by level, without the nulls at the end. More: maxItems cut it short. onRepeat gets the value of a node reached again.
    static (List<string?> Values, bool More) Levels(object root, TreeFields fields, int maxItems, Action<string>? onRepeat = null)
    {
        var values = new List<string?>();
        var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
        var waiting = new Queue<object?>([root]);
        while (waiting.Count > 0 && values.Count < maxItems)
        {
            var node = waiting.Dequeue();
            if (node is null) { values.Add(null); continue; }
            var value = fields.Val(node);
            if (onRepeat is not null && !seen.Add(node)) onRepeat(value);
            values.Add(value);
            waiting.Enqueue(fields.Left(node));
            waiting.Enqueue(fields.Right(node));
        }
        while (values.Count > 0 && values[^1] is null) values.RemoveAt(values.Count - 1);
        return (values, waiting.Any(n => n is not null));
    }

    static TreeFields FieldsOf(object node)
    {
        var (val, left, right) = Fields(node.GetType());
        return new(n => Convert.ToString(val.GetValue(n))!, left.GetValue, right.GetValue);
    }

    static (FieldInfo Val, FieldInfo Left, FieldInfo Right) Fields(Type type) => (type.GetField("val")!, type.GetField("left")!, type.GetField("right")!);
}
