using System.Text.Json.Nodes;

namespace Practice;

/// <summary>
/// A newer release than the one running: its version, its page, the zip for this computer if it has one, and that
/// zip's SHA-256 as GitHub lists it (lowercase hex). The in-app update needs the SHA-256 to check the download.
/// </summary>
public record NewVersion(string Version, string Url, string? Download, string? Sha256 = null);

/// <summary>
/// For the downloaded version: asks GitHub whether a newer release is out, so the page can say so: when the page
/// first asks, and again when it asks 6 hours or more after that, so an app left running still hears of a release.
/// Only GitHub's own address is asked, with nothing about you or your work. Offline or any error: no notice.
/// Builds that aren't releases (version 1.0.0, such as Docker and dotnet run) don't ask.
/// </summary>
public class Updates(HttpClient http, Version current, string rid, Func<DateTime>? clock = null)
{
    public static readonly TimeSpan CheckEvery = TimeSpan.FromHours(6);
    public const string LatestRelease = "https://api.github.com/repos/BennyReznik/InterviewPractice/releases/latest";
    public const string GitHub = "https://github.com/";
    public static readonly Version Unreleased = new(1, 0, 0);

    // For testing an update end to end: UPDATE_RELEASE_URL points at another release description (such as a local
    // file server), and its links may then be on that server. Unset, only GitHub is asked and trusted.
    static readonly string? TestRelease = Environment.GetEnvironmentVariable("UPDATE_RELEASE_URL");
    static string Trusted => TestRelease is { } url ? new Uri(url).GetLeftPart(UriPartial.Authority) + "/" : GitHub;

    readonly Lock gate = new();
    Task<NewVersion?>? check;
    DateTime askedAt;

    /// <summary>The newer release, or null. GitHub is asked the first time, then at most once every 6 hours.</summary>
    public Task<NewVersion?> CheckAsync()
    {
        var now = (clock ?? (() => DateTime.UtcNow))();
        lock (gate)
        {
            if (check is null || now - askedAt >= CheckEvery) (check, askedAt) = (AskAsync(), now);
            return check;
        }
    }

    async Task<NewVersion?> AskAsync()
    {
        if (Normal(current) <= Unreleased) return null;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, TestRelease ?? LatestRelease);
            request.Headers.UserAgent.ParseAdd($"InterviewPractice/{current.ToString(3)}");
            request.Headers.Accept.ParseAdd("application/vnd.github+json");
            using var response = await http.SendAsync(request);
            return response.IsSuccessStatusCode ? Newer(await response.Content.ReadAsStringAsync(), current, rid, Trusted) : null;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException) { return null; }
    }

    /// <summary>
    /// The release in GitHub's answer, if it's newer than current. Tags look like v1.3.0. Download is the release's
    /// InterviewPractice-{rid}.zip (rid is this program's platform, such as win-x64), or null if it has none. Sha256
    /// comes from that file's "digest" ("sha256:..."). Links must start with trusted (GitHub, unless testing).
    /// </summary>
    public static NewVersion? Newer(string releaseJson, Version current, string rid, string trusted = GitHub)
    {
        var release = JsonNode.Parse(releaseJson);
        var tag = release?["tag_name"]?.GetValue<string>();
        var url = release?["html_url"]?.GetValue<string>();
        if (tag is null || url is null || !url.StartsWith(trusted)) return null;
        if (!Version.TryParse(tag.TrimStart('v'), out var latest)) return null;
        if (Normal(latest) <= Normal(current)) return null;
        var zip = $"InterviewPractice-{rid}.zip";
        var asset = (release?["assets"] as JsonArray ?? []).FirstOrDefault(a =>
            a?["name"]?.GetValue<string>() == zip && a["browser_download_url"]?.GetValue<string>() is { } u && u.StartsWith(trusted));
        var download = asset?["browser_download_url"]?.GetValue<string>();
        var digest = asset?["digest"]?.GetValue<string>();
        var sha256 = digest is { Length: 71 } && digest.StartsWith("sha256:") && digest[7..].All(char.IsAsciiHexDigit)
            ? digest[7..].ToLowerInvariant() : null;
        return new NewVersion(Normal(latest).ToString(3), url, download, sha256);
    }

    // 1.3 and 1.3.0 are the same version; the fourth part (revision) isn't used.
    static Version Normal(Version v) => new(v.Major, v.Minor, Math.Max(v.Build, 0));
}
