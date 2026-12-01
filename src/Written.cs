using System.Text.Json;

namespace Practice;

/// <summary>A question answered in words, such as an AI question: no code or tests, just your answer,
/// key points to compare it with, and a review by the AI tutor.</summary>
public record WrittenItem(int Id, string Group, string Question, List<string> Points);

/// <summary>One set of written questions, from questions/{track}.json.</summary>
public record WrittenTrack(string Track, string Title, string Intro, List<WrittenItem> Items);

/// <summary>Your saved answer. Revision protects against two tabs overwriting each other.</summary>
public record WrittenWork(string Answer, int Revision);

public static class Written
{
    public const int MaxAnswer = 20_000;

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
