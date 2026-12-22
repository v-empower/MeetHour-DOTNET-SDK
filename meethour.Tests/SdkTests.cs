using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using meethour.webhook;
using Xunit;

public class WebhookTests
{
    private const string Secret = "test-secret";
    private const string Body = "{\"event_type\":\"join_meeting\",\"event_id\":\"e1\",\"timestamp\":1}";

    private static string Sign(string body)
    {
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(Secret));
        return Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(body))).ToLowerInvariant();
    }

    [Theory]
    [InlineData("X-Signature")]
    [InlineData("x-signature")]
    [InlineData("HTTP_X_SIGNATURE")]
    public void AcceptsSignatureFromXSignatureHeader(string headerName)
    {
        var result = new WebhookHandler(Secret).HandleRequest(Body, new Dictionary<string, string> { [headerName] = Sign(Body) });
        Assert.Equal("Join meeting event processed", result["message"]);
        Assert.Equal(true, result["status"]);
        Assert.Equal(200, result["code"]);
    }

    [Fact]
    public void RejectsWrongSignature()
    {
        var result = new WebhookHandler(Secret).HandleRequest(Body, new Dictionary<string, string> { ["X-Signature"] = Sign(Body + "x") });
        Assert.Equal(false, result["status"]);
        Assert.Equal(400, result["code"]);
    }

    [Fact]
    public void RejectsMissingSignature()
    {
        var result = new WebhookHandler(Secret).HandleRequest(Body, new Dictionary<string, string> { ["Content-Type"] = "application/json" });
        Assert.Equal(false, result["status"]);
    }
}

public class RequestBodyTests
{
    private static JsonElement Json(object body) => JsonDocument.Parse(JsonSerializer.Serialize(body)).RootElement;

    [Fact]
    public void EditContactSendsIsShowPortal()
    {
        var body = Json(new EditContact("12", "IN", "a@example.com", "A", "B", true, "123").Prepare());
        Assert.True(body.GetProperty("is_show_portal").GetBoolean());
        Assert.False(body.TryGetProperty("isshowportal", out _));
        Assert.Equal("12", body.GetProperty("contact_id").GetString());
    }

    [Fact]
    public void ArchiveSendsMeetingId()
    {
        var body = Json(new ArchiveMeetings("MH123").Prepare());
        Assert.Equal("MH123", body.GetProperty("meeting_id").GetString());
        Assert.False(body.TryGetProperty("id", out _));
    }

    [Fact]
    public void ArchiveByNumericIdStillWorks()
    {
        var body = Json(new ArchiveMeetings(42).Prepare());
        Assert.Equal(42, body.GetProperty("id").GetInt32());
    }

    [Fact]
    public void AddContactResponseReadsBooleanSuccess()
    {
        var response = JsonSerializer.Deserialize<AddContacResponse>("{\"success\":true,\"code\":200,\"message\":\"ok\",\"data\":{}}")!;
        Assert.True(response.success);
        Assert.Equal(200, response.code);
    }
}
