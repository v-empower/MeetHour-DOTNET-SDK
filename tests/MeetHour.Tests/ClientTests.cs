using System.Net;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Xunit;

namespace MeetHour.Tests;

public class ClientTests
{
    [Fact]
    public async Task Builds_urls_from_per_instance_base_url_and_version()
    {
        var (a, ha) = Clients.Create(new MeetHourClientOptions { BaseUrl = "https://a.example.com/", ApiVersion = "/v9.9/", AccessToken = "A" });
        var (b, hb) = Clients.Create(new MeetHourClientOptions { BaseUrl = "https://b.example.com", AccessToken = "B" });

        await a.Meetings.UpcomingMeetingsAsync();
        await b.Meetings.UpcomingMeetingsAsync();
        await a.Analytics.MeetingAnalyticsV13Async(new { meeting_id = "m" });

        Assert.Equal("https://a.example.com/api/v9.9/meeting/upcomingmeetings", ha.Requests[0].Url);
        Assert.Equal("Bearer A", ha.Requests[0].Authorization);
        Assert.Equal("https://b.example.com/api/v1.2/meeting/upcomingmeetings", hb.Requests[0].Url);
        Assert.Equal("Bearer B", hb.Requests[0].Authorization);
        Assert.Equal("https://a.example.com/api/v1.3/customer/meeting_analytics", ha.Requests[1].Url);
    }

    [Fact]
    public async Task Sends_json_headers_and_user_agent()
    {
        var (client, handler) = Clients.Create();
        await client.ViewMeetingAsync(new { meeting_id = "123" });

        var req = handler.Requests[0];
        Assert.Equal("application/json", req.Accept);
        Assert.Equal("application/json", req.ContentType);
        Assert.Equal($"meethour-dotnet-sdk/{MeetHourClient.SdkVersion}", req.UserAgent);
    }

    [Fact]
    public async Task ArchiveMeetingAsync_with_only_meeting_id_is_sent()
    {
        var (client, handler) = Clients.Create();
        await client.Meetings.ArchiveMeetingAsync(new { meeting_id = "MH123" });

        Assert.Single(handler.Requests);
        Assert.Equal("https://api.meethour.io/api/v1.2/meeting/archivemeeting", handler.Requests[0].Url);
        var sent = JsonNode.Parse(handler.Requests[0].Body!)!.AsObject();
        Assert.Equal("MH123", (string?)sent["meeting_id"]);
        Assert.False(sent.ContainsKey("id"));
    }

    [Fact]
    public async Task Get_endpoint_sends_no_body_and_bearer_token()
    {
        var (client, handler) = Clients.Create();
        await client.Account.GetUserDetailsFromTokenAsync();
        var req = handler.Requests[0];
        Assert.Equal(HttpMethod.Get, req.Method);
        Assert.Equal("https://api.meethour.io/api/v1.2/userdetails", req.Url);
        Assert.Null(req.Body);
        Assert.Equal("Bearer token-1", req.Authorization);
    }

    private sealed record ScheduleRequest(
        [property: JsonPropertyName("meeting_name")] string MeetingName,
        [property: JsonPropertyName("passcode")] string Passcode,
        [property: JsonPropertyName("meeting_date")] string MeetingDate,
        [property: JsonPropertyName("meeting_time")] string MeetingTime,
        [property: JsonPropertyName("meeting_meridiem")] string MeetingMeridiem,
        [property: JsonPropertyName("duration_hr")] int DurationHr,
        [property: JsonPropertyName("duration_min")] int DurationMin,
        [property: JsonPropertyName("timezone")] string Timezone);

    [Fact]
    public async Task Accepts_dictionary_anonymous_jsonobject_and_record_bodies()
    {
        var (client, handler) = Clients.Create();

        await client.Contacts.AddContactAsync(new Dictionary<string, object?> { ["email"] = "a@b.c", ["firstname"] = "A", ["new_server_field"] = 1 });
        await client.Contacts.AddContactAsync(new { email = "a@b.c", firstname = "A" });
        await client.Contacts.AddContactAsync(new JsonObject { ["email"] = "a@b.c", ["firstname"] = "A" });
        await client.Meetings.ScheduleMeetingAsync(new ScheduleRequest("Standup", "1234", "2026-12-24", "10:00", "AM", 0, 30, "UTC"));

        Assert.Equal(1, (int)JsonNode.Parse(handler.Requests[0].Body!)!["new_server_field"]!);
        Assert.Equal("A", (string?)JsonNode.Parse(handler.Requests[1].Body!)!["firstname"]);
        Assert.Equal("A", (string?)JsonNode.Parse(handler.Requests[2].Body!)!["firstname"]);
        var schedule = JsonNode.Parse(handler.Requests[3].Body!)!;
        Assert.Equal("Standup", (string?)schedule["meeting_name"]);
        Assert.Equal(30, (int)schedule["duration_min"]!);
    }

