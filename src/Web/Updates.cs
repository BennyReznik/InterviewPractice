using System.Text.Json.Nodes;

namespace Practice;

/// <summary>A newer release than the one running: its version, its page, and the zip for this computer if it has one.</summary>
public record NewVersion(string Version, string Url, string? Download);

/// <summary>
/// For the downloaded version: asks GitHub once per start whether a newer release is out, so the page can say so.
/// Only GitHub's own address is asked, with nothing about you or your work. Offline or any error: no notice.
/// Builds that aren't releases (version 1.0.0, such as Docker and dotnet run) don't ask.
/// </summary>
public class Updates(HttpClient http, Version current, string rid)
{
    public const string LatestRelease = "https://api.github.com/repos/BennyReznik/InterviewPractice/releases/latest";
    public static readonly Version Unreleased = new(1, 0, 0);

    Task<NewVersion?>? check;

    /// <summary>The newer release, or null. GitHub is asked only the first time.</summary>
    public Task<NewVersion?> CheckAsync() => check ??= AskAsync();

    async Task<NewVersion?> AskAsync()
    {
        if (Normal(current) <= Unreleased) return null;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, LatestRelease);
            request.Headers.UserAgent.ParseAdd($"InterviewPractice/{current.ToString(3)}");
            request.Headers.Accept.ParseAdd("application/vnd.github+json");
            using var response = await http.SendAsync(request);
            return response.IsSuccessStatusCode ? Newer(await response.Content.ReadAsStringAsync(), current, rid) : null;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException) { return null; }
    }

    /// <summary>
    /// The release in GitHub's answer, if it's newer than current. Tags look like v1.3.0. Download is the release's
    /// InterviewPractice-{rid}.zip (rid is this program's platform, such as win-x64), or null if it has none.
    /// </summary>
    public static NewVersion? Newer(string releaseJson, Version current, string rid)
    {
        var release = JsonNode.Parse(releaseJson);
        var tag = release?["tag_name"]?.GetValue<string>();
        var url = release?["html_url"]?.GetValue<string>();
        if (tag is null || url is null || !url.StartsWith("https://github.com/")) return null;
        if (!Version.TryParse(tag.TrimStart('v'), out var latest)) return null;
        if (Normal(latest) <= Normal(current)) return null;
        var zip = $"InterviewPractice-{rid}.zip";
        var download = (release?["assets"] as JsonArray ?? [])
            .Where(a => a?["name"]?.GetValue<string>() == zip)
            .Select(a => a?["browser_download_url"]?.GetValue<string>())
            .FirstOrDefault(u => u is not null && u.StartsWith("https://github.com/"));
        return new NewVersion(Normal(latest).ToString(3), url, download);
    }

    // 1.3 and 1.3.0 are the same version; the fourth part (revision) isn't used.
    static Version Normal(Version v) => new(v.Major, v.Minor, Math.Max(v.Build, 0));
}
