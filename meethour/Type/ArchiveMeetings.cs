public class ArchiveMeetings
{
    /// <summary>The meeting's Meet Hour meeting_id (for example "MH..."), as returned by ScheduleMeeting.</summary>
    public string? MeetingId { get; set; }

    /// <summary>The meeting's internal numeric id. Kept for older code: prefer MeetingId.</summary>
    public int? Id { get; set; }

    /// <summary>1 to send a calendar update to the attendees, 0 not to.</summary>
    public int? SendCalendarInvite { get; set; }

    /// <summary>Archive the meeting with this meeting_id.</summary>
    public ArchiveMeetings(string meetingId)
    {
        MeetingId = meetingId;
    }

    /// <summary>Archive by the internal numeric id. Prefer ArchiveMeetings(string meetingId).</summary>
    public ArchiveMeetings(
        int? id1 = null)
    {
        Id = id1;
    }

    public object Prepare()
    {
        var body = new Dictionary<string, object?>();
        if (!string.IsNullOrEmpty(MeetingId))
        {
            body["meeting_id"] = MeetingId;
        }
        else if (Id != null)
        {
            body["id"] = Id;
        }
        if (SendCalendarInvite != null)
        {
            body["send_calendar_invite"] = SendCalendarInvite;
        }
        return body;
    }

}