    [Fact]
    public async Task Legacy_type_prepare_output_can_be_sent()
    {
        var (client, handler) = Clients.Create();
        await client.Meetings.ViewMeetingAsync(new ViewMeeting("MID").Prepare());
        Assert.Equal("MID", (string?)JsonNode.Parse(handler.Requests[0].Body!)!["meeting_id"]);
    }

    [Fact]
    public async Task Null_required_value_counts_as_missing()
    {
        var (client, handler) = Clients.Create();
        var ex = await Assert.ThrowsAsync<MeetHourValidationException>(() => client.Meetings.ViewMeetingAsync(new Dictionary<string, object?> { ["meeting_id"] = null }));
        Assert.Equal(new[] { "meeting_id" }, ex.MissingFields);
        Assert.Equal("viewMeeting", ex.Endpoint);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task Returns_decoded_json()
    {
        var (client, handler) = Clients.Create();
        handler.Respond(HttpStatusCode.OK, "{\"success\":true,\"data\":{\"meeting_id\":\"abc\"}}");
        var result = await client.Meetings.ViewMeetingAsync(new { meeting_id = "abc" });
        Assert.Equal("abc", result.GetProperty("data").GetProperty("meeting_id").GetString());
    }

    [Fact]
    public async Task Login_fills_grant_type_and_client_credentials_and_stores_tokens()
    {
        var (client, handler) = Clients.Create(new MeetHourClientOptions { ClientId = "cid", ClientSecret = "secret" });
        MeetHourTokensEventArgs? raised = null;
        client.TokensUpdated += (_, e) => raised = e;
        handler.Respond(HttpStatusCode.OK, "{\"access_token\":\"AT\",\"refresh_token\":\"RT\",\"expires_in\":3600}");

        await client.LoginAsync("user@example.com", "pw");

        var req = handler.Requests[0];
        Assert.Equal("https://api.meethour.io/oauth/token", req.Url);
        Assert.Null(req.Authorization);
        var sent = JsonNode.Parse(req.Body!)!;
        Assert.Equal("password", (string?)sent["grant_type"]);
        Assert.Equal("cid", (string?)sent["client_id"]);
        Assert.Equal("secret", (string?)sent["client_secret"]);
        Assert.Equal("user@example.com", (string?)sent["username"]);
        Assert.Equal("AT", client.AccessToken);
        Assert.Equal("RT", client.RefreshToken);
        Assert.Equal("AT", raised?.AccessToken);

        await client.Meetings.UpcomingMeetingsAsync();
        Assert.Equal("Bearer AT", handler.Requests[1].Authorization);
    }

    [Fact]
    public async Task Refresh_token_uses_stored_refresh_token()
    {
        var (client, handler) = Clients.Create(new MeetHourClientOptions { ClientId = "cid", ClientSecret = "secret", RefreshToken = "RT0" });
        handler.Respond(HttpStatusCode.OK, "{\"access_token\":\"AT1\",\"refresh_token\":\"RT1\"}");
        await client.Auth.RefreshTokenAsync();
        var sent = JsonNode.Parse(handler.Requests[0].Body!)!;
        Assert.Equal("refresh_token", (string?)sent["grant_type"]);
        Assert.Equal("RT0", (string?)sent["refresh_token"]);
        Assert.Equal("AT1", client.AccessToken);
        Assert.Equal("RT1", client.RefreshToken);
    }

    [Fact]
    public async Task Forgot_password_posts_to_versioned_forgotpassword()
    {
        var (client, handler) = Clients.Create(new MeetHourClientOptions { ClientId = "cid", ClientSecret = "secret" });
        await client.Auth.ForgotPasswordAsync(new { email = "a@b.c" });
        var req = handler.Requests[0];
        Assert.Equal(HttpMethod.Post, req.Method);
        Assert.Equal("https://api.meethour.io/api/v1.2/forgotpassword", req.Url);
        Assert.Equal("cid", (string?)JsonNode.Parse(req.Body!)!["client_id"]);
    }

    [Fact]
    public async Task Raw_send_reaches_paths_outside_the_catalogue()
    {
        var (client, handler) = Clients.Create();
        await client.SendAsync(HttpMethod.Post, "customer/new_thing", new { a = 1 });
        Assert.Equal("https://api.meethour.io/api/v1.2/customer/new_thing", handler.Requests[0].Url);
    }

    [Fact]
    public async Task Supplied_httpclient_is_not_disposed()
    {
        var handler = new MockHandler();
        var http = new HttpClient(handler);
        using (var client = new MeetHourClient(http, new MeetHourClientOptions { AccessToken = "x" }))
        {
            await client.Meetings.PersonalRoomAsync();
        }
        await http.GetAsync("https://api.meethour.io/ping"); // would throw ObjectDisposedException
        Assert.Equal(2, handler.Requests.Count);
    }
}
