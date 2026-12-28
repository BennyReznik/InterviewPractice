using System.Text.Json;
using System.Text.Json.Nodes;

namespace Practice;

/// <summary>One example: a message and the right answer. About: what makes it interesting, shown for hidden examples too,
/// whose text stays hidden. Hidden: only Submit uses it.</summary>
public record LabCase(string Id, string About, string Text, JsonNode Expected, bool Hidden = false);

/// <summary>
/// A lab of the AI engineer path: you write a prompt and the code around it, and a real model answers. Its answers vary, so
/// a lab has a score and a pass mark instead of tests that must all pass, and it isn't part of the review schedule.
/// MaxCalls: how often the code may call the model for one example.
/// </summary>
public record Lab(int Id, string Slug, string Title, string Lesson, string Description, int PassMark, int MaxCalls,
    List<string> Hints, List<LabCase> Cases, Project? Project = null)
{
    public string Key => $"{Id}-{Slug}";
    public string Starter { get; init; } = "";
}

/// <summary>What is saved for a lab: the code, and the newest result of Submit and the best one.</summary>
public record LabWork(string Code, int Revision, LabScore? Last = null, LabScore? Best = null);
public record LabScore(int Passed, int Total, string Model, DateTime At);
public record LabCode(string Code, int Revision);
public record LabRunInput(string Code, int Revision, string Model, bool Submit);

public static class Labs
{
    /// <summary>A lab is a folder in problems/labs: lab.json and the project's .cs files, as in a real-world task.</summary>
    public static Dictionary<int, Lab> Load()
    {
        var dir = Path.Combine(AppContext.BaseDirectory, "problems", "labs");
        return Directory.Exists(dir) ? Directory.GetDirectories(dir).Select(LoadOne).ToDictionary(l => l.Id) : [];
    }

    static Lab LoadOne(string folder)
    {
        string Read(string name) => File.ReadAllText(Path.Combine(folder, name)).ReplaceLineEndings("\n");
        var json = JsonNode.Parse(Read("lab.json"))!.AsObject();
        json.Remove("project", out var node);
        var names = node!.AsObject();
        List<string> List(string name) => names[name]!.AsArray().Select(n => n!.GetValue<string>()).ToList();
        var edit = names["edit"]!.GetValue<string>();
        return json.Deserialize<Lab>(Problems.Json)! with
        {
            Starter = Read(edit),
            Project = new(edit, List("files").Select(f => new ProjectFile(f, Read(f))).ToList(), Read(Project.TestsFile), List("keep"))
        };
    }
}
