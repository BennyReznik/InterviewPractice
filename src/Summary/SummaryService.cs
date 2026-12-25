using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Practice;

/// <summary>A message for the service to send at a time (milliseconds since 1970, UTC).</summary>
public record ServiceDay(string Day, long SendAt, List<string> Parts);

/// <summary>The service doesn't know this app's key: the code ran out, or you stopped it in Telegram.</summary>
public class NotConnectedException(string message) : TelegramException(message);

/// <summary>
/// The summary service: a Cloudflare Worker (the cloudflare/ folder) with one Telegram bot for everyone. It keeps the
/// messages to come and sends them, also while this computer is off. The key it gave this app writes only to your chat;
/// it's never logged, and never part of an error.
/// </summary>
public class SummaryService(string? address = null) : IDisposable
{
    // No redirects, as the key would go along to another address.
    readonly HttpClient http = new(new SocketsHttpHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(20) };

    /// <summary>Where new connections go. SUMMARY_SERVICE replaces it, for a service of your own.</summary>
    public string Address { get; } = Valid(address) ?? "https://interview-practice-messages.interview-practice-messages.workers.dev";

    /// <summary>The address as it's used, or null when it isn't one. Only https, except on this computer.</summary>
    public static string? Valid(string? text) =>
        Uri.TryCreate((text ?? "").Trim(), UriKind.Absolute, out var uri) && (uri.Scheme == "https" || (uri.Scheme == "http" && uri.IsLoopback)) && uri.UserInfo == ""
            ? uri.GetLeftPart(UriPartial.Authority) : null;

    public async Task<JsonObject> CallAsync(string address, string? key, HttpMethod method, string path, object? body = null)
    {
        try
        {
            using var request = new HttpRequestMessage(method, address + path) { Content = body is null ? null : JsonContent.Create(body, options: Problems.Json) };
            if (key is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
            using var response = await http.SendAsync(request);
            var answer = JsonNode.Parse(await response.Content.ReadAsStringAsync()) as JsonObject;
            if (response.IsSuccessStatusCode && answer is not null) return answer;
            var why = answer?["error"] is JsonValue v && v.TryGetValue<string>(out var text) ? text : "The summary service gave an unexpected answer. Try again later.";
            throw response.StatusCode == HttpStatusCode.Unauthorized ? new NotConnectedException(why) : new TelegramException(why);
        }
        catch (HttpRequestException e) when (e.InnerException is System.Security.Authentication.AuthenticationException)
        {
            throw new TelegramException("The connection to the summary service isn't trusted. An antivirus or a company network may be re-signing it; the README says what to do.");
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            throw new TelegramException("The summary service couldn't be reached. Check the internet connection.");
        }
        catch (JsonException) { throw new TelegramException("The summary service gave an unexpected answer. Try again later."); }
    }

    public void Dispose() => http.Dispose();
}
