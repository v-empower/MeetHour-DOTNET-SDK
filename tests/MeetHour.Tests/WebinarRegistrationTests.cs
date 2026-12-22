using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Xunit;

namespace MeetHour.Tests;

/// <summary>A multipart part as the server would see it.</summary>
public sealed record FormPart(string Name, string? FileName, string? ContentType, byte[] Bytes)
{
    public string Text => Encoding.UTF8.GetString(Bytes);
}

/// <summary>Records multipart requests part by part (and JSON requests as text).</summary>
public sealed class FormHandler : HttpMessageHandler
{
    private readonly Queue<(HttpStatusCode Status, string Body)> _responses = new();
    public List<List<FormPart>?> Forms { get; } = new();
    public List<string?> MediaTypes { get; } = new();
    public List<string?> Jsons { get; } = new();
    public List<string?> Auth { get; } = new();
    public List<string> Urls { get; } = new();

    public FormHandler Respond(HttpStatusCode status, string body)
    {
        _responses.Enqueue((status, body));
        return this;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Urls.Add(request.RequestUri!.ToString());
        Auth.Add(request.Headers.Authorization?.ToString());
        MediaTypes.Add(request.Content?.Headers.ContentType?.MediaType);
        if (request.Content is MultipartFormDataContent form)
        {
            var parts = new List<FormPart>();
            foreach (var part in form)
            {
                var cd = part.Headers.ContentDisposition!;
                parts.Add(new FormPart(cd.Name!.Trim('"'), cd.FileName?.Trim('"'), part.Headers.ContentType?.MediaType, await part.ReadAsByteArrayAsync()));
            }
            Forms.Add(parts);
            Jsons.Add(null);
        }
        else
        {
            Forms.Add(null);
            Jsons.Add(request.Content == null ? null : await request.Content.ReadAsStringAsync());
        }

        var (status, body) = _responses.Count > 0 ? _responses.Dequeue() : (HttpStatusCode.OK, "{\"success\":true}");
        var media = body.TrimStart().StartsWith("{") ? "application/json" : "text/csv";
        return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, media) };
    }
}

public class WebinarRegistrationTests
{
    private static (MeetHourClient Client, FormHandler Handler) Create(MeetHourClientOptions? options = null)
    {
        var handler = new FormHandler();
        return (new MeetHourClient(new HttpClient(handler), options ?? new MeetHourClientOptions { AccessToken = "token-1" }), handler);
    }

    private static readonly byte[] Png = { 0x89, 0x50, 0x4E, 0x47, 1, 2, 3 };

    [Theory]
    [InlineData("viewRegistration", "webinar/registration/view")]
    [InlineData("updateRegistration", "webinar/registration/update")]
    [InlineData("viewRegistrant", "webinar/registrants/view")]
    [InlineData("deleteRegistrants", "webinar/registrants/delete")]
    [InlineData("resendRegistrantEmail", "webinar/registrants/resend")]
    [InlineData("importRegistrants", "webinar/registrants/import")]
    [InlineData("listWebinarPayments", "webinar/payments/list")]
    [InlineData("listParticipants", "webinar/participants/list")]
    [InlineData("updateParticipant", "webinar/participants/update")]
    [InlineData("removeParticipant", "webinar/participants/remove")]
    public async Task New_webinar_methods_post_json_to_their_paths(string name, string path)
    {
        var (client, handler) = Create();
        var method = typeof(WebinarsService).GetMethod(Spec.Pascal(name) + "Async")!;
        await (Task)method.Invoke(client.Webinars, new object?[] { new Dictionary<string, object?> { ["room"] = "r1", ["email"] = "a@b.c" }, CancellationToken.None })!;

        Assert.Equal("https://api.meethour.io/api/v1.2/" + path, handler.Urls[0]);
        Assert.Equal("application/json", handler.MediaTypes[0]);
        Assert.Equal("Bearer token-1", handler.Auth[0]);
        var sent = JsonNode.Parse(handler.Jsons[0]!)!;
        Assert.Equal("r1", (string?)sent["room"]);
        Assert.Equal("a@b.c", (string?)sent["email"]);
    }

