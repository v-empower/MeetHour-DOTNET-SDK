using System.Net;
using System.Text;
using Xunit;

namespace MeetHour.Tests;

public class ErrorTests
{
    [Fact]
    public async Task Http_error_throws_api_exception_with_body_details()
    {
        var (client, handler) = Clients.Create();
        handler.Respond(HttpStatusCode.UnprocessableEntity, "{\"success\":false,\"code\":422,\"message\":\"The meeting name field is required.\",\"errors\":{\"meeting_name\":[\"required\"]}}");

        var ex = await Assert.ThrowsAsync<MeetHourApiException>(() => client.Meetings.ViewMeetingAsync(new { meeting_id = "x" }));
        Assert.Equal(422, ex.Status);
        Assert.Equal("422", ex.Code);
        Assert.Equal("The meeting name field is required.", ex.Message);
        Assert.Equal("required", ex.Errors!.Value.GetProperty("meeting_name")[0].GetString());
        Assert.Contains("meeting_name", ex.Body);
    }

    [Fact]
    public async Task Success_false_with_http_200_throws()
    {
        var (client, handler) = Clients.Create();
        handler.Respond(HttpStatusCode.OK, "{\"success\":false,\"message\":\"Meeting not found\",\"code\":\"MH404\"}");
        var ex = await Assert.ThrowsAsync<MeetHourApiException>(() => client.Meetings.ViewMeetingAsync(new { meeting_id = "x" }));
        Assert.Equal(200, ex.Status);
        Assert.Equal("MH404", ex.Code);
        Assert.Equal("Meeting not found", ex.Message);
    }

    [Fact]
    public async Task Oauth_error_uses_error_description()
    {
        var (client, handler) = Clients.Create(new MeetHourClientOptions { ClientId = "c", ClientSecret = "s" });
        handler.Respond(HttpStatusCode.BadRequest, "{\"error\":\"invalid_grant\",\"error_description\":\"The user credentials were incorrect.\"}");
        var ex = await Assert.ThrowsAsync<MeetHourApiException>(() => client.LoginAsync("u", "p"));
        Assert.Equal(400, ex.Status);
        Assert.Equal("The user credentials were incorrect.", ex.Message);
    }

    [Fact]
    public async Task Non_json_error_body_is_kept()
    {
        var (client, handler) = Clients.Create();
        handler.Respond(r => new HttpResponseMessage(HttpStatusCode.BadGateway) { Content = new StringContent("<html>bad gateway</html>", Encoding.UTF8, "text/html") });
        var ex = await Assert.ThrowsAsync<MeetHourApiException>(() => client.Meetings.PersonalRoomAsync());
        Assert.Equal(502, ex.Status);
        Assert.Equal("HTTP 502", ex.Message);
        Assert.Equal("<html>bad gateway</html>", ex.Body);
    }

    [Fact]
    public async Task Transport_failure_throws_network_exception()
    {
        var (client, handler) = Clients.Create();
        handler.Respond(_ => throw new HttpRequestException("connection refused"));
        var ex = await Assert.ThrowsAsync<MeetHourNetworkException>(() => client.Meetings.PersonalRoomAsync());
        Assert.IsType<HttpRequestException>(ex.InnerException);
    }

    [Fact]
    public async Task Timeout_throws_network_exception()
    {
        var handler = new SlowHandler();
        var client = new MeetHourClient(new HttpClient(handler), new MeetHourClientOptions { AccessToken = "t", Timeout = TimeSpan.FromMilliseconds(50) });
        var ex = await Assert.ThrowsAsync<MeetHourNetworkException>(() => client.Meetings.PersonalRoomAsync());
        Assert.Contains("timed out", ex.Message);
    }

    [Fact]
    public async Task Caller_cancellation_is_not_wrapped()
    {
        var client = new MeetHourClient(new HttpClient(new SlowHandler()), new MeetHourClientOptions { AccessToken = "t" });
        using var cts = new CancellationTokenSource(50);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.Meetings.PersonalRoomAsync(null, cts.Token));
    }

    private sealed class SlowHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await Task.Delay(TimeSpan.FromSeconds(10), cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK);
        }
    }
}

public class AutoRefreshTests
{
    private static MeetHourClientOptions RefreshableOptions() => new()
    {
        AccessToken = "OLD",
        RefreshToken = "RT",
        ClientId = "cid",
        ClientSecret = "secret",
    };

