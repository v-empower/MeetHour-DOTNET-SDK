using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using MeetHour;

// Runs the SDK with reflection-based JSON serialization disabled and checks every request it sends.
var failures = new List<string>();
void Check(bool ok, string what)
{
    Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {what}");
    if (!ok) failures.Add(what);
}

Check(!JsonSerializer.IsReflectionEnabledByDefault, "reflection-based serialization is disabled");

var handler = new FakeApi();
using var client = new MeetHourClient(new HttpClient(handler), new MeetHourClientOptions { ClientId = "cid", ClientSecret = "secret" });

await client.LoginAsync("user@example.com", "pw");
var login = handler.Last!;
Check(client.AccessToken == "AT" && login.Url.EndsWith("/oauth/token") && (string?)login.Body!["grant_type"] == "password" && (string?)login.Body["client_id"] == "cid",
    "login with username/password stores the token");

await client.Meetings.ScheduleMeetingAsync(new Dictionary<string, object?>
{
    ["meeting_name"] = "AOT sync",
    ["passcode"] = "123456",
    ["meeting_date"] = "24-12-2026",
    ["meeting_time"] = "10:30",
    ["meeting_meridiem"] = "AM",
    ["duration_hr"] = 1,
    ["duration_min"] = 0,
    ["timezone"] = "UTC",
    ["is_recurring"] = true,
    ["weeklyWeekDays"] = new[] { 2, 4 },
    ["attend"] = new List<object?> { 11, "12" },
    ["options"] = new Dictionary<string, object?> { ["share_audio"] = 1, ["note"] = null },
    ["start"] = new DateTime(2026, 12, 24, 10, 30, 0, DateTimeKind.Utc),
});
var schedule = handler.Last!;
Check(schedule.Auth == "Bearer AT" && (string?)schedule.Body!["meeting_name"] == "AOT sync"
      && schedule.Body["weeklyWeekDays"]!.AsArray().Count == 2 && (string?)schedule.Body["attend"]![1] == "12"
      && (int)schedule.Body["options"]!["share_audio"]! == 1 && schedule.Body["is_recurring"]!.GetValue<bool>(),
    "dictionary body with nested arrays, lists and dictionaries");

await client.Meetings.ViewMeetingAsync(new JsonObject { ["meeting_id"] = "MID" });
Check((string?)handler.Last!.Body!["meeting_id"] == "MID", "JsonObject body");

using (var doc = JsonDocument.Parse("{\"meeting_id\":\"MID2\"}"))
    await client.Meetings.ViewMeetingAsync(doc.RootElement);
Check((string?)handler.Last!.Body!["meeting_id"] == "MID2", "JsonElement body");

await client.Meetings.ViewMeetingAsync("{\"meeting_id\":\"MID3\"}");
Check((string?)handler.Last!.Body!["meeting_id"] == "MID3", "JSON text body");

var legacy = new ScheduleMeeting("Weekly", "1234", "UTC", "24-12-2026", "10:00", "AM", 1, true, "Local", durationHr: 1, durationMin: 0)
{
    WeeklyWeekDaysList = new[] { 2, 6 },
    ShareVideo = 0,
};
await client.Meetings.ScheduleMeetingAsync(legacy.Prepare());
Check(handler.Last!.Body!["weeklyWeekDays"]!.AsArray().Count == 2 && (int)handler.Last.Body["share_video"]! == 0
      && !handler.Last.Body.ContainsKey("share_audio"),
    "1.0 ScheduleMeeting.Prepare() body");

await client.Contacts.AddContactsToGroupAsync(new Dictionary<string, object?> { ["group_id"] = 7, ["contact_id"] = 14 });
Check(handler.Last!.Body!["contact_id"] is JsonArray ids && (int)ids[0]! == 14, "single contact_id wrapped in an array");

await client.Account.GetUserDetailsFromTokenAsync();
Check(handler.Last!.Method == "GET" && handler.Last.Body == null, "GET endpoint");

