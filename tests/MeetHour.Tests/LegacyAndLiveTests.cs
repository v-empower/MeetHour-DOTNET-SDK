using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;

namespace MeetHour.Tests;

public class LegacyServiceTests
{
    [Fact]
    public async Task MHApiService_still_logs_in_and_calls_endpoints()
    {
        var handler = new MockHandler();
        handler.Respond(HttpStatusCode.OK, "{\"access_token\":\"AT\"}")
               .Respond(HttpStatusCode.OK, "{\"success\":true}");
        var service = new MHApiService(new HttpClient(handler));

        var login = await service.Login<Login>(new Login("cid", "secret", "password", "u@example.com", "pw"));
        await service.ViewMeeting<JsonElement>("AT", new ViewMeeting("MID"));

        Assert.Equal("AT", login.access_token);
        Assert.Equal("https://api.meethour.io/oauth/token", handler.Requests[0].Url);
        Assert.Equal("https://api.meethour.io/api/v1.2/meeting/viewmeeting", handler.Requests[1].Url);
        Assert.Equal("Bearer AT", handler.Requests[1].Authorization);
    }

    [Fact]
    public async Task WeeklyWeekDaysList_is_sent_as_an_array_and_wins_over_the_int()
    {
        var handler = new MockHandler();
        var service = new MHApiService(new HttpClient(handler));

        var schedule = new ScheduleMeeting("Weekly", "1234", "UTC", "24-12-2026", "10:00", "AM", 1, true, "Local", durationHr: 1, durationMin: 0, weeklyWeekDays: 3)
        {
            WeeklyWeekDaysList = new[] { 2, 4 },
        };
        await service.ScheduleMeeting<JsonElement>("t", schedule);
        var edit = new EditMeeting("MID") { WeeklyWeekDaysList = new[] { 6 } };
        await service.EditMeeting<JsonElement>("t", edit);

        var sentSchedule = JsonNode.Parse(handler.Requests[0].Body!)!["weeklyWeekDays"]!.AsArray();
        Assert.Equal(new[] { 2, 4 }, sentSchedule.Select(n => (int)n!).ToArray());
        Assert.Equal(6, (int)JsonNode.Parse(handler.Requests[1].Body!)!["weeklyWeekDays"]![0]!);

        // The new client sends the same body from Prepare().
        var (client, h2) = Clients.Create();
        await client.Meetings.ScheduleMeetingAsync(schedule.Prepare());
        Assert.Equal(2, JsonNode.Parse(h2.Requests[0].Body!)!["weeklyWeekDays"]!.AsArray().Count);
    }

    [Fact]
    public void WeeklyWeekDays_int_is_still_sent_when_no_list_is_set()
    {
        var schedule = new ScheduleMeeting("Weekly", "1234", "UTC", "24-12-2026", "10:00", "AM", 1, true, "Local", durationHr: 1, durationMin: 0, weeklyWeekDays: 3);
        var json = JsonSerializer.Serialize(schedule.Prepare());
        Assert.Equal(3, (int)JsonNode.Parse(json)!["weeklyWeekDays"]!);
    }

    [Fact]
    public async Task MHApiService_base_url_is_per_instance()
    {
        var handler = new MockHandler();
        var service = new MHApiService(new HttpClient(handler), "https://staging.example.com/", "v1.2");
        await service.UpcomingMeetings<JsonElement>("t", new UpcomingMeetings());
        Assert.Equal("https://staging.example.com/api/v1.2/meeting/upcomingmeetings", handler.Requests[0].Url);
    }

    [Fact]
    public void EditContact_sends_is_show_portal()
    {
        var body = JsonNode.Parse(JsonSerializer.Serialize(new EditContact("12", "IN", "a@example.com", "A", "B", true, "123").Prepare()))!.AsObject();
        Assert.True((bool)body["is_show_portal"]!);
        Assert.False(body.ContainsKey("isshowportal"));
        Assert.Equal("12", (string)body["contact_id"]!);
    }