    [Fact]
    public async Task Refreshes_once_on_401_and_retries_with_new_token()
    {
        var (client, handler) = Clients.Create(RefreshableOptions());
        handler.Respond(HttpStatusCode.Unauthorized, "{\"message\":\"Unauthenticated.\"}")
               .Respond(HttpStatusCode.OK, "{\"access_token\":\"NEW\",\"refresh_token\":\"RT2\"}")
               .Respond(HttpStatusCode.OK, "{\"success\":true,\"meetings\":[]}");

        var result = await client.Meetings.UpcomingMeetingsAsync();

        Assert.True(result.GetProperty("success").GetBoolean());
        Assert.Equal(3, handler.Requests.Count);
        Assert.Equal("Bearer OLD", handler.Requests[0].Authorization);
        Assert.Equal("https://api.meethour.io/oauth/token", handler.Requests[1].Url);
        Assert.Contains("\"refresh_token\":\"RT\"", handler.Requests[1].Body);
        Assert.Equal("Bearer NEW", handler.Requests[2].Authorization);
        Assert.Equal(handler.Requests[0].Body, handler.Requests[2].Body);
        Assert.Equal("NEW", client.AccessToken);
        Assert.Equal("RT2", client.RefreshToken);
    }

    [Fact]
    public async Task Second_401_after_refresh_is_thrown_without_looping()
    {
        var (client, handler) = Clients.Create(RefreshableOptions());
        handler.Respond(HttpStatusCode.Unauthorized, "{\"message\":\"Unauthenticated.\"}")
               .Respond(HttpStatusCode.OK, "{\"access_token\":\"NEW\"}")
               .Respond(HttpStatusCode.Unauthorized, "{\"message\":\"Still no.\"}");

        var ex = await Assert.ThrowsAsync<MeetHourApiException>(() => client.Meetings.UpcomingMeetingsAsync());
        Assert.Equal(401, ex.Status);
        Assert.Equal("Still no.", ex.Message);
        Assert.Equal(3, handler.Requests.Count);
    }

    [Fact]
    public async Task Failed_refresh_surfaces_the_original_401()
    {
        var (client, handler) = Clients.Create(RefreshableOptions());
        handler.Respond(HttpStatusCode.Unauthorized, "{\"message\":\"Unauthenticated.\"}")
               .Respond(HttpStatusCode.BadRequest, "{\"error\":\"invalid_grant\"}");

        var ex = await Assert.ThrowsAsync<MeetHourApiException>(() => client.Meetings.UpcomingMeetingsAsync());
        Assert.Equal(401, ex.Status);
        Assert.Equal(2, handler.Requests.Count);
    }

    [Fact]
    public async Task No_refresh_without_credentials()
    {
        var (client, handler) = Clients.Create(new MeetHourClientOptions { AccessToken = "OLD", RefreshToken = "RT" });
        handler.Respond(HttpStatusCode.Unauthorized, "{\"message\":\"Unauthenticated.\"}");
        var ex = await Assert.ThrowsAsync<MeetHourApiException>(() => client.Meetings.UpcomingMeetingsAsync());
        Assert.Equal(401, ex.Status);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task No_refresh_when_disabled()
    {
        var options = RefreshableOptions();
        options.AutoRefresh = false;
        var (client, handler) = Clients.Create(options);
        handler.Respond(HttpStatusCode.Unauthorized, "{}");
        await Assert.ThrowsAsync<MeetHourApiException>(() => client.Meetings.UpcomingMeetingsAsync());
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task Concurrent_401s_share_one_refresh()
    {
        var (client, handler) = Clients.Create(RefreshableOptions());
        var refreshes = 0;
        handler.Fallback = req =>
        {
            if (req.RequestUri!.AbsolutePath == "/oauth/token")
            {
                Interlocked.Increment(ref refreshes);
                Thread.Sleep(50);
                return Json(HttpStatusCode.OK, "{\"access_token\":\"NEW\"}");
            }
            return req.Headers.Authorization?.Parameter == "NEW"
                ? Json(HttpStatusCode.OK, "{\"success\":true}")
                : Json(HttpStatusCode.Unauthorized, "{}");
        };

        await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => client.Meetings.UpcomingMeetingsAsync()));
        Assert.Equal(1, refreshes);
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
}
