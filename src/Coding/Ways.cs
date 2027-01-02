namespace Practice;

/// <summary>One way to solve a problem. File: its label in verify/, as in {id}.way-{label}.passed.cs; none for the
/// reference solution. Time and Space are written inside O( ). Better: what's slow about it, and what the next one
/// does instead (none for the last).</summary>
public record Way(string Name, string Time, string Space, string Idea, string? Better = null,
    [property: System.Text.Json.Serialization.JsonPropertyName("way")] string? File = null);

/// <summary>A way with its code in one language. Passes: false when Submit stops it, because it's too slow for the large inputs.
/// Full: as fast as the reference solution, or after it in the list, so opening it is seeing the solution and not only help.</summary>
public record WayWithCode(string Name, string Time, string Space, string Idea, string? Better, string Code, bool Passes, bool Reference, bool Full = false);

/// <summary>
/// The ways to solve a problem, from brute force to the best one ("solutions" in problems/{id}.json). Their code is in
/// verify/, where the checks run it, and is copied next to the app like the reference solution (see Simulation).
/// </summary>
public static class Ways
{
    /// <summary>In the problem's language. Empty for a real-world task, or when a file is missing.</summary>
    public static List<WayWithCode> Of(Problem p, string? folder = null)
    {
        var list = (p.Solutions ?? []).Select(w => With(p, w, folder ?? Simulation.Folder)).ToList();
        if (list.Count == 0 || list.Contains(null)) return [];
        var time = list.FirstOrDefault(w => w!.Reference)?.Time;
        return [.. list.Select((w, i) => w! with { Full = list.Take(i + 1).Any(x => x!.Time == time) })];
    }

    static WayWithCode? With(Problem p, Way w, string folder)
    {
        var extension = Languages.Extension(p.Lang);
        var label = w.File is null ? "reference" : "way-" + w.File;
        var file = new[] { "passed", "time-limit" }.Select(status => Path.Combine(folder, $"{p.Id}.{label}.{status}.{extension}")).FirstOrDefault(File.Exists);
        if (file is null) return null;
        var code = File.ReadAllText(file).ReplaceLineEndings("\n");
        if (w.File is null && p.Lang == Languages.CSharp) code = Simulation.Format(code);
        return new(w.Name, w.Time, w.Space, w.Idea, w.Better, code, file.Contains(".passed."), w.File is null);
    }
}
