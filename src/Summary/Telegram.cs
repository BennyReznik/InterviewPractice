using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Practice;

/// <summary>Why Telegram refused, in its own words, or that it couldn't be reached. Never holds the token.</summary>
public class TelegramException(string message) : Exception(message);

/// <summary>
/// Telegram's Bot API (core.telegram.org/bots/api). Every call is an HTTPS POST to /bot{token}/{method} with JSON, and
/// answers {"ok": true, "result": …} or {"ok": false, "description": …}. The token is the bot's password: whoever has it
/// controls the bot, so it's never logged, and never part of an error.
/// </summary>
public class TelegramApi(string? address = null) : IDisposable
{
    // Not from the client factory: that one logs each address it calls, and Telegram's have the token in them.
    readonly HttpClient http = new() { Timeout = TimeSpan.FromSeconds(15) };
    readonly string address = (address ?? "https://api.telegram.org").TrimEnd('/');

    public async Task<JsonNode> CallAsync(string token, string method, object parameters)
    {
        JsonNode? answer;
        try
        {
            using var response = await http.PostAsJsonAsync($"{address}/bot{token}/{method}", parameters);
            answer = JsonNode.Parse(await response.Content.ReadAsStringAsync());
        }
        catch (HttpRequestException e) when (e.InnerException is System.Security.Authentication.AuthenticationException)
        {
            throw new TelegramException("The connection to Telegram isn't trusted. An antivirus or a company network may be re-signing it; the README says what to do.");
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException)
        {
            throw new TelegramException("Telegram couldn't be reached. Check the internet connection.");
        }
        if (answer?["ok"]?.GetValue<bool>() == true && answer["result"] is { } result) return result;
        throw new TelegramException(answer?["error_code"]?.GetValue<int>() switch
        {
            401 or 404 => "Telegram doesn't know this token. Copy it again from BotFather.",
            403 => "The bot can't write to you. Open it in Telegram and press Start, or connect again.",
            409 => "Another program is reading this bot's messages. Stop it, or make a bot only for this app.",
            _ => $"Telegram refused: {answer?["description"]?.GetValue<string>() ?? "no reason given"}"
        });
    }

    public void Dispose() => http.Dispose();
}
