using System;

namespace MeetHour
{
    /// <summary>
    /// Settings for a <see cref="MeetHourClient"/>. Every value is per client instance.
    /// </summary>
    public sealed class MeetHourClientOptions
    {
        /// <summary>Default API host.</summary>
        public const string DefaultBaseUrl = "https://api.meethour.io";

        /// <summary>Default API version used for versioned endpoints.</summary>
        public const string DefaultApiVersion = "v1.2";

        /// <summary>API host, without a trailing slash. Default <c>https://api.meethour.io</c>.</summary>
        public string BaseUrl { get; set; } = DefaultBaseUrl;

        /// <summary>API version for versioned endpoints. Default <c>v1.2</c>.</summary>
        public string ApiVersion { get; set; } = DefaultApiVersion;

        /// <summary>Per-request timeout. Default 30 seconds.</summary>
        public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(30);

        /// <summary>Bearer token sent with authenticated requests.</summary>
        public string? AccessToken { get; set; }

        /// <summary>OAuth client id. Used by login, refresh, forgot password and auto-refresh.</summary>
        public string? ClientId { get; set; }

        /// <summary>OAuth client secret. Used by login, refresh, forgot password and auto-refresh.</summary>
        public string? ClientSecret { get; set; }

        /// <summary>Refresh token. With <see cref="ClientId"/> and <see cref="ClientSecret"/> it enables one automatic refresh on HTTP 401.</summary>
        public string? RefreshToken { get; set; }

        /// <summary>Turn the single automatic refresh-and-retry on HTTP 401 on or off. Default on.</summary>
        public bool AutoRefresh { get; set; } = true;

        internal MeetHourClientOptions Clone() => (MeetHourClientOptions)MemberwiseClone();
    }
}
