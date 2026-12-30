public class GenerateJwt
    {
        public string MeetingId { get; set; }
        public int? ContactId { get; set; }
        public object? UiConfig { get; set; }
        /// <summary>
        /// Optional conference config. customResolution: 720, 480, 360 or 240 lock the quality; 1080 (Full HD) or
        /// 2160 (Ultra HD) set the starting quality and ceiling and need the meeting owner's plan (code 1151).
        /// Any other value answers code 1150.
        /// </summary>
        public object? Config { get; set; }
    
    public GenerateJwt (string meetingId, int? contactId = null, object? uiConfig = null, object? config = null)
        {
            MeetingId = meetingId;
            ContactId = contactId;
            UiConfig = uiConfig;
            Config = config;
        }
    public object Prepare()
    {
        return LegacyBody.WithOptional(new
        {
            meeting_id = MeetingId,
            contact_id = ContactId,
            ui_config = UiConfig,
            config = Config
        });
    }


}