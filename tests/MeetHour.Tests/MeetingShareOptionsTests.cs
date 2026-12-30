using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;

namespace MeetHour.Tests;

/// <summary>presentation_mode, share_audio and share_video: optional 1/0, sent only when set.</summary>
public class MeetingShareOptionsTests
{
    private static readonly string[] Keys = { "presentation_mode", "share_audio", "share_video" };

    private static ScheduleMeeting NewSchedule() =>
        new("Demo", "1234", "UTC", "24-12-2026", "10:00", "AM", 1, true, "Local", durationHr: 1, durationMin: 0);

    [Theory]
    [InlineData("scheduleMeeting")]
    [InlineData("editMeeting")]
    [InlineData("editPersonalMeeting")]
    public void Catalogue_lists_them_as_optional(string name)
    {
        var def = EndpointCatalog.All.Single(e => e.Name == name);
        foreach (var key in Keys)
        {
            Assert.Contains(key, def.Optional);
            Assert.DoesNotContain(key, def.Required);
        }
    }

    [Fact]
    public async Task Legacy_types_send_them_when_set()
    {
        var handler = new MockHandler();
        var service = new MHApiService(new HttpClient(handler));

        var schedule = NewSchedule();
        schedule.PresentationMode = 1;
        schedule.ShareAudio = 0;
        schedule.ShareVideo = 1;
        await service.ScheduleMeeting<JsonElement>("t", schedule);
        await service.EditMeeting<JsonElement>("t", new EditMeeting("MID") { ShareAudio = 1 });

        var sent = JsonNode.Parse(handler.Requests[0].Body!)!.AsObject();
        Assert.Equal(1, (int)sent["presentation_mode"]!);
        Assert.Equal(0, (int)sent["share_audio"]!);
        Assert.Equal(1, (int)sent["share_video"]!);
        Assert.Equal("Demo", (string?)sent["meeting_name"]);

        var edit = JsonNode.Parse(handler.Requests[1].Body!)!.AsObject();
        Assert.Equal(1, (int)edit["share_audio"]!);
        Assert.False(edit.ContainsKey("presentation_mode"));
        Assert.False(edit.ContainsKey("share_video"));
    }

    [Fact]
    public void Legacy_types_leave_them_out_when_not_set_and_keep_every_other_key()
    {
        foreach (var body in new object[] { NewSchedule().Prepare(), new EditMeeting("MID").Prepare() })
        {
            var json = JsonNode.Parse(JsonSerializer.Serialize(body))!.AsObject();
            foreach (var key in Keys) Assert.False(json.ContainsKey(key), key);
        }

        // Same keys, in the same order, as 1.0 sent.
        var scheduleKeys = JsonNode.Parse(JsonSerializer.Serialize(NewSchedule().Prepare()))!.AsObject().Select(kv => kv.Key).ToArray();
        Assert.Equal("meeting_name", scheduleKeys[0]);
        Assert.Equal("weeklyWeekDays", scheduleKeys[scheduleKeys.Length - 1]);
        Assert.Equal(30, scheduleKeys.Length);
    }

    [Fact]
    public async Task New_client_passes_them_through_and_omits_them_when_absent()
    {
        var (client, handler) = Clients.Create();
        await client.Meetings.EditPersonalMeetingAsync(new
        {
            id = 1, meeting_id = "MID", meeting_name = "Room", meeting_description = "", meeting_password = "1234",
            presentation_mode = 0, share_audio = 1, share_video = 0,
        });
        await client.Meetings.EditMeetingAsync(new
        {
            meeting_id = "MID", meeting_date = "24-12-2026", meeting_time = "10:00", meeting_meridiem = "AM",
            duration_hr = 1, duration_min = 0, timezone = "UTC",
        });

        var first = JsonNode.Parse(handler.Requests[0].Body!)!.AsObject();
        Assert.Equal(0, (int)first["presentation_mode"]!);
        Assert.Equal(1, (int)first["share_audio"]!);
        Assert.Equal(0, (int)first["share_video"]!);

        var second = JsonNode.Parse(handler.Requests[1].Body!)!.AsObject();
        foreach (var key in Keys) Assert.False(second.ContainsKey(key), key);
    }
}
