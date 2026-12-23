using meethour.webhook;
using Xunit;

namespace MeetHour.Tests;

public class WebhookTests
{
    private const string Secret = "whsec_test";
    private const string Body = "{\"event_type\":\"join_meeting\",\"event_id\":42,\"timestamp\":\"2026-12-22T10:00:00Z\",\"data\":{\"meeting_id\":\"abc\",\"name\":\"Ana\"}}";

    private static string Signature => MeetHourWebhooks.ComputeSignature(Body, Secret);

    [Fact]
    public void Signature_is_lowercase_hex_hmac_sha256()
    {
        using var hmac = new System.Security.Cryptography.HMACSHA256(System.Text.Encoding.UTF8.GetBytes(Secret));
        var expected = BitConverter.ToString(hmac.ComputeHash(System.Text.Encoding.UTF8.GetBytes(Body))).Replace("-", "").ToLowerInvariant();
        Assert.Equal(expected, Signature);
        Assert.Equal(64, Signature.Length);
    }

    [Fact]
    public void Verifies_valid_signature_case_insensitively()
    {
        Assert.True(MeetHourWebhooks.VerifySignature(Body, Signature, Secret));
        Assert.True(MeetHourWebhooks.VerifySignature(Body, Signature.ToUpperInvariant(), Secret));
        Assert.True(MeetHourWebhooks.VerifySignature(System.Text.Encoding.UTF8.GetBytes(Body), Signature, Secret));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("deadbeef")]
    public void Rejects_missing_or_wrong_signature(string? signature)
    {
        Assert.False(MeetHourWebhooks.VerifySignature(Body, signature, Secret));
    }

    [Fact]
    public void Rejects_tampered_body_and_wrong_secret()
    {
        Assert.False(MeetHourWebhooks.VerifySignature(Body.Replace("Ana", "Bob"), Signature, Secret));
        Assert.False(MeetHourWebhooks.VerifySignature(Body, Signature, "other"));
    }

    [Fact]
    public void Parses_event_fields()
    {
        var evt = MeetHourWebhooks.ParseEvent(Body);
        Assert.Equal("join_meeting", evt.EventType);
        Assert.Equal("42", evt.EventId);
        Assert.Equal("2026-12-22T10:00:00Z", evt.Timestamp);
        Assert.Equal("abc", evt.Data.GetProperty("meeting_id").GetString());
        Assert.Contains("save_meeting_recording", MeetHourWebhooks.EventTypes);
    }

    [Fact]
    public void Construct_event_checks_signature_then_parses()
    {
        Assert.Equal("join_meeting", MeetHourWebhooks.ConstructEvent(Body, Signature, Secret).EventType);
        Assert.Throws<MeetHourWebhookException>(() => MeetHourWebhooks.ConstructEvent(Body, "bad", Secret));
        var badJson = "not json";
        Assert.Throws<MeetHourWebhookException>(() => MeetHourWebhooks.ConstructEvent(badJson, MeetHourWebhooks.ComputeSignature(badJson, Secret), Secret));
    }

    [Theory]
    [InlineData("X-Signature")]
    [InlineData("x-signature")]
    [InlineData("HTTP_X_SIGNATURE")]
    [InlineData("HTTP_MEETHOUR_SIGNATURE")]
    public void Legacy_handler_accepts_signature_headers(string header)
    {
        var result = new WebhookHandler(Secret).HandleRequest(Body, new Dictionary<string, string> { [header] = Signature });
        Assert.Equal(true, result["status"]);
        Assert.Equal(200, result["code"]);
        Assert.Equal("Join meeting event processed", result["message"]);
    }

    [Fact]
    public void Legacy_handler_rejects_missing_signature_and_signature_of_another_body()
    {
        var missing = new WebhookHandler(Secret).HandleRequest(Body, new Dictionary<string, string> { ["Content-Type"] = "application/json" });
        Assert.Equal(false, missing["status"]);
        Assert.Equal(400, missing["code"]);
        var other = new WebhookHandler(Secret).HandleRequest(Body, new Dictionary<string, string> { ["X-Signature"] = MeetHourWebhooks.ComputeSignature(Body + "x", Secret) });
        Assert.Equal(false, other["status"]);
        Assert.Equal(400, other["code"]);
    }

    [Fact]
    public void Legacy_handler_rejects_bad_signature()
    {
        var result = new WebhookHandler(Secret).HandleRequest(Body, new Dictionary<string, string> { ["X-Signature"] = "nope" });
        Assert.Equal(false, result["status"]);
        Assert.Equal(400, result["code"]);
    }
}
