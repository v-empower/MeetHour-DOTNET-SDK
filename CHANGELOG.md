# Changelog

## 1.1.0 - 2026-12-22

### Added
- `MeetHourClient`: covers all 114 public v1.2 endpoints, grouped by module (`client.Meetings`, `client.Contacts`, `client.Webinars`, …) and also available flat on the client. Every method is `…Async`, takes a `CancellationToken` and returns the decoded `JsonElement`.
- `MeetHourClientOptions`: `BaseUrl`, `ApiVersion`, `Timeout`, `AccessToken`, `ClientId`, `ClientSecret`, `RefreshToken`, `AutoRefresh`. All state is per client instance.
- Constructors that take an `HttpClient`, for `IHttpClientFactory` and tests.
- Login and refresh store the returned tokens on the client; `TokensUpdated` event.
- One automatic token refresh and retry on HTTP 401 when a refresh token and client credentials are available.
- Required-field check before sending (`MeetHourValidationException`); unknown keys are passed through.
- `MeetHourApiException` (`Status`, `Code`, `Message`, `Errors`, `Body`) for HTTP ≥ 400 and for `"success": false`; `MeetHourNetworkException` for transport failures and timeouts.
- New endpoint modules: account, analytics, hosts, notifications, storage, subscriptions, utility, webinars, plus the missing auth, meetings, contacts and recordings endpoints. Private endpoints used only by Meet Hour's own apps and conference servers are not included.
- Forgot password: `Auth.ForgotPasswordAsync` posts to `/api/v1.2/forgotpassword`.
- `MeetHourWebhooks.VerifySignature`, `ComputeSignature`, `ParseEvent` and `ConstructEvent` (HMAC-SHA256 of the raw body, `X-Signature` header, constant-time comparison).
- `spec/endpoints.json` and a test that fails when an endpoint has no SDK method.
- `WeeklyWeekDaysList` (`int[]`) on the 1.0 `ScheduleMeeting` and `EditMeeting` types, sent as the `weeklyWeekDays` array the API expects; it wins over the `int` `WeeklyWeekDays` when set.
- Optional `presentation_mode`, `share_audio` and `share_video` (1/0) on schedule meeting, edit meeting and edit personal meeting, in the endpoint catalogue and as `PresentationMode`, `ShareAudio` and `ShareVideo` (`int?`, sent only when set) on the 1.0 `ScheduleMeeting` and `EditMeeting` types. Needs a server with presentation mode support; older servers ignore them.
- xUnit test project with mocked HTTP tests and an opt-in live smoke test.
- GitHub Actions matrix: .NET 11 and .NET 10 on Linux, .NET 11 on Windows and macOS, .NET Framework 4.7.2 on Windows, and a package check.

### Changed
- Targets `net11.0` (latest), `net10.0` (current LTS) and `netstandard2.0` for .NET Framework 4.6.2+ and older .NET Core (was `net7.0`).
- No longer depends on Newtonsoft.Json (the code uses System.Text.Json); System.Text.Json 11.0.1 for the `netstandard2.0` target.
- `MHApiService` is marked `[Obsolete]` but keeps working; its base URL and API version are now per instance, and it accepts an `HttpClient`.
- `MHApiService` no longer prints the schedule-meeting request body to the console.
- The contact search URL in `MHApiService` now includes `/api/v1.2/`.
- `meethour.webhook.WebhookHandler` reads the `X-Signature` header, case-insensitively (`HTTP_X_SIGNATURE` and the old `HTTP_MEETHOUR_SIGNATURE` key still work) and compares in constant time.

### Fixed
- `meethour.webhook.WebhookHandler` rejected every valid event as "Event type missing" because `event_type` was read as a string from a `JsonElement`.
- `EditContact` sends `is_show_portal`; it sent `isshowportal`, which the API ignored.
- `AddContacResponse.success` is a `bool` and `code` an `int`, like the other response types; deserializing the API's `true` threw a `JsonException`. Code that compared `success == "true"` must use `if (response.success)`.
- `ArchiveMeetings(string meetingId)` archives by the meeting's `meeting_id`; `ArchiveMeetings(int? id)` still sends `id`. New optional `SendCalendarInvite`.
- README: the trial is 2 days without a card, or 5 days with a card; corrected `EditContact` and `ArchiveMeetings` examples; link to the ASP.NET example app.

### Webinar registration and participants
- New webinar methods: `ViewRegistrationAsync`, `UpdateRegistrationAsync`, `UploadRegistrationMediaAsync`, `ViewRegistrantAsync`, `DeleteRegistrantsAsync`, `ResendRegistrantEmailAsync`, `ImportRegistrantsAsync`, `ExportRegistrantsAsync`, `ListWebinarPaymentsAsync`, and `ListParticipantsAsync`, `AddParticipantAsync`, `UpdateParticipantAsync`, `RemoveParticipantAsync` (available once portal PR #1581 is deployed).
- `ScheduleWebinarAsync` accepts optional `registration` and `notify` (default false).
- File uploads: `MeetHourFile` (`FromPath`, `FromBytes`, `FromStream`); file fields also accept a path, `FileInfo`, `Stream` or `byte[]`. With a file present the request is `multipart/form-data`, with other fields as form fields in bracket notation.
- Text responses: `ExportRegistrantsAsync` returns the CSV as a `string`; `MeetHourClient.SendTextAsync` for any text endpoint. Errors still throw `MeetHourApiException`.
- `EndpointDefinition` gains `Multipart`, `TextResponse` and `Pending`.

### Removed
- Visitors mode on meetings: `enable_visitors_mode`, `visitors_toggle_mode` and `visitors_auto_promote` are no longer listed for schedule meeting and edit meeting (as top-level fields, `meeting_settings` keys or `options[]` entries). The API accepts and ignores them, so existing code that still sends them keeps working. No 1.0 `Type` class had these fields, so no public signature changed. `allow_join_before_host` and webinar `setup.visitors` are unchanged.

### Native AOT, trimming and file-based apps
- Request bodies given as `IDictionary<string, object?>`, `JsonObject`/`JsonNode`, `JsonElement`, JSON text or 1.0 `Prepare()` output are converted without reflection, so the client works when reflection-based JSON serialization is disabled (Native AOT, trimming, `dotnet run app.cs`). Other objects use reflection only when it is enabled; otherwise a `NotSupportedException` says to pass a dictionary or `JsonNode`.
- Source-generated `JsonSerializerContext` for the SDK's own serialization (the 1.0 `WebhookHandler` now uses it).
- `net10.0` and `net11.0` builds are `IsAotCompatible` and `IsTrimmable` with no trim/AOT warnings; the obsolete `MHApiService` is annotated `[RequiresUnreferencedCode]` / `[RequiresDynamicCode]`.
- The 1.0 `Type` classes' `Prepare()` return a `Dictionary<string, object?>` (same JSON as before) built without runtime reflection over unknown types.
- `samples/AotSmoke` and `samples/FileBasedApp`, run in CI with JIT, Native AOT and as a file-based app.

### Fixed (found while building the examples)
- `GetTimezonesAsync` and `GetCountriesAsync` send the access token; the API answers 401 without it.
- `LoginAsync` and `RefreshTokenAsync` throw `MeetHourApiException` when the response has no `access_token`. Wrong credentials come back as HTTP 200 with `"error": "invalid_grant"`; the exception keeps that status, takes its message from `error_description`, `message` or `error`, and the client's tokens are left unchanged.
- `AddContactsToGroupAsync` and `RemoveContactsFromGroupAsync` send `contact_id` as an array; a single ID is wrapped for compatibility.

## 1.0.1
- Initial NuGet release.
