using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Practice;

/// <summary>What Settings saved about Telegram, in work/telegram.json. Code: waits for your first message to the bot. Chat:
/// where to write, once that came. Time: "21:00". LastSent: the newest day that was sent, or that's too old to send.
/// ServiceUrl, ServiceKey: the summary service sends it instead of this app, with its own bot. Linked: you pressed Start there.</summary>
public record TelegramSettings(string? Token = null, string? Bot = null, string? Code = null, long? Chat = null, string? ChatName = null,
    string Time = "21:00", string? TimeZone = null, bool On = true, DateOnly? LastSent = null,
    string? ServiceUrl = null, string? ServiceKey = null, bool Linked = false)
{
    [JsonIgnore] public bool UsesService => ServiceKey is not null;
    [JsonIgnore] public bool Connected => UsesService ? Linked : Chat is not null;
}

public record TelegramToken(string? Token);
public record TelegramSchedule(string? Time, string? TimeZone, bool On);
public record AdviceInput(string? Text, string? Agent);

/// <summary>
/// Sends the daily summary to your Telegram at the time you chose, in one of two ways. With the summary service
/// (SummaryService) the app uploads the messages of the next days, and the service sends them, also while the app isn't
/// running. With your own bot the app sends them itself; if it wasn't running then, it does when it starts. A bot can't write to you first, and never sees your phone number: you send it a code, and the message
/// with the code tells which chat is yours.
/// </summary>
public class SummarySender(WorkStore store, TelegramApi api, ILogger<SummarySender> log, SummaryService service) : BackgroundService
{
    const int DaysAhead = 7;
    string? uploaded; // what the service has, so the same isn't uploaded again
    DateTime nextUpload;
    readonly SemaphoreSlim gate = new(1, 1); // one change or sending at a time
    DateTime retryAt;
    string? error;

    string SettingsPath => Path.Combine(store.Root, "telegram.json");
    TelegramSettings Load() => File.Exists(SettingsPath)
        ? JsonSerializer.Deserialize<TelegramSettings>(File.ReadAllText(SettingsPath), Problems.Json) ?? new() : new();
    void Save(TelegramSettings s) => WorkStore.Write(SettingsPath, JsonSerializer.Serialize(s, WorkStore.Pretty));

    /// <summary>For the page. The token and the key stay here: the page only learns that there is one.</summary>
    public object State()
    {
        var s = Load();
        var link = s.Code is null ? null : $"https://t.me/{s.Bot}?start={s.Code}";
        return new
        {
            s.Bot, s.Connected, Service = s.UsesService, s.ChatName, s.Code, Link = link, Qr = link is null || link.Length > QrCode.MaxLength ? null : new { QrCode.Size, Path = QrCode.Path(link) },
            s.Time, s.On, s.LastSent, Error = error
        };
    }

    async Task<string?> Locked(Func<Task<string?>> action)
    {
        await gate.WaitAsync();
        try { return await action(); }
        catch (NotConnectedException e) { Forget(e.Message); return null; } // the page shows the reason with the new state
        catch (TelegramException e) { return e.Message; }
        finally { gate.Release(); }
    }

    void Forget(string? why)
    {
        var s = Load();
        Save(new() { Time = s.Time, TimeZone = s.TimeZone, On = s.On });
        error = why;
        uploaded = null;
        retryAt = nextUpload = default;
        log.LogInformation("Telegram: disconnected");
    }

    /// <summary>Step 1, with your own bot: checks the token by asking Telegram which bot it belongs to. Returns what went wrong, or null.</summary>
    public Task<string?> ConnectAsync(string? token) => Locked(async () =>
    {
        token = (token ?? "").Trim();
        if (!Regex.IsMatch(token, @"^\d{3,20}:[A-Za-z0-9_-]{20,100}$")) return "That isn't a bot token. It looks like 123456789:ABCdef…";
        var bot = await api.CallAsync(token, "getMe", new { });
        Save(Load() with { ServiceUrl = null, ServiceKey = null, Linked = false, Token = token, Bot = bot["username"]!.GetValue<string>(), Code = RandomNumberGenerator.GetHexString(8, lowercase: true), Chat = null, ChatName = null });
        error = null;
        log.LogInformation("Telegram: a bot was added");
        return null;
    });

    /// <summary>Step 2: looks for your message with the code. It comes from the chat to write to.</summary>
    public Task<string?> CheckAsync() => Locked(async () =>
    {
        var s = Load();
        if (s is { UsesService: true, Code: not null }) return await CheckServiceAsync(s);
        if (s is not { Token: { } token, Code: { } code }) return null;
        var updates = await api.CallAsync(token, "getUpdates", new { timeout = 0, allowed_updates = new[] { "message" } });
        foreach (var update in updates.AsArray())
        {
            var message = update?["message"];
            var chat = message?["chat"];
            // The link sends "/start code"; typing only the code works too, for when Telegram is on your phone.
            if (message?["text"]?.GetValue<string>().Trim().ToLowerInvariant() is not { } text || (text != code && text != $"/start {code}")) continue;
            if (chat?["type"]?.GetValue<string>() != "private") continue; // not in a group, where others would read it
            Save(WithoutOld(s with { Chat = chat["id"]!.GetValue<long>(), ChatName = chat["first_name"]?.GetValue<string>(), Code = null }));
            log.LogInformation("Telegram: connected");
            // Asking for the updates after this one tells Telegram the earlier ones were read.
            await api.CallAsync(token, "getUpdates", new { offset = update!["update_id"]!.GetValue<long>() + 1, timeout = 0 });
            await SendTextAsync(Load(), $"Connected to InterviewPractice. Your daily summary will come here at {s.Time}.");
            return null;
        }
        return null;
    });