    [Fact]
    public async Task Bodies_for_registrants_participants_and_schedule()
    {
        var (client, handler) = Create();
        await client.Webinars.DeleteRegistrantsAsync(new { meeting_id = "M1", registrant_ids = new[] { 3, 4 } });
        await client.Webinars.ImportRegistrantsAsync(new { room = "r1", registrants = new[] { new { email = "x@y.z", first_name = "X" } }, contact_group_id = 9 });
        await client.Webinars.AddParticipantAsync(new { room = "r1", name = "Ana", role = "panelist", initial_destination = "backstage", notify = false });
        await client.Webinars.ScheduleWebinarAsync(new
        {
            startAt = "2026-12-30T10:00:00Z", endAt = "2026-12-30T11:00:00Z", notify = true,
            registration = new { mode = "page", capacity = 100, questions = new[] { new { label = "Company", type = "text", required = true } } },
        });

        Assert.Equal(new[] { 3, 4 }, JsonNode.Parse(handler.Jsons[0]!)!["registrant_ids"]!.AsArray().Select(n => (int)n!).ToArray());
        Assert.Equal("x@y.z", (string?)JsonNode.Parse(handler.Jsons[1]!)!["registrants"]![0]!["email"]);
        var add = JsonNode.Parse(handler.Jsons[2]!)!;
        Assert.Equal("panelist", (string?)add["role"]);
        Assert.False((bool)add["notify"]!);
        Assert.Equal("https://api.meethour.io/api/v1.2/webinar/participants/add", handler.Urls[2]);
        var schedule = JsonNode.Parse(handler.Jsons[3]!)!;
        Assert.True((bool)schedule["notify"]!);
        Assert.Equal("Company", (string?)schedule["registration"]!["questions"]![0]!["label"]);
    }

    [Fact]
    public async Task Add_participant_requires_name_and_role()
    {
        var (client, handler) = Create();
        var ex = await Assert.ThrowsAsync<MeetHourValidationException>(() => client.Webinars.AddParticipantAsync(new { room = "r1", email = "a@b.c" }));
        Assert.Equal(new[] { "name", "role" }, ex.MissingFields);
        Assert.Empty(handler.Urls);
    }

    [Fact]
    public void Participant_methods_are_marked_pending()
    {
        foreach (var name in new[] { "listParticipants", "addParticipant", "updateParticipant", "removeParticipant" })
            Assert.Equal("portal PR #1581", EndpointCatalog.All.Single(e => e.Name == name).Pending);
        Assert.Null(EndpointCatalog.ViewRegistration.Pending);
    }

    [Fact]
    public async Task Update_registration_without_a_file_sends_nested_json()
    {
        var (client, handler) = Create();
        await client.Webinars.UpdateRegistrationAsync(new Dictionary<string, object?>
        {
            ["room"] = "r1",
            ["landing"] = new Dictionary<string, object?> { ["tagline"] = "Hi" },
            ["price"] = null,
        });
        Assert.Equal("application/json", handler.MediaTypes[0]);
        var sent = JsonNode.Parse(handler.Jsons[0]!)!.AsObject();
        Assert.Equal("Hi", (string?)sent["landing"]!["tagline"]);
        Assert.True(sent.ContainsKey("price") && sent["price"] == null);
    }

