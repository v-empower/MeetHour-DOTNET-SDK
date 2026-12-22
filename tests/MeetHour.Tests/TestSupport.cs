using System.Net;
using System.Text;
using System.Text.Json;

namespace MeetHour.Tests;

/// <summary>A captured outgoing request.</summary>
public sealed record CapturedRequest(HttpMethod Method, string Url, string? Authorization, string? Accept, string? UserAgent, string? ContentType, string? Body);

/// <summary>An HttpMessageHandler that records requests and answers from a queue (or a function).</summary>
public sealed class MockHandler : HttpMessageHandler
{
    private readonly Queue<Func<HttpRequestMessage, HttpResponseMessage>> _responses = new();
    public List<CapturedRequest> Requests { get; } = new();
    public Func<HttpRequestMessage, HttpResponseMessage>? Fallback { get; set; }

    public MockHandler Respond(HttpStatusCode status, string body)
    {
        _responses.Enqueue(_ => new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        return this;
    }

    public MockHandler Respond(Func<HttpRequestMessage, HttpResponseMessage> responder)
    {
        _responses.Enqueue(responder);
        return this;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content == null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        Requests.Add(new CapturedRequest(
            request.Method,
            request.RequestUri!.ToString(),
            request.Headers.Authorization?.ToString(),
            request.Headers.Accept.ToString(),
            request.Headers.UserAgent.ToString(),
            request.Content?.Headers.ContentType?.MediaType,
            body));

        if (_responses.Count > 0) return _responses.Dequeue()(request);
        if (Fallback != null) return Fallback(request);
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"success\":true}", Encoding.UTF8, "application/json") };
    }
}

public static class Spec
{
    public static JsonElement Root { get; } = Load();

    private static JsonElement Load()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "spec", "endpoints.json");
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        return doc.RootElement.Clone();
    }

    public static IEnumerable<JsonElement> Endpoints => Root.GetProperty("endpoints").EnumerateArray();

    public static IEnumerable<object[]> Names => Endpoints.Select(e => new object[] { e.GetProperty("name").GetString()! });

    public static JsonElement Get(string name) => Endpoints.Single(e => e.GetProperty("name").GetString() == name);

    public static string Pascal(string s) => char.ToUpperInvariant(s[0]) + s.Substring(1);

    public static string[] Strings(JsonElement e, string prop) => e.GetProperty(prop).EnumerateArray().Select(x => x.GetString()!).ToArray();
}

public static class Clients
{
    public static (MeetHourClient Client, MockHandler Handler) Create(MeetHourClientOptions? options = null)
    {
        var handler = new MockHandler();
        var client = new MeetHourClient(new HttpClient(handler), options ?? new MeetHourClientOptions { AccessToken = "token-1" });
        return (client, handler);
    }
}
