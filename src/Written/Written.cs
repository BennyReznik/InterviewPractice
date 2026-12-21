using System.Text.Json;

namespace Practice;

/// <summary>A question answered in words, such as an AI question: no code or tests, just your answer,
/// key points to compare it with, and a review by the AI tutor.</summary>
public record WrittenItem(int Id, string Group, string Question, List<string> Points);

/// <summary>One set of written questions, from questions/{track}.json. Diagram: each answer also has a
/// drag-and-drop diagram, as in system design interviews.</summary>
public record WrittenTrack(string Track, string Title, string Intro, List<WrittenItem> Items, bool Diagram = false);

/// <summary>A high-level diagram: boxes (with a type such as service or database) and arrows between them.</summary>
public record DiagramNode(string Id, string Type, string Label, double X, double Y);
public record DiagramEdge(string From, string To, string Label);
public record Diagram(List<DiagramNode> Nodes, List<DiagramEdge> Edges);

/// <summary>Your saved answer. Revision protects against two tabs overwriting each other.</summary>
public record WrittenWork(string Answer, int Revision, Diagram? Diagram = null);

/// <summary>An answer you had before you chose "Answer again". At: when you last saved it. Feedback: the tutor's review of it.</summary>
public record EarlierAnswer(string Answer, DateTime At, Diagram? Diagram = null, Feedback? Feedback = null);

public static class Written
{
    public const int MaxAnswer = 20_000;
    public static readonly string[] NodeTypes = ["client", "service", "database", "cache", "queue", "storage", "external", "balancer", "note"];

    /// <summary>Null if the diagram is fine, otherwise what's wrong with it.</summary>
    public static string? CheckDiagram(Diagram? d)
    {
        if (d is null) return null;
        if (d.Nodes.Count > 100 || d.Edges.Count > 200) return "The diagram is too big.";
        var ids = d.Nodes.Select(n => n.Id).ToHashSet();
        if (ids.Count != d.Nodes.Count) return "Two boxes have the same id.";
        if (d.Nodes.Any(n => !NodeTypes.Contains(n.Type) || n.Label.Length > 80 || n.Id.Length > 40 || !double.IsFinite(n.X) || !double.IsFinite(n.Y)))
            return "A box in the diagram isn't valid.";
        if (d.Edges.Any(e => !ids.Contains(e.From) || !ids.Contains(e.To) || e.Label.Length > 80))
            return "An arrow in the diagram isn't valid.";
        return null;
    }

    /// <summary>The diagram as lines of text, such as "API (service) → Orders (database): writes", for reviews.</summary>
    public static List<string> Describe(Diagram? d)
    {
        if (d is null) return [];
        var byId = d.Nodes.ToDictionary(n => n.Id);
        string Name(string id) => $"{byId[id].Label} ({byId[id].Type})";
        var connected = d.Edges.SelectMany(e => new[] { e.From, e.To }).ToHashSet();
        return d.Edges.Select(e => $"{Name(e.From)} → {Name(e.To)}" + (e.Label != "" ? $": {e.Label}" : ""))
            .Concat(d.Nodes.Where(n => !connected.Contains(n.Id)).Select(n => $"{Name(n.Id)}, not connected"))
            .ToList();
    }

    public static Dictionary<string, WrittenTrack> Load()
    {
        var dir = Path.Combine(AppContext.BaseDirectory, "questions");
        if (!Directory.Exists(dir)) return [];
        return Directory.GetFiles(dir, "*.json")
            .Select(f => JsonSerializer.Deserialize<WrittenTrack>(File.ReadAllText(f), Problems.Json)
                         ?? throw new InvalidDataException(f))
            .ToDictionary(t => t.Track);
    }
}
