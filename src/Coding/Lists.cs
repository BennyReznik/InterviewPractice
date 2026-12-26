using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Practice;

/// <summary>
/// Linked list problems use ListNode, as on LeetCode. It is compiled with every solution, so it lives in the
/// solution's assembly; tests write a list as an array, such as [1, 2, 3], and these turn one into the other.
/// </summary>
public static class Lists
{
    public const string Source = """
        public class ListNode
        {
            public int val;
            public ListNode next;
            public ListNode(int val = 0, ListNode next = null)
            {
                this.val = val;
                this.next = next;
            }
        }
        """;

    // A returned list longer than this has a cycle: no test builds one nearly this long.
    const int MaxNodes = 2_000_000;

    public static bool IsList(Type type) => type.Name == "ListNode" && type.GetField("next") is not null;

    /// <summary>[1, 2, 3] becomes 1 → 2 → 3; [] and null become null.</summary>
    public static object? FromJson(JsonNode? node, Type type)
    {
        var values = node?.Deserialize<int[]>() ?? [];
        object? head = null;
        for (int i = values.Length - 1; i >= 0; i--)
            head = Activator.CreateInstance(type, values[i], head);
        return head;
    }

    /// <summary>Links the last node back to the node at index pos, as LeetCode's cycle problems do. -1: no cycle.</summary>
    public static void LinkTail(object? head, int pos)
    {
        if (head is null || pos < 0) return;
        var next = head.GetType().GetField("next")!;
        object? target = null, node = head;
        for (int i = 0; ; i++)
        {
            if (i == pos) target = node;
            var after = next.GetValue(node);
            if (after is null) break;
            node = after;
        }
        next.SetValue(node, target);
    }

    public static JsonNode ToJson(object? head)
    {
        var array = new JsonArray();
        if (head is null) return array;
        var (val, next) = Fields(head.GetType());
        for (var node = head; node is not null; node = next.GetValue(node))
        {
            if (array.Count == MaxNodes) throw new InvalidOperationException("The list you returned never ends: some node's next points back to an earlier node.");
            array.Add((int)val.GetValue(node)!);
        }
        return array;
    }

    /// <summary>"1 → 2 → 3" for the debugger, and where a cycle goes back to.</summary>
    public static string Describe(object head, int maxItems)
    {
        var (val, next) = Fields(head.GetType());
        return Describe(head, node => Convert.ToString(val.GetValue(node))!, next.GetValue, maxItems);
    }

    public static string Describe(object head, Func<object, string> val, Func<object, object?> next, int maxItems)
    {
        var seen = new Dictionary<object, int>(ReferenceEqualityComparer.Instance);
        var parts = new List<string>();
        for (object? node = head; node is not null; node = next(node))
        {
            if (seen.TryGetValue(node, out int index)) { parts.Add($"(back to node {index})"); break; }
            if (parts.Count == maxItems) { parts.Add("…"); break; }
            seen[node] = parts.Count;
            parts.Add(val(node));
        }
        return string.Join(" → ", parts);
    }

    static (FieldInfo Val, FieldInfo Next) Fields(Type type) => (type.GetField("val")!, type.GetField("next")!);
}
