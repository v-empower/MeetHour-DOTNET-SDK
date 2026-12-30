using System.Text.Json.Nodes;
using Xunit;

namespace MeetHour.Tests;

/// <summary>Visitors mode was removed from meetings; the API accepts and ignores the old fields.</summary>
public class VisitorsModeRemovalTests
{
    private static readonly string[] Removed = { "enable_visitors_mode", "visitors_toggle_mode", "visitors_auto_promote" };

    [Theory]
    [InlineData("scheduleMeeting")]
    [InlineData("editMeeting")]
    public void Meeting_endpoints_no_longer_list_visitors_fields(string name)
    {
        var def = EndpointCatalog.All.Single(e => e.Name == name);
        foreach (var key in Removed)
        {
            Assert.DoesNotContain(key, def.Optional);
            Assert.DoesNotContain(key, def.Required);
        }
    }

    [Fact]
    public void Unrelated_fields_are_unchanged()
    {
        Assert.Contains("allow_join_before_host", EndpointCatalog.EditMeeting.Optional);
        Assert.Contains("visitorsToggleMode", EndpointCatalog.ScheduleWebinar.Optional);
        Assert.Contains("setup", EndpointCatalog.ScheduleWebinar.Optional);
    }

    [Fact]
    public async Task Old_callers_still_work_because_extra_keys_pass_through()
    {
        // Code written against the earlier catalogue keeps compiling and running; the server ignores the keys.
        var (client, handler) = Clients.Create();
        await client.Meetings.EditMeetingAsync(new Dictionary<string, object?>
        {
            ["meeting_id"] = "MID", ["meeting_date"] = "24-12-2026", ["meeting_time"] = "10:00", ["meeting_meridiem"] = "AM",
            ["duration_hr"] = 1, ["duration_min"] = 0, ["timezone"] = "UTC",
            ["enable_visitors_mode"] = 1,
        });
        Assert.Equal(1, (int)JsonNode.Parse(handler.Requests[0].Body!)!["enable_visitors_mode"]!);
    }
}