    /// <summary>The time, the time zone and whether to send at all. Only later summaries are sent, not one whose time has passed.</summary>
    public Task<string?> ScheduleAsync(TelegramSchedule input) => Locked(async () =>
    {
        if (!TimeOnly.TryParseExact(input.Time, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
            return "Choose a time, such as 21:00.";
        Save(WithoutOld(Load() with { Time = input.Time!, TimeZone = input.TimeZone, On = input.On }));
        error = null;
        retryAt = default;
        if (Load().UsesService) await UploadAsync(DateTime.UtcNow, now: true);
        return null;
    });

    public Task<string?> DisconnectAsync() => Locked(async () =>
    {
        var s = Load();
        string? why = null;
        if (s.UsesService)
            try { await ServiceAsync(s, HttpMethod.Delete, "/me"); }
            catch (NotConnectedException) { } // it was already forgotten there
            catch (TelegramException) when (s.Linked) { why = "Disconnected here, but the summary service couldn't be told. Send /stop to the bot in Telegram, so nothing more comes."; }
            catch (TelegramException) { } // nobody pressed Start, so the service deletes it by itself
        Forget(why);
        return null;
    });

    /// <summary>With the summary service: gets a key for this app, and a code that links your chat to it when you press Start.</summary>
    public Task<string?> ConnectServiceAsync() => Locked(async () =>
    {
        var s = Load();
        if (s.Bot is not null) return "Disconnect the other bot first.";
        var answer = await service.CallAsync(service.Address, null, HttpMethod.Post, "/connect");
        if (answer["key"]?.GetValue<string>() is not { } key || answer["code"]?.GetValue<string>() is not { } code || answer["bot"]?.GetValue<string>() is not { } bot)
            return "The summary service gave an unexpected answer. Try again later.";
        Save(s with { Bot = bot, Code = code, ServiceUrl = service.Address, ServiceKey = key });
        error = null;
        log.LogInformation("Summary service: waiting for Start in Telegram");
        return null;
    });

    Task<JsonObject> ServiceAsync(TelegramSettings s, HttpMethod method, string path, object? body = null) =>
        service.CallAsync(s.ServiceUrl!, s.ServiceKey, method, path, body);

    async Task<string?> CheckServiceAsync(TelegramSettings s)
    {
        if ((await ServiceAsync(s, HttpMethod.Get, "/state"))["connected"]?.GetValue<bool>() != true) return null;
        Save(WithoutOld(s with { Code = null, Linked = true }));
        log.LogInformation("Summary service: connected");
        await UploadAsync(DateTime.UtcNow, now: true);
        return null;
    }

    /// <summary>Gives the service the messages to come: today's as it is now, and the next days as they'd be without more
    /// practice. The newest one whose time has passed is included too, in case the service never got it; it doesn't send
    /// a day twice. Only when something changed, and at most every 2 minutes unless now is set.</summary>
    async Task UploadAsync(DateTime time, bool now = false)
    {
        if (!now && (time < nextUpload || time < retryAt)) return;
        nextUpload = time.AddMinutes(2);
        var s = Load();
        if (s is not { UsesService: true, Connected: true }) return;
        var first = NewestDay(s, time);
        if (first <= s.LastSent) first = s.LastSent.Value.AddDays(1);
        var days = !s.On ? [] : Enumerable.Range(0, DaysAhead).Select(i => first.AddDays(i)).Select(day => new ServiceDay(day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            new DateTimeOffset(SendingTime(s, day)).ToUnixTimeMilliseconds(), Parts(DailySummary.Message(ForMessage(day))))).ToList();
        var text = JsonSerializer.Serialize(days);
        if (text == uploaded) return;
        try
        {
            await ServiceAsync(s, HttpMethod.Put, "/days", new { days });
            uploaded = text;
            error = null;
            log.LogInformation("Summary service: uploaded the messages of {Count} days", days.Count);
        }
        catch (NotConnectedException e) { Forget(e.Message); }
        catch (TelegramException e)
        {
            error = e.Message;
            retryAt = time.AddMinutes(5);
            log.LogWarning("Summary service: the messages weren't uploaded; trying again in 5 minutes. {Reason}", e.Message);
        }
    }

    /// <summary>Today's summary so far, now. The one at the usual time still comes.</summary>
    public Task<string?> SendNowAsync() => Locked(async () =>
    {
        var s = Load();
        if (!s.Connected) return "Connect Telegram first.";
        var today = DailySummary.DayOf(DateTime.UtcNow, DailySummary.Zone(s.TimeZone));
        await SendTextAsync(s, DailySummary.Message(ForMessage(today)));
        return null;
    });

    static TelegramSettings WithoutOld(TelegramSettings s) => s with { LastSent = NewestDay(s, DateTime.UtcNow) };

    static DateTime SendingTime(TelegramSettings s, DateOnly day) =>
        DailySummary.Moment(day, TimeOnly.ParseExact(s.Time, "HH:mm", CultureInfo.InvariantCulture), DailySummary.Zone(s.TimeZone));

    /// <summary>The newest day whose sending time has come.</summary>
    static DateOnly NewestDay(TelegramSettings s, DateTime now)
    {
        var today = DailySummary.DayOf(now, DailySummary.Zone(s.TimeZone));
        return now >= SendingTime(s, today) ? today : today.AddDays(-1);
    }

    /// <summary>What the message of a day holds: from the sending time the day before until this day's, so practice late in
    /// the evening is in the next one.</summary>
    public DaySummary ForMessage(DateOnly day)
    {
        var s = Load();
        return DailySummary.Build(store, day, SendingTime(s, day.AddDays(-1)), SendingTime(s, day), DailySummary.Zone(s.TimeZone));
    }

    /// <summary>Sends the newest summary if its time has come and it wasn't sent. Returns whether it did.</summary>
    public async Task<bool> SendDueAsync(DateTime now)
    {
        if (now < retryAt) return false;
        await gate.WaitAsync();
        try
        {
            var s = Load();
            if (s.UsesService)
            {
                await UploadAsync(now);
                return false;
            }
            if (s is not { On: true, Chat: not null }) return false;
            var day = NewestDay(s, now);
            if (s.LastSent >= day) return false;
            await SendTextAsync(s, DailySummary.Message(ForMessage(day)));
            Save(s with { LastSent = day });
            error = null;
            log.LogInformation("Telegram: sent the summary of {Day}", day.ToString("yyyy-MM-dd"));
            return true;
        }
        catch (TelegramException e)
        {
            error = e.Message;
            retryAt = now.AddMinutes(5);
            log.LogWarning("Telegram: the summary wasn't sent; trying again in 5 minutes. {Reason}", e.Message);
            return false;
        }
        finally { gate.Release(); }
    }

    /// <summary>Saves an AI's advice for a day. Before the summary is sent it becomes part of it; after that it's sent on its own.</summary>
    public Task<string?> SaveAdviceAsync(DateOnly day, AdviceInput input) => Locked(async () =>
    {
        var text = (input.Text ?? "").Trim();
        if (text.Length is 0 or > Advice.MaxLength) return $"Write advice of up to {Advice.MaxLength:N0} characters.";
        var advice = new Advice(text, DateTime.UtcNow, input.Agent);
        store.SaveAdvice(day, advice);
        log.LogInformation("Advice saved for {Day}", day.ToString("yyyy-MM-dd"));
        var s = Load();
        if (s is { On: true, UsesService: true, Connected: true })
        {
            var sent = (await ServiceAsync(s, HttpMethod.Get, "/state"))["lastSent"]?.GetValue<string>();
            if (sent != day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)) await UploadAsync(DateTime.UtcNow, now: true);
            else await SendTextAsync(s, DailySummary.AdviceMessage(advice));
        }
        else if (s is { On: true, Chat: not null } && s.LastSent == day) await SendTextAsync(s, DailySummary.AdviceMessage(advice));
        return null;
    });

    /// <summary>Sends a message, in parts between lines when it's longer than Telegram allows.</summary>
    async Task SendTextAsync(TelegramSettings s, string html)
    {
        if (s.UsesService)
        {
            await ServiceAsync(s, HttpMethod.Post, "/send", new { parts = Parts(html) });
            return;
        }
        foreach (var part in Parts(html))
            await api.CallAsync(s.Token!, "sendMessage", new { chat_id = s.Chat, text = part, parse_mode = "HTML", link_preview_options = new { is_disabled = true } });
    }

    public static List<string> Parts(string text, int max = 4_000)
    {
        var parts = new List<string> { "" };
        foreach (var line in text.Split('\n'))
        {
            if (parts[^1].Length + line.Length + 1 > max && parts[^1] != "") parts.Add("");
            parts[^1] += parts[^1] == "" ? line : "\n" + line;
        }
        return parts.Where(p => p.Trim() != "").ToList();
    }

    protected override async Task ExecuteAsync(CancellationToken stopping)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(20));
        try
        {
            do
            {
                try { await SendDueAsync(DateTime.UtcNow); }
                catch (Exception e) when (e is IOException or JsonException or FormatException or UnauthorizedAccessException)
                {
                    log.LogWarning(e, "The daily summary couldn't be made"); // for example a file you're editing by hand
                    retryAt = DateTime.UtcNow.AddMinutes(5);
                }
            } while (await timer.WaitForNextTickAsync(stopping));
        }
        catch (OperationCanceledException) { }
    }
}
