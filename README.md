# MeetHour-DOTNET-SDK

![Meet Hour](https://raw.githubusercontent.com/v-empower/MeetHour-DOTNET-SDK/master/logo.png)

[Meet Hour - 100% free video conference solution](https://meethour.io)
Meet Hour is 100% free video conference solution with End to End Encrypted and many other features such as lobby mode, Donor box & Click&Pledge Connect for fundraising, Video call recording, Youtube Live Stream etc.

# Features:

    ✅  Free Unlimited Time Group Video Conference
    ✅  Upto 100 Participants Group Meeting
    ✅  Free Video Conference Recording
    ✅  YouTube Live Stream
    ✅  Raise funds via Click&Pledge Connect & DonorBox
    ✅  Virtual Background
    ✅  Live Pad
    ✅  Screensharing on Desktop & Mobile and many other features.

# Try out one free session -

    1. Website - https://meethour.io
    2. Android - https://bit.ly/2U239ll
    3. iOS - https://apple.co/3k8Rpbn

![Meet Hour ASP.NET Core example on this SDK](https://raw.githubusercontent.com/v-empower/MeetHour-DOTNET-SDK/master/screenshot.png)

The [ASP.NET Core example](https://github.com/v-empower/MeetHour-Web-MobileSDKs/tree/master/Web/Dotnet/Asp/MeethourExample-Asp)
built on this SDK, run against sample data.

## Install (latest version - 1.1.0)

```bash
dotnet add package meethour --version 1.1.0
```

NuGet: https://www.nuget.org/packages/meethour/

Until 1.1.0 is on nuget.org, build the package from the master branch into a local folder and add that folder as a
package source:

```bash
git clone -b master https://github.com/v-empower/MeetHour-DOTNET-SDK.git
dotnet pack MeetHour-DOTNET-SDK/meethour/meethour.csproj -c Release -o local-packages
dotnet nuget add source "$PWD/local-packages" --name meethour-local
```

A plain `dotnet pack` needs the .NET 11 SDK; with only the .NET 10 SDK add `-p:TargetFrameworks=net10.0`.

| Target | Used by |
|---|---|
| `net11.0` | .NET 11 (latest) and newer |
| `net10.0` | .NET 10 (current LTS) |
| `netstandard2.0` | .NET Framework 4.6.2+, .NET Core 2.0+, .NET 5–9, Mono, Unity and other older runtimes |

CI runs the tests on .NET 11 and .NET 10 (Linux, Windows, macOS) and on .NET Framework 4.7.2 (Windows).

API documentation: https://docs.v-empower.com/docs/MeetHour-API/

Example app (ASP.NET Core): https://github.com/v-empower/MeetHour-Web-MobileSDKs/tree/master/Web/Dotnet/Asp/MeethourExample-Asp

## Quick start

1. Sign up at https://meethour.io for the Developer plan (or higher). The free trial is 2 days without a card, or 5 days if you add a card. Then copy your client id and secret from **Developers** in the dashboard.
2. Create one `MeetHourClient`, log in, and call any endpoint.

```csharp
using MeetHour;

using var client = new MeetHourClient(new MeetHourClientOptions
{
    ClientId = "<CLIENT_ID>",
    ClientSecret = "<CLIENT_SECRET>",
});

// Stores the access and refresh token on the client.
await client.LoginAsync("<EMAIL>", "<PASSWORD>");

var meeting = await client.Meetings.ScheduleMeetingAsync(new
{
    meeting_name = "Weekly sync",
    passcode = "123456",
    meeting_date = "24-12-2026",
    meeting_time = "10:30",
    meeting_meridiem = "AM",
    duration_hr = 1,
    duration_min = 0,
    timezone = "Asia/Kolkata",
    send_calendar_invite = 1,
});

var meetingId = meeting.GetProperty("data").GetProperty("meeting_id").GetString();
var jwt = await client.Meetings.GenerateJwtAsync(new { meeting_id = meetingId });
Console.WriteLine(jwt.GetProperty("jwt").GetString());
```

Every endpoint is reachable two ways, grouped by module or flat on the client:

```csharp
await client.Meetings.UpcomingMeetingsAsync(new { limit = 10, page = 1 });
await client.UpcomingMeetingsAsync(new { limit = 10, page = 1 });   // same call
```

### Request bodies

Each method takes `object? body` and a `CancellationToken`. The body can be:

- an anonymous object: `new { meeting_id = "abc" }`
- a dictionary: `new Dictionary<string, object?> { ["meeting_id"] = "abc" }`
- a `JsonObject` / `JsonElement`
- your own record or class (use `[JsonPropertyName("meeting_id")]` for snake_case names; needs reflection-based serialization, see [Native AOT](#native-aot-trimming-and-file-based-apps))
- the `Prepare()` output of the 1.0 `Type` classes, e.g. `new ViewMeeting("abc").Prepare()`

Required fields are checked before anything is sent; a missing or `null` one throws `MeetHourValidationException` listing them. Keys the SDK does not know about are sent as given, so new API fields work without an SDK update.

### Responses

Methods return `Task<JsonElement>`: the decoded JSON exactly as the API returned it.

```csharp
var list = await client.Contacts.ListContactsAsync(new { limit = 20, page = 1 });
foreach (var c in list.GetProperty("contacts").EnumerateArray())
    Console.WriteLine(c.GetProperty("email").GetString());
```

### Full HD / Ultra HD video

`ScheduleMeeting` and `EditMeeting` have an optional `VideoQuality`: `"1080"` (Full HD), `"2160"` (Ultra HD / 4K), `"auto"`, or `""` to use the account's Config Settings. Leave it `null` on edit to keep the saved value. Full HD / Ultra HD need the meeting owner's plan (Developer, Webinar, Enterprise or Enterprise Self Host) or exclusive access from Meet Hour; otherwise the API answers code `1151` (an unknown value answers `1152`).

```csharp
var meeting = new ScheduleMeeting("Product demo", "123456", "America/New_York", "15-01-2027", "10:00", "AM", 0, false, "Dropbox");
meeting.VideoQuality = "1080"; // Full HD
var result = await apiService.ScheduleMeeting<ScheduleMeetingResponse>(token, meeting);
if (result.code == 1151)
    Console.WriteLine("This plan does not include Full HD / Ultra HD");

// Start a join token in Ultra HD: a starting quality and ceiling, not a lock
// (720, 480, 360 or 240 still lock the meeting to that quality).
var jwtObject = new GenerateJwt("meeting_id", config: new { customResolution = 2160 });
var jwtResponse = await apiService.GenerateJwt<GenerateJwtResponse>(token, jwtObject);
```

In the meeting, Ultra HD is used only in one-to-one calls and Full HD for up to two videos at once; the quality steps down automatically on hot or slow devices, on cameras that cannot capture it and on slow connections. The mobile apps receive Full HD but never send it.

### Presentation mode, share audio, share video

`ScheduleMeetingAsync`, `EditMeetingAsync` and `EditPersonalMeetingAsync` accept three optional switches, each `1` (on) or `0` (off):

| Field | Meaning |
|---|---|
| `presentation_mode` | Presentation mode in the meeting |
| `share_audio` | Participants can share audio |
| `share_video` | Participants can share video |

Leave a field out to use the default: on when scheduling, unchanged when editing. They can also be sent as `meeting_settings` keys (`PRESENTATION_MODE`, `SHARE_AUDIO`, `SHARE_VIDEO`) or as `options[]` entries; leaving a key out of `options[]` does not turn it off. `ViewMeetingAsync` and `PersonalRoomAsync` return them under `meeting.settings`, and `GetAvailableFeaturesAsync` lists them.

```csharp
await client.Meetings.EditMeetingAsync(new
{
    meeting_id = meetingId,
    meeting_date = "24-12-2026", meeting_time = "10:30", meeting_meridiem = "AM",
    duration_hr = 1, duration_min = 0, timezone = "Asia/Kolkata",
    share_video = 0,          // turn video sharing off, leave the others as they are
});
```

The 1.0 `ScheduleMeeting` and `EditMeeting` types have matching `PresentationMode`, `ShareAudio` and `ShareVideo` properties (`int?`, sent only when set).

These fields need a Meet Hour server with presentation mode support; an older server ignores them.

### Uploads and CSV exports

`UpdateRegistrationAsync` (`banner`) and `UploadRegistrationMediaAsync` (`file`) take files. A file field accepts a `MeetHourFile` (`FromPath`, `FromBytes`, `FromStream`), a file path, a `FileInfo`, a `Stream` or a `byte[]`. When a file is present the request is sent as `multipart/form-data`: the file as a file part and every other field as a form field, with nested objects and arrays in bracket notation (`questions[0][label]`), booleans as `1`/`0` and `null` as an empty value. Without a file the request is JSON as usual.

```csharp
// Registration page with a banner, questions, a price (in major units) and reminders.
await client.Webinars.UpdateRegistrationAsync(new Dictionary<string, object?>
{
    ["room"] = room,
    ["mode"] = "page",
    ["capacity"] = 200,
    ["closes_at"] = "2026-12-30T09:00:00Z", // UTC
    ["questions"] = new[]
    {
        new Dictionary<string, object?> { ["label"] = "Company", ["type"] = "text", ["required"] = true },
    },
    ["price"] = new Dictionary<string, object?> { ["amount"] = 49, ["currency"] = "usd", ["gateway"] = "stripe" },
    ["reminders"] = new[] { 1440, 60 },
    ["banner"] = MeetHourFile.FromPath("banner.png"),
});

var media = await client.Webinars.UploadRegistrationMediaAsync(new Dictionary<string, object?>
{
    ["room"] = room, ["kind"] = "photo", ["file"] = MeetHourFile.FromPath("speaker.jpg"),
});
var photoUrl = media.GetProperty("url").GetString();
```

`ExportRegistrantsAsync` returns the CSV as a `string`. Errors on these endpoints still throw `MeetHourApiException`.

```csharp
string csv = await client.Webinars.ExportRegistrantsAsync(new { room });
File.WriteAllText("registrants.csv", csv);
```

### Native AOT, trimming and file-based apps

The `net10.0` and `net11.0` builds are marked `IsAotCompatible` and `IsTrimmable`, and the SDK does not use reflection-based JSON serialization for its own work. That matters for Native AOT, trimmed apps and .NET file-based apps (`dotnet run app.cs`, which default to `PublishAot=true`), where reflection-based serialization is switched off.

In those apps, pass request bodies as one of these, which are converted without reflection:

- `IDictionary<string, object?>` (values can be strings, numbers, booleans, `DateTime`, `Guid`, enums, arrays, lists, nested dictionaries, `JsonNode` or `null`)
- `JsonObject` / `JsonNode`
- `JsonElement`
- JSON text (`string`)
- `MeetHourFile` (or `byte[]`) values in file fields
- the `Prepare()` output of the 1.0 `Type` classes

```csharp
await client.Meetings.ScheduleMeetingAsync(new Dictionary<string, object?>
{
    ["meeting_name"] = "Weekly sync",
    ["passcode"] = "123456",
    ["meeting_date"] = "24-12-2026",
    ["meeting_time"] = "10:30",
    ["meeting_meridiem"] = "AM",
    ["duration_hr"] = 1,
    ["duration_min"] = 0,
    ["timezone"] = "Asia/Kolkata",
});
```

Anonymous objects, records and classes still work wherever reflection-based serialization is enabled (the default for normal apps). With it off, they throw `NotSupportedException` telling you to pass a dictionary or `JsonNode`. Responses are `JsonElement` and webhooks are parsed with `JsonDocument`, so neither needs reflection. The obsolete `MHApiService` deserializes into generic types with reflection and is annotated `[RequiresUnreferencedCode]` / `[RequiresDynamicCode]`; use `MeetHourClient` instead in AOT apps.

`samples/AotSmoke` (Native AOT console app) and `samples/FileBasedApp/app.cs` exercise this with reflection-based serialization off, and CI publishes and runs them on .NET 10 and .NET 11.

## Client options

| Option | Default | Notes |
|---|---|---|
| `BaseUrl` | `https://api.meethour.io` | Per client instance. |
| `ApiVersion` | `v1.2` | Versioned paths go to `{BaseUrl}/api/{ApiVersion}/…`; `oauth/token` and `api/v1.3/…` go to `{BaseUrl}/…`. |
| `Timeout` | 30 s | Applied per request. |
| `AccessToken` | — | Sent as `Authorization: Bearer …` on authenticated endpoints. Also settable later via `client.AccessToken`. |
| `ClientId`, `ClientSecret` | — | Filled into login, refresh token and forgot password when you leave them out of the body. |
| `RefreshToken` | — | With client id and secret, enables one automatic refresh and retry on HTTP 401. |
| `AutoRefresh` | `true` | Turn the automatic refresh off. |

Tokens returned by login or refresh are stored on the client. Subscribe to `client.TokensUpdated` to persist them.

### Using IHttpClientFactory / dependency injection

```csharp
services.AddHttpClient("meethour");
services.AddSingleton(sp => new MeetHourClient(
    sp.GetRequiredService<IHttpClientFactory>().CreateClient("meethour"),
    new MeetHourClientOptions { ClientId = "...", ClientSecret = "...", RefreshToken = "..." }));
```

A supplied `HttpClient` is never disposed or reconfigured by the SDK.

## Errors

| Exception | When | Useful members |
|---|---|---|
| `MeetHourApiException` | HTTP status ≥ 400, HTTP 2xx with `"success": false`, or a login/refresh response without an `access_token` (wrong credentials come back as HTTP 200 with `"error": "invalid_grant"`) | `Status`, `Code`, `Message`, `Errors`, `Body` |
| `MeetHourNetworkException` | No response: DNS/connection/TLS failure or timeout | `InnerException` |
| `MeetHourValidationException` | Required fields missing, before sending | `Endpoint`, `MissingFields` |
| `OperationCanceledException` | Your `CancellationToken` was cancelled | |

```csharp
try
{
    await client.Meetings.ViewMeetingAsync(new { meeting_id = "unknown" });
}
catch (MeetHourApiException ex)
{
    Console.WriteLine($"{ex.Status} {ex.Code}: {ex.Message}");
    if (ex.Errors is { } errors) Console.WriteLine(errors);
}
```

## Webhooks

Meet Hour signs each webhook with the `X-Signature` header: the hex HMAC-SHA256 of the raw request body, keyed with your webhook signing secret. Verify it against the raw body, before any JSON parsing.

```csharp
app.MapPost("/meethour/webhook", async (HttpRequest request) =>
{
    using var reader = new StreamReader(request.Body);
    var rawBody = await reader.ReadToEndAsync();
    var signature = request.Headers[MeetHourWebhooks.SignatureHeader].ToString();

    if (!MeetHourWebhooks.VerifySignature(rawBody, signature, "<SIGNING_SECRET>"))
        return Results.Unauthorized();

    var evt = MeetHourWebhooks.ParseEvent(rawBody);
    switch (evt.EventType)
    {
        case "join_meeting": /* evt.Data */ break;
        case "exit_meeting": break;
        case "save_meeting_recording": break;
    }
    return Results.Ok();
});
```

`MeetHourWebhooks.ConstructEvent(rawBody, signature, secret)` does both steps and throws `MeetHourWebhookException` on a bad signature or body. The comparison runs in constant time. The 1.0 `meethour.webhook.WebhookHandler` still works and now reads the `X-Signature` header.

## Endpoints

All 114 public v1.2 endpoints. Endpoints used only by Meet Hour's own apps and conference servers (registration, social login, verification codes, moderator options and similar) are private and not part of the SDK. The list is generated from [`spec/endpoints.json`](spec/endpoints.json); a unit test fails if any entry has no SDK method.

#### Auth (`client.Auth`)

| Method | HTTP | Path | Required fields |
|---|---|---|---|
| `LoginAsync` | POST | `/oauth/token` | `client_id`, `client_secret`, `username`, `password` |
| `RefreshTokenAsync` | POST | `/oauth/token` | `client_id`, `client_secret`, `refresh_token` |
| `ForgotPasswordAsync` | POST | `/api/v1.2/forgotpassword` | `client_id`, `client_secret`, `email` |

#### Meetings (`client.Meetings`)

| Method | HTTP | Path | Required fields |
|---|---|---|---|
| `GenerateJwtAsync` | POST | `/api/v1.2/getjwt` | `meeting_id` |
| `UpcomingMeetingsAsync` | POST | `/api/v1.2/meeting/upcomingmeetings` | — |
| `CompletedMeetingsAsync` | POST | `/api/v1.2/meeting/completedmeetings` | — |
| `MissedMeetingsAsync` | POST | `/api/v1.2/meeting/missedmeetings` | — |
| `PersonalRoomAsync` | POST | `/api/v1.2/meeting/personalroom` | — |
| `DeleteMeetingAsync` | POST | `/api/v1.2/meeting/deletemeeting` | `meeting_id` |
| `RemoveAttendeeAsync` | POST | `/api/v1.2/meeting/removeAttendeeMeeting` | `id` |
| `ScheduleMeetingAsync` | POST | `/api/v1.2/meeting/schedulemeeting` | `duration_hr`, `duration_min`, `meeting_date`, `meeting_meridiem`, `meeting_name`, `meeting_time`, `passcode`, `timezone` |
| `EditMeetingAsync` | POST | `/api/v1.2/meeting/editmeeting` | `duration_hr`, `duration_min`, `meeting_date`, `meeting_id`, `meeting_meridiem`, `meeting_time`, `timezone` |
| `ViewMeetingAsync` | POST | `/api/v1.2/meeting/viewmeeting` | `meeting_id` |
| `ArchiveMeetingAsync` | POST | `/api/v1.2/meeting/archivemeeting` | `id` or `meeting_id` |
| `ArchivedMeetingsAsync` | POST | `/api/v1.2/meeting/archivmeetinglist` | — |
| `EditPersonalMeetingAsync` | POST | `/api/v1.2/meeting/editpersonal_meeting` | `id`, `meeting_description`, `meeting_id`, `meeting_name`, `meeting_password` |
| `CancelMeetingAsync` | POST | `/api/v1.2/meeting/cancelmeeting` | `meeting_id` |
| `UpdateOccurrenceAsync` | POST | `/api/v1.2/meeting/update-occurrence` | `meeting_date`, `meeting_id`, `meeting_meridiem`, `meeting_time`, `occurrence_id`, `timezone` |
| `DeleteOccurrenceAsync` | POST | `/api/v1.2/meeting/delete-meeting-occurrence` | — |
| `ChangeMeetingSubscriptionAsync` | POST | `/api/v1.2/meeting/changeSubscription` | `meeting_id`, `subscription_id` |
| `AddParticipantsAsync` | POST | `/api/v1.2/meeting/add-participants-to-meeting` | `meeting_id`, `participants` |

#### Account (`client.Account`)

| Method | HTTP | Path | Required fields |
|---|---|---|---|
| `GetUserDetailsFromTokenAsync` | GET | `/api/v1.2/userdetails` | — |
| `GetDashboardAsync` | POST | `/api/v1.2/customer/dashboard` | — |
| `ChangePasswordAsync` | POST | `/api/v1.2/customer/changepassword` | `connewpwd`, `cpwd`, `newpwd` |
| `EditProfileAsync` | POST | `/api/v1.2/customer/editprofile` | `email`, `mobile`, `name` |
| `GetUserDetailsAsync` | POST | `/api/v1.2/customer/user_details` | — |
| `SetThemeModeAsync` | POST | `/api/v1.2/customer/theme_mode` | `theme_mode` |
| `GetParallelMeetingsAsync` | POST | `/api/v1.2/customer/parallelmeeting` | — |
| `GetCurrentSubscriptionFeaturesAsync` | POST | `/api/v1.2/customer/currentSubscriptionFeatures` | — |
| `ConvertToFreeAccountAsync` | POST | `/api/v1.2/customer/convert_to_free_account` | — |
| `GetAvailableFeaturesAsync` | POST | `/api/v1.2/customer/available_features` | — |
| `DeleteAccountAsync` | POST | `/api/v1.2/customer/delete_account` | `email` |
| `SaveLanguagePreferenceAsync` | POST | `/api/v1.2/customer/save_language_preference` | `language` |
| `GetLanguagesAsync` | POST | `/api/v1.2/customer/getLanguages` | — |
| `SaveVoiceClonePreferenceAsync` | POST | `/api/v1.2/customer/saveVoiceClonepreference` | `voiceClone` |

#### Utility (`client.Utility`)

| Method | HTTP | Path | Required fields |
|---|---|---|---|
| `GetCountriesAsync` | POST | `/api/v1.2/getCountrylist` | — |
| `GetTimezonesAsync` | POST | `/api/v1.2/getTimezone` | — |

#### Contacts (`client.Contacts`)

| Method | HTTP | Path | Required fields |
|---|---|---|---|
| `AddContactAsync` | POST | `/api/v1.2/customer/addcontact` | `email`, `firstname` |
| `EditContactAsync` | POST | `/api/v1.2/customer/editcontact` | `contact_id`, `email`, `firstname` |
| `DeleteContactAsync` | POST | `/api/v1.2/customer/deletecontact` | `contact_id` |
| `AddGroupAsync` | POST | `/api/v1.2/customer/addgroup` | `name` |
| `EditGroupAsync` | POST | `/api/v1.2/customer/editgroup` | `group_id`, `name` |
| `DeleteGroupAsync` | POST | `/api/v1.2/customer/deletegroup` | `group_id` |
| `ListGroupsAsync` | POST | `/api/v1.2/customer/groups` | — |
| `ListContactsAsync` | POST | `/api/v1.2/customer/contacts` | — |
| `AddContactToGroupAsync` | POST | `/api/v1.2/customer/addcontacttogroup` | `contact_id`, `group_id` |
| `ListGroupContactsAsync` | POST | `/api/v1.2/customer/groupcontacts` | `group_id` |
| `SearchContactsAsync` | POST | `/api/v1.2/meeting/getContactSearch` | `search_string` |
| `AddContactsToGroupAsync` | POST | `/api/v1.2/customer/addmultiplecontactstogroup` | `contact_id`, `group_id` |
| `RemoveContactsFromGroupAsync` | POST | `/api/v1.2/customer/removemultiplecontactsfromgroup` | `contact_id`, `group_id` |
| `ImportGroupContactsAsync` | POST | `/api/v1.2/customer/importgroupcontacts` | `group_id` |
| `CopyContactsAsync` | POST | `/api/v1.2/customer/copymultiplecontacts` | — |
| `MoveContactsAsync` | POST | `/api/v1.2/customer/movemultiplecontacts` | — |
| `AssignContactsAsync` | POST | `/api/v1.2/customer/assign_contacts` | — |

#### Hosts (`client.Hosts`)

| Method | HTTP | Path | Required fields |
|---|---|---|---|
| `AddHostAsync` | POST | `/api/v1.2/customer/addhost` | `subscription_id`, `usercontact_id` |
| `EditHostAsync` | POST | `/api/v1.2/customer/edithost` | `host_id`, `usercontact_id` |
| `DeleteHostAsync` | POST | `/api/v1.2/customer/deletehost` | `host_id` |
| `ListHostsAsync` | POST | `/api/v1.2/customer/hosts` | — |
| `ListHostPermissionsAsync` | POST | `/api/v1.2/customer/hostpermissions` | — |
| `SaveHostPermissionsAsync` | POST | `/api/v1.2/customer/savehostpermissions` | `host_id` |
| `GetHostPermissionsAsync` | POST | `/api/v1.2/customer/gethostpermissions` | `host_id` |

#### Subscriptions (`client.Subscriptions`)

| Method | HTTP | Path | Required fields |
|---|---|---|---|
| `MySubscriptionAsync` | POST | `/api/v1.2/subscription/mysubscription` | — |
| `CancelSubscriptionAsync` | POST | `/api/v1.2/subscription/cancelSubscription` | — |
| `ResumeSubscriptionAsync` | POST | `/api/v1.2/subscription/resumeSubscription` | — |
| `RefundPreviewAsync` | POST | `/api/v1.2/subscription/refundPreview` | — |
| `PauseSubscriptionAsync` | POST | `/api/v1.2/subscription/pauseSubscription` | `months` |
| `CancelScheduledChangeAsync` | POST | `/api/v1.2/subscription/cancelScheduledChange` | — |
| `UpdateLicenceQuantityAsync` | POST | `/api/v1.2/subscription/updateLicenceQty` | — |
| `UpdateSubscriptionAsync` | POST | `/api/v1.2/subscription/updateSubscription` | — |
| `ListUserSubscriptionsAsync` | POST | `/api/v1.2/customer/list_user_subcriptions` | — |
| `SwitchSubscriptionAsync` | POST | `/api/v1.2/customer/switch-subscription` | `subscription_id` |
| `DefaultSubscriptionMeetingInvitationAsync` | POST | `/api/v1.2/customer/default-subscription-meeting-invitation` | `subscription_id` |

#### Notifications (`client.Notifications`)

| Method | HTTP | Path | Required fields |
|---|---|---|---|
| `SaveNotificationSettingsAsync` | POST | `/api/v1.2/customer/notifications` | `email_notification`, `participant_notify_email`, `push_notification`, `sms_notification` |
| `NotificationCentreAsync` | POST | `/api/v1.2/customer/notification_centre` | — |
| `MarkNotificationsReadAsync` | POST | `/api/v1.2/customer/notification_centre/read` | `ids` |
| `RegisterDeviceAsync` | POST | `/api/v1.2/customer/notification_centre/device` | `token` |

#### Storage (`client.Storage`)

| Method | HTTP | Path | Required fields |
|---|---|---|---|
| `SaveLiveStreamSettingsAsync` | POST | `/api/v1.2/customer/savelivestreamsettings` | — |
| `SaveDefaultLiveStreamSettingsAsync` | POST | `/api/v1.2/customer/default_livestream_settings` | — |
| `SaveDropboxTokenAsync` | POST | `/api/v1.2/customer/savedropboxtoken` | `dropbox_token`, `expires`, `meeting_id`, `refresh_token` |
| `SaveOneDriveTokenAsync` | POST | `/api/v1.2/customer/saveonedrivetoken` | `expires_in`, `meeting_id`, `onedrive_token`, `refresh_token` |
| `SaveDefaultStorageAsync` | POST | `/api/v1.2/customer/save_default_storage` | `default_recording_storage` |
| `OneDriveAuthAsync` | POST | `/api/v1.2/customer/onedriveauth` | `code`, `code_verifier`, `grant_type`, `redirect_uri`, `refresh_token` |
| `LogoutCloudProvidersAsync` | POST | `/api/v1.2/customer/logoutCloudProviders` | `provider` |

#### Recordings (`client.Recordings`)

| Method | HTTP | Path | Required fields |
|---|---|---|---|
| `ListRecordingsAsync` | POST | `/api/v1.2/customer/videorecordinglist` | — |
| `DeleteRecordingAsync` | POST | `/api/v1.2/customer/deleterecording` | `recording_id` |
| `GetRecordingAsync` | POST | `/api/v1.2/customer/getsinglerecording` | `recording_id` |
| `ListTranscriptionsAsync` | POST | `/api/v1.2/customer/transcriptionslist` | — |
| `ViewTranscriptionAsync` | POST | `/api/v1.2/customer/viewtranscription` | `transcription_id` |
| `GetTranscriptionQuotaAsync` | POST | `/api/v1.2/customer/transcriptionquota` | — |

#### Analytics (`client.Analytics`)

| Method | HTTP | Path | Required fields |
|---|---|---|---|
| `ListAnalyticsAsync` | POST | `/api/v1.2/customer/analytics` | — |
| `UsageAnalyticsAsync` | POST | `/api/v1.2/customer/usage_analytics` | — |
| `MeetingAnalyticsAsync` | POST | `/api/v1.2/customer/meeting_analytics` | `meeting_id` |
| `MeetingFeedbackAsync` | POST | `/api/v1.2/customer/meeting_feedback` | — |
| `MeetingAnalyticsV13Async` | POST | `/api/v1.3/customer/meeting_analytics` | `meeting_id` |

#### Webinars (`client.Webinars`)

| Method | HTTP | Path | Required fields |
|---|---|---|---|
| `ScheduleWebinarAsync` | POST | `/api/v1.2/webinar/schedule` | `startAt`, `endAt` |
| `ViewWebinarAsync` | POST | `/api/v1.2/webinar/view` | `room` |
| `ListWebinarsAsync` | POST | `/api/v1.2/webinar/list` | — |
| `DeleteWebinarAsync` | POST | `/api/v1.2/webinar/delete` | `room` |
| `WebinarTokenAsync` | POST | `/api/v1.2/webinar/token` | `room` |
| `CreateRegistrantAsync` | POST | `/api/v1.2/webinar/registrants/create` | `room`, `email`, `first_name` |
| `ListRegistrantsAsync` | POST | `/api/v1.2/webinar/registrants/list` | `room` |
| `ViewRegistrationAsync` | POST | `/api/v1.2/webinar/registration/view` | — |
| `UpdateRegistrationAsync` 📎 | POST | `/api/v1.2/webinar/registration/update` | — |
| `UploadRegistrationMediaAsync` 📎 | POST | `/api/v1.2/webinar/registration/media` | `kind`, `file` |
| `ViewRegistrantAsync` | POST | `/api/v1.2/webinar/registrants/view` | — |
| `DeleteRegistrantsAsync` | POST | `/api/v1.2/webinar/registrants/delete` | — |
| `ResendRegistrantEmailAsync` | POST | `/api/v1.2/webinar/registrants/resend` | — |
| `ImportRegistrantsAsync` | POST | `/api/v1.2/webinar/registrants/import` | — |
| `ExportRegistrantsAsync` (returns CSV `string`) | POST | `/api/v1.2/webinar/registrants/export` | — |
| `ListWebinarPaymentsAsync` | POST | `/api/v1.2/webinar/payments/list` | — |
| `ListParticipantsAsync` | POST | `/api/v1.2/webinar/participants/list` | — |
| `AddParticipantAsync` | POST | `/api/v1.2/webinar/participants/add` | `name`, `role` |
| `UpdateParticipantAsync` | POST | `/api/v1.2/webinar/participants/update` | — |
| `RemoveParticipantAsync` | POST | `/api/v1.2/webinar/participants/remove` | — |

📎 takes a file field (sent as `multipart/form-data`, see [Uploads](#uploads-and-csv-exports)).

`GetTimezonesAsync` and `GetCountriesAsync` need the access token, so log in first. For `AddContactsToGroupAsync` and `RemoveContactsFromGroupAsync`, `contact_id` is an array or list of contact IDs (`contact_id = new[] { 11, 12 }`); a single ID is wrapped into an array.

Anything not listed can be called with `client.SendAsync(HttpMethod.Post, "path/under/api/v1.2", body)`.

## Upgrading from 1.0

`MHApiService` and the `Type` classes keep working unchanged and are marked `[Obsolete]`. `MHApiService` now also accepts an `HttpClient` and a base URL: `new MHApiService(httpClient, "https://api.meethour.io")`.

| 1.0 (`MHApiService`) | 1.1 (`MeetHourClient`) |
|---|---|
| `Login<T>(Login)` | `Auth.LoginAsync(...)` / `LoginAsync(username, password)` |
| `RefreshToken<T>(token, RefreshToken)` | `Auth.RefreshTokenAsync()` (or automatic on 401) |
| `UserDetails<T>(token, UserDetails)` | `Account.GetUserDetailsAsync(...)` |
| `TimeZone<T>(token, TimeZone)` | `Utility.GetTimezonesAsync()` |
| `AddContact<T>` / `Contact<T>` / `EditContact<T>` | `Contacts.AddContactAsync` / `ListContactsAsync` / `EditContactAsync` |
| `ScheduleMeeting<T>` / `EditMeeting<T>` / `ViewMeeting<T>` | `Meetings.ScheduleMeetingAsync` / `EditMeetingAsync` / `ViewMeetingAsync` |
| `UpcomingMeetings<T>` / `CompletedMeetings<T>` / `MissedMeetings<T>` | `Meetings.UpcomingMeetingsAsync` / `CompletedMeetingsAsync` / `MissedMeetingsAsync` |
| `ArchiveMeetings<T>` | `Meetings.ArchiveMeetingAsync` |
| `GenerateJwt<T>` | `Meetings.GenerateJwtAsync` |
| `RecordingsList<T>` | `Recordings.ListRecordingsAsync` |

To schedule a weekly meeting with the 1.0 types, set `WeeklyWeekDaysList` (1 = Sunday … 7 = Saturday); it is sent as the array the API expects and wins over the old `int` `WeeklyWeekDays`:

```csharp
var schedule = new ScheduleMeeting("Standup", "123456", "UTC", "24-12-2026", "10:00", "AM", 1, true, "Local",
    durationHr: 0, durationMin: 30, isRecurring: "1", recurringType: "weekly", repeatInterval: 1,
    endBy: "END_TIMES", endTimes: 10)
{
    WeeklyWeekDaysList = new[] { 2, 4 }, // Monday and Wednesday
};
```

Fixes in the 1.0 types (1.0.2, included in 1.1.0):

- `EditContact` sends `is_show_portal` (it sent `isshowportal`, which the API ignored). The constructor order is `new EditContact("CONTACT_ID", "COUNTRY_CODE", "EMAIL", "FIRSTNAME", "LASTNAME", true, "PHONE", null)`, where `true` shows the contact in the portal.
- `new ArchiveMeetings("MEETING_ID")` archives by the meeting's `meeting_id`; `new ArchiveMeetings(id)` still sends the internal numeric `id`. `SendCalendarInvite` is optional.
- `AddContacResponse.success` is a `bool` and `code` an `int`, like the other response types (deserializing the API's `true` used to throw). Use `if (response.success)`.
- `ScheduleMeeting` no longer writes the request body, passcode included, to the console.
- The package no longer depends on Newtonsoft.Json.

Differences: the new client throws `MeetHourApiException` instead of printing the error and returning `default`, and the token lives on the client instead of being passed to every call.

## Development

```bash
dotnet test
```

Building needs the .NET 11 SDK (it also builds the `net10.0` and `netstandard2.0` targets). On Windows the tests also run on .NET Framework 4.7.2; elsewhere you can compile that target with `dotnet build tests/MeetHour.Tests -p:IncludeNetFramework=true`.

The live smoke test runs only when `MEETHOUR_CLIENT_ID`, `MEETHOUR_CLIENT_SECRET`, `MEETHOUR_USERNAME` and `MEETHOUR_PASSWORD` are set in the environment or in an uncommitted `.env` file at the repo root (`MEETHOUR_BASE_URL` is optional). It only logs in and reads data.

To check Native AOT locally:

```bash
dotnet publish samples/AotSmoke -c Release -f net10.0 -o aot-out && ./aot-out/AotSmoke
```

```bash
dotnet run samples/FileBasedApp/app.cs
```

After changing `spec/endpoints.json`, regenerate the endpoint code:

```bash
python3 tools/generate_endpoints.py spec/endpoints.json meethour/Client/Generated
```