    [Fact]
    public async Task ArchiveMeetings_sends_meeting_id_or_the_numeric_id()
    {
        var handler = new MockHandler();
        var service = new MHApiService(new HttpClient(handler));

        await service.ArchiveMeetings<JsonElement>("t", new ArchiveMeetings("MH123") { SendCalendarInvite = 1 });
        await service.ArchiveMeetings<JsonElement>("t", new ArchiveMeetings(42));

        var byMeetingId = JsonNode.Parse(handler.Requests[0].Body!)!.AsObject();
        Assert.Equal("MH123", (string)byMeetingId["meeting_id"]!);
        Assert.Equal(1, (int)byMeetingId["send_calendar_invite"]!);
        Assert.False(byMeetingId.ContainsKey("id"));
        var byId = JsonNode.Parse(handler.Requests[1].Body!)!.AsObject();
        Assert.Equal(42, (int)byId["id"]!);
        Assert.False(byId.ContainsKey("meeting_id"));
        Assert.False(byId.ContainsKey("send_calendar_invite"));
    }

    [Fact]
    public void AddContacResponse_reads_boolean_success_and_int_code()
    {
        var response = JsonSerializer.Deserialize<AddContacResponse>("{\"success\":true,\"code\":200,\"message\":\"ok\",\"data\":{}}")!;
        Assert.True(response.success);
        Assert.Equal(200, response.code);
    }
}

/// <summary>
/// Runs only when MEETHOUR_CLIENT_ID, MEETHOUR_CLIENT_SECRET, MEETHOUR_USERNAME and MEETHOUR_PASSWORD are set
/// (environment or an uncommitted .env at the repo root). MEETHOUR_BASE_URL is optional.
/// </summary>
public sealed class LiveFactAttribute : FactAttribute
{
    public LiveFactAttribute()
    {
        if (!LiveEnv.Available) Skip = "Live smoke test: set MEETHOUR_CLIENT_ID, MEETHOUR_CLIENT_SECRET, MEETHOUR_USERNAME, MEETHOUR_PASSWORD to run.";
    }
}

public static class LiveEnv
{
    private static readonly Dictionary<string, string> DotEnv = LoadDotEnv();

    public static string? Get(string name)
    {
        var v = Environment.GetEnvironmentVariable(name);
        if (!string.IsNullOrEmpty(v)) return v;
        return DotEnv.TryGetValue(name, out var d) && d.Length > 0 ? d : null;
    }

    public static bool Available =>
        new[] { "MEETHOUR_CLIENT_ID", "MEETHOUR_CLIENT_SECRET", "MEETHOUR_USERNAME", "MEETHOUR_PASSWORD" }.All(n => Get(n) != null);

    private static Dictionary<string, string> LoadDotEnv()
    {
        var result = new Dictionary<string, string>();
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "meethour.sln"))) dir = dir.Parent;
        var file = dir == null ? null : Path.Combine(dir.FullName, ".env");
        if (file == null || !File.Exists(file)) return result;
        foreach (var raw in File.ReadAllLines(file))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith("#")) continue;
            var eq = line.IndexOf('=');
            if (eq <= 0) continue;
            result[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim().Trim('"', '\'');
        }
        return result;
    }
}

public class LiveSmokeTests
{
    [LiveFact]
    public async Task Login_and_read_only_calls_work_against_the_api()
    {
        using var client = new MeetHourClient(new MeetHourClientOptions
        {
            BaseUrl = LiveEnv.Get("MEETHOUR_BASE_URL") ?? MeetHourClientOptions.DefaultBaseUrl,
            ClientId = LiveEnv.Get("MEETHOUR_CLIENT_ID"),
            ClientSecret = LiveEnv.Get("MEETHOUR_CLIENT_SECRET"),
        });

        var token = await client.LoginAsync(LiveEnv.Get("MEETHOUR_USERNAME")!, LiveEnv.Get("MEETHOUR_PASSWORD")!);
        Assert.False(string.IsNullOrEmpty(client.AccessToken));
        Assert.Equal(JsonValueKind.Object, token.ValueKind);

        var timezones = await client.Utility.GetTimezonesAsync();
        Assert.Equal(JsonValueKind.Object, timezones.ValueKind);

        var upcoming = await client.Meetings.UpcomingMeetingsAsync(new { limit = 1, page = 1 });
        Assert.Equal(JsonValueKind.Object, upcoming.ValueKind);
    }
}