    [Fact]
    public async Task Update_registration_with_a_banner_is_multipart_with_bracket_fields()
    {
        var (client, handler) = Create();
        await client.Webinars.UpdateRegistrationAsync(new Dictionary<string, object?>
        {
            ["room"] = "r1",
            ["mode"] = "page",
            ["capacity"] = 250,
            ["show_speakers"] = true,
            ["show_host"] = false,
            ["closes_at"] = null,
            ["fields"] = new Dictionary<string, object?> { ["phone"] = "optional", ["org"] = "required" },
            ["questions"] = new[]
            {
                new Dictionary<string, object?> { ["label"] = "Size", ["type"] = "select", ["required"] = true, ["options"] = new[] { "S", "M" } },
            },
            ["price"] = new Dictionary<string, object?> { ["amount"] = 49.5, ["currency"] = "usd" },
            ["reminders"] = new[] { 1440, 60 },
            ["banner"] = MeetHourFile.FromBytes(Png, "banner.png"),
        });

        Assert.Equal("multipart/form-data", handler.MediaTypes[0]);
        var form = handler.Forms[0]!;
        string Field(string name) => form.Single(p => p.Name == name).Text;
        Assert.Equal("r1", Field("room"));
        Assert.Equal("page", Field("mode"));
        Assert.Equal("250", Field("capacity"));
        Assert.Equal("1", Field("show_speakers"));
        Assert.Equal("0", Field("show_host"));
        Assert.Equal("", Field("closes_at"));
        Assert.Equal("optional", Field("fields[phone]"));
        Assert.Equal("required", Field("fields[org]"));
        Assert.Equal("Size", Field("questions[0][label]"));
        Assert.Equal("1", Field("questions[0][required]"));
        Assert.Equal("M", Field("questions[0][options][1]"));
        Assert.Equal("49.5", Field("price[amount]"));
        Assert.Equal("60", Field("reminders[1]"));

        var banner = form.Single(p => p.Name == "banner");
        Assert.Equal("banner.png", banner.FileName);
        Assert.Equal("image/png", banner.ContentType);
        Assert.Equal(Png, banner.Bytes);
        Assert.Null(form.Single(p => p.Name == "room").FileName);
    }

