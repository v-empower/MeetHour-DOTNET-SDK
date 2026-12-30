using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;

namespace MeetHour.Tests;

/// <summary>video_quality ("auto", "1080", "2160" or ""): optional, sent only when set.</summary>
public class MeetingVideoQualityTests
{
    private static ScheduleMeeting NewSchedule() =>
        new("Demo", "1234", "UTC", "24-12-2026", "10:00", "AM", 1, true, "Local", durationHr: 1, durationMin: 0);

    [Fact]
    public async Task Legacy_types_send_it_when_set()
    {
        var handler = new MockHandler();
        var service = new MHApiService(new HttpClient(handler));

        var schedule = NewSchedule();
        schedule.VideoQuality = "1080";
        await service.ScheduleMeeting<JsonElement>("t", schedule);
        await service.EditMeeting<JsonElement>("t", new EditMeeting("MID") { VideoQuality = "" });

        var sent = JsonNode.Parse(handler.Requests[0].Body!)!.AsObject();
        Assert.Equal("1080", (string?)sent["video_quality"]);
        Assert.Equal("Demo", (string?)sent["meeting_name"]);

        // "" (use the account's Config Settings) is a value, so it is sent.
        var edit = JsonNode.Parse(handler.Requests[1].Body!)!.AsObject();
        Assert.Equal("", (string?)edit["video_quality"]);
    }

    [Fact]
    public void Legacy_types_leave_it_out_when_not_set()
    {
        foreach (var body in new object[] { NewSchedule().Prepare(), new EditMeeting("MID").Prepare() })
        {
            var json = JsonNode.Parse(JsonSerializer.Serialize(body))!.AsObject();
            Assert.False(json.ContainsKey("video_quality"));
        }
    }
}
