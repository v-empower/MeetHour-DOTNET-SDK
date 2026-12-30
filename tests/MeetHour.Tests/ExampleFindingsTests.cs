using System.Net;
using System.Text.Json.Nodes;
using Xunit;

namespace MeetHour.Tests;

public class TokenResponseTests
{
    private static MeetHourClientOptions Creds() => new() { ClientId = "cid", ClientSecret = "secret", RefreshToken = "RT" };

    [Fact]
    public async Task Login_throws_on_http_200_invalid_grant()
    {
        var (client, handler) = Clients.Create(Creds());
        handler.Respond(HttpStatusCode.OK, "{\"error\":\"invalid_grant\",\"error_description\":\"The user credentials were incorrect.\",\"message\":\"The user credentials were incorrect.\"}");

        var ex = await Assert.ThrowsAsync<MeetHourApiException>(() => client.LoginAsync("u@example.com", "wrong"));
        Assert.Equal(200, ex.Status);
        Assert.Equal("The user credentials were incorrect.", ex.Message);
        Assert.Equal("invalid_grant", ex.Code);
        Assert.Contains("invalid_grant", ex.Body);
        Assert.Null(client.AccessToken);
    }

    [Theory]
    [InlineData("{\"message\":\"Client authentication failed\"}", "Client authentication failed")]
    [InlineData("{\"error\":\"invalid_client\"}", "invalid_client")]
    [InlineData("{\"access_token\":\"\"}", "Token response has no access_token.")]
    [InlineData("{}", "Token response has no access_token.")]
    public async Task Refresh_throws_when_there_is_no_access_token(string body, string message)
    {
        var (client, handler) = Clients.Create(Creds());
        handler.Respond(HttpStatusCode.OK, body);
        var ex = await Assert.ThrowsAsync<MeetHourApiException>(() => client.Auth.RefreshTokenAsync());
        Assert.Equal(200, ex.Status);
        Assert.Equal(message, ex.Message);
        Assert.Equal("RT", client.RefreshToken);
    }

    [Fact]
    public async Task Auto_refresh_with_tokenless_200_surfaces_the_original_401()
    {
        var options = Creds();
        options.AccessToken = "OLD";
        var (client, handler) = Clients.Create(options);
        handler.Respond(HttpStatusCode.Unauthorized, "{\"message\":\"Unauthenticated.\"}")
               .Respond(HttpStatusCode.OK, "{\"error\":\"invalid_grant\"}");

        var ex = await Assert.ThrowsAsync<MeetHourApiException>(() => client.Meetings.UpcomingMeetingsAsync());
        Assert.Equal(401, ex.Status);
        Assert.Equal(2, handler.Requests.Count);
        Assert.Equal("OLD", client.AccessToken);
    }
}

public class UtilityAuthTests
{
    [Fact]
    public async Task Timezones_and_countries_send_the_bearer_token()
    {
        var (client, handler) = Clients.Create();
        await client.Utility.GetTimezonesAsync();
        await client.GetCountriesAsync();
        Assert.Equal("https://api.meethour.io/api/v1.2/getTimezone", handler.Requests[0].Url);
        Assert.All(handler.Requests, r => Assert.Equal("Bearer token-1", r.Authorization));
    }
}

public class GroupContactIdsTests
{
    [Theory]
    [InlineData("add")]
    [InlineData("remove")]
    public async Task Contact_ids_are_sent_as_an_array_and_a_single_id_is_wrapped(string op)
    {
        var (client, handler) = Clients.Create();
        Func<object, Task> call = op == "add"
            ? b => client.Contacts.AddContactsToGroupAsync(b)
            : b => client.Contacts.RemoveContactsFromGroupAsync(b);

        await call(new { group_id = 7, contact_id = new[] { 11, 12 } });
        await call(new { group_id = 7, contact_id = new List<string> { "13" } });
        await call(new { group_id = 7, contact_id = 14 });
        await call(new Dictionary<string, object?> { ["group_id"] = 7, ["contact_id"] = "15" });

        JsonArray Ids(int i) => JsonNode.Parse(handler.Requests[i].Body!)!["contact_id"]!.AsArray();
        Assert.Equal(new[] { 11, 12 }, Ids(0).Select(n => (int)n!).ToArray());
        Assert.Equal("13", (string?)Ids(1).Single());
        Assert.Equal(14, (int)Ids(2).Single()!);
        Assert.Equal("15", (string?)Ids(3).Single());
        Assert.Equal(7, (int)JsonNode.Parse(handler.Requests[2].Body!)!["group_id"]!);
    }

    [Fact]
    public async Task Other_endpoints_keep_a_single_contact_id()
    {
        var (client, handler) = Clients.Create();
        await client.Contacts.AddContactToGroupAsync(new { group_id = 7, contact_id = 14 });
        Assert.Equal(14, (int)JsonNode.Parse(handler.Requests[0].Body!)!["contact_id"]!);
    }
}