    [Fact]
    public async Task Upload_media_accepts_path_fileinfo_stream_bytes_and_anonymous_objects()
    {
        var path = Path.Combine(Path.GetTempPath(), "mh-sdk-test-" + Guid.NewGuid().ToString("N") + ".jpg");
        File.WriteAllBytes(path, Png);
        try
        {
            var (client, handler) = Create();
            await client.Webinars.UploadRegistrationMediaAsync(new Dictionary<string, object?> { ["room"] = "r1", ["kind"] = "photo", ["file"] = path });
            await client.Webinars.UploadRegistrationMediaAsync(new Dictionary<string, object?> { ["room"] = "r1", ["kind"] = "photo", ["file"] = new FileInfo(path) });
            using (var stream = new MemoryStream(Png))
                await client.Webinars.UploadRegistrationMediaAsync(new Dictionary<string, object?> { ["room"] = "r1", ["kind"] = "image", ["file"] = MeetHourFile.FromStream(stream, "about.webp") });
            await client.Webinars.UploadRegistrationMediaAsync(new Dictionary<string, object?> { ["room"] = "r1", ["kind"] = "image", ["file"] = Png });
            await client.Webinars.UploadRegistrationMediaAsync(new { room = "r1", kind = "video", file = MeetHourFile.FromBytes(Png, "hero.mp4") });

            Assert.All(handler.MediaTypes, m => Assert.Equal("multipart/form-data", m));
            Assert.All(handler.Urls, u => Assert.Equal("https://api.meethour.io/api/v1.2/webinar/registration/media", u));
            FormPart FilePart(int i) => handler.Forms[i]!.Single(p => p.Name == "file");

            Assert.Equal(Path.GetFileName(path), FilePart(0).FileName);
            Assert.Equal("image/jpeg", FilePart(0).ContentType);
            Assert.Equal(Png, FilePart(1).Bytes);
            Assert.Equal("image/webp", FilePart(2).ContentType);
            Assert.Equal("file", FilePart(3).FileName);
            Assert.Equal("application/octet-stream", FilePart(3).ContentType);
            Assert.Equal("video/mp4", FilePart(4).ContentType);
            Assert.Equal("video", handler.Forms[4]!.Single(p => p.Name == "kind").Text);
            Assert.Equal("photo", handler.Forms[0]!.Single(p => p.Name == "kind").Text);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task Upload_media_requires_kind_and_file()
    {
        var (client, handler) = Create();
        var ex = await Assert.ThrowsAsync<MeetHourValidationException>(() => client.Webinars.UploadRegistrationMediaAsync(new Dictionary<string, object?> { ["room"] = "r1" }));
        Assert.Equal(new[] { "kind", "file" }, ex.MissingFields);
        Assert.Empty(handler.Urls);
    }

    [Fact]
    public async Task Upload_error_raises_api_exception()
    {
        var (client, handler) = Create();
        handler.Respond((HttpStatusCode)422, "{\"success\":false,\"code\":422,\"message\":\"The file could not be uploaded.\"}");
        var ex = await Assert.ThrowsAsync<MeetHourApiException>(() =>
            client.Webinars.UploadRegistrationMediaAsync(new Dictionary<string, object?> { ["room"] = "r1", ["kind"] = "image", ["file"] = MeetHourFile.FromBytes(Png, "a.png") }));
        Assert.Equal(422, ex.Status);
        Assert.Equal("The file could not be uploaded.", ex.Message);
    }

    [Fact]
    public async Task Multipart_upload_is_resent_after_auto_refresh()
    {
        var (client, handler) = Create(new MeetHourClientOptions { AccessToken = "OLD", RefreshToken = "RT", ClientId = "c", ClientSecret = "s" });
        handler.Respond(HttpStatusCode.Unauthorized, "{\"message\":\"Unauthenticated.\"}")
               .Respond(HttpStatusCode.OK, "{\"access_token\":\"NEW\"}")
               .Respond(HttpStatusCode.OK, "{\"success\":true,\"url\":\"https://cdn/x.png\",\"kind\":\"image\"}");

        var result = await client.Webinars.UploadRegistrationMediaAsync(new Dictionary<string, object?> { ["room"] = "r1", ["kind"] = "image", ["file"] = MeetHourFile.FromBytes(Png, "a.png") });

        Assert.Equal("https://cdn/x.png", result.GetProperty("url").GetString());
        Assert.Equal("Bearer NEW", handler.Auth[2]);
        Assert.Equal(Png, handler.Forms[2]!.Single(p => p.Name == "file").Bytes);
    }

    [Fact]
    public async Task Export_returns_csv_text()
    {
        var (client, handler) = Create();
        const string csv = "first_name,last_name,email\nAna,Lee,ana@example.com\n";
        handler.Respond(HttpStatusCode.OK, csv);

        var text = await client.Webinars.ExportRegistrantsAsync(new { room = "r1" });

        Assert.Equal(csv, text);
        Assert.Equal("https://api.meethour.io/api/v1.2/webinar/registrants/export", handler.Urls[0]);
        Assert.Equal("r1", (string?)JsonNode.Parse(handler.Jsons[0]!)!["room"]);
    }

    [Fact]
    public async Task Export_errors_raise_api_exception()
    {
        var (client, handler) = Create();
        handler.Respond(HttpStatusCode.Forbidden, "{\"success\":false,\"code\":403,\"message\":\"Not your webinar.\"}")
               .Respond(HttpStatusCode.OK, "{\"success\":false,\"code\":404,\"message\":\"Webinar not found.\"}")
               .Respond(HttpStatusCode.InternalServerError, "Server Error");

        var forbidden = await Assert.ThrowsAsync<MeetHourApiException>(() => client.ExportRegistrantsAsync(new { room = "r1" }));
        Assert.Equal(403, forbidden.Status);
        Assert.Equal("Not your webinar.", forbidden.Message);

        var notFound = await Assert.ThrowsAsync<MeetHourApiException>(() => client.ExportRegistrantsAsync(new { room = "r1" }));
        Assert.Equal(200, notFound.Status);
        Assert.Equal("404", notFound.Code);

        var server = await Assert.ThrowsAsync<MeetHourApiException>(() => client.ExportRegistrantsAsync(new { room = "r1" }));
        Assert.Equal(500, server.Status);
        Assert.Equal("Server Error", server.Body);
    }
}
