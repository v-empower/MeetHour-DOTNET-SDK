#:project ../../meethour/meethour.csproj
// A .NET 10+ file-based app (`dotnet run samples/FileBasedApp/app.cs`). File-based apps default to
// PublishAot=true, which turns reflection-based JSON serialization off. No network: an in-process handler answers.
using System.Net;
using System.Text;
using System.Text.Json;
using MeetHour;

if (JsonSerializer.IsReflectionEnabledByDefault) { Console.WriteLine("FAIL  expected reflection-based serialization to be off"); return 1; }

using var client = new MeetHourClient(new HttpClient(new FakeApi()), new MeetHourClientOptions { ClientId = "cid", ClientSecret = "secret" });
await client.LoginAsync("user@example.com", "pw");
var upcoming = await client.Meetings.UpcomingMeetingsAsync(new Dictionary<string, object?> { ["limit"] = 5, ["page"] = 1 });
if (client.AccessToken != "AT" || !upcoming.GetProperty("success").GetBoolean()) { Console.WriteLine("FAIL  login / upcoming meetings"); return 1; }

try
{
    await client.Meetings.UpcomingMeetingsAsync(new { limit = 5 });
    Console.WriteLine("FAIL  anonymous object body should be refused");
    return 1;
}
catch (NotSupportedException) { }

Console.WriteLine("All checks passed.");
return 0;

sealed class FakeApi : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(request.RequestUri!.AbsolutePath == "/oauth/token" ? "{\"access_token\":\"AT\"}" : "{\"success\":true}", Encoding.UTF8, "application/json"),
        });
}