await client.Webinars.UpdateRegistrationAsync(new Dictionary<string, object?>
{
    ["room"] = "r1",
    ["mode"] = "page",
    ["show_host"] = true,
    ["questions"] = new[] { new Dictionary<string, object?> { ["label"] = "Company", ["type"] = "text" } },
    ["banner"] = MeetHourFile.FromBytes(new byte[] { 1, 2, 3 }, "banner.png"),
});
Check(handler.Form != null && handler.Form["questions[0][label]"] == "Company" && handler.Form["show_host"] == "1"
      && handler.FileName == "banner.png" && handler.FileBytes == 3,
    "multipart upload with bracket fields and a file");

var csv = await client.Webinars.ExportRegistrantsAsync(new Dictionary<string, object?> { ["room"] = "r1" });
Check(csv.StartsWith("first_name,email"), "CSV export returned as text");

try
{
    await client.Meetings.ViewMeetingAsync(new { meeting_id = "anonymous" });
    Check(false, "anonymous object body is refused with a clear error");
}
catch (NotSupportedException ex)
{
    Check(ex.Message.Contains("IDictionary<string, object?>") && ex.Message.Contains("JsonObject"), "anonymous object body is refused with a clear error");
}

try
{
    await client.Meetings.ViewMeetingAsync(new Dictionary<string, object?> { ["meeting_id"] = "missing" });
    Check(false, "API error becomes MeetHourApiException");
}
catch (MeetHourApiException ex)
{
    Check(ex.Status == 200 && ex.Code == "1006" && ex.Message == "Meeting not found", "API error becomes MeetHourApiException");
}

const string secret = "whsec_test";
const string payload = "{\"event_type\":\"join_meeting\",\"event_id\":42,\"timestamp\":\"2026-12-22T10:00:00Z\",\"data\":{\"meeting_id\":\"abc\"}}";
var signature = MeetHourWebhooks.ComputeSignature(payload, secret);
var evt = MeetHourWebhooks.ConstructEvent(payload, signature, secret);
Check(evt.EventType == "join_meeting" && evt.EventId == "42" && evt.Data.GetProperty("meeting_id").GetString() == "abc", "webhook signature and parsing");

var legacyWebhook = new meethour.webhook.WebhookHandler(secret).HandleRequest(payload, new Dictionary<string, string> { ["X-Signature"] = signature });
Check(Equals(legacyWebhook["status"], true), "1.0 WebhookHandler");

Console.WriteLine(failures.Count == 0 ? "All checks passed." : $"{failures.Count} check(s) failed.");
return failures.Count == 0 ? 0 : 1;

/// <summary>Answers like the API and records the last request.</summary>
sealed class FakeApi : HttpMessageHandler
{
    public sealed record Request(string Method, string Url, string? Auth, JsonObject? Body);

    public Request? Last { get; private set; }
    public Dictionary<string, string>? Form { get; private set; }
    public string? FileName { get; private set; }
    public int FileBytes { get; private set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Form = null;
        if (request.Content is MultipartFormDataContent multipart)
        {
            Form = new Dictionary<string, string>();
            foreach (var part in multipart)
            {
                var name = part.Headers.ContentDisposition!.Name!.Trim('"');
                if (part.Headers.ContentDisposition.FileName is { } file)
                {
                    FileName = file.Trim('"');
                    FileBytes = (await part.ReadAsByteArrayAsync(cancellationToken)).Length;
                }
                else Form[name] = await part.ReadAsStringAsync(cancellationToken);
            }
        }
        var text = request.Content == null || Form != null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        var body = text == null ? null : JsonNode.Parse(text)!.AsObject();
        Last = new Request(request.Method.Method, request.RequestUri!.ToString(), request.Headers.Authorization?.ToString(), body);

        var json = request.RequestUri!.AbsolutePath switch
        {
            "/oauth/token" => "{\"access_token\":\"AT\",\"refresh_token\":\"RT\"}",
            "/api/v1.2/webinar/registrants/export" => "first_name,email\nAna,ana@example.com\n",
            _ when (string?)body?["meeting_id"] == "missing" => "{\"success\":false,\"code\":1006,\"message\":\"Meeting not found\"}",
            _ => "{\"success\":true,\"data\":{}}",
        };
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    }
}
