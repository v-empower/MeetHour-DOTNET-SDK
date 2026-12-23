using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace MeetHour
{
    /// <summary>Raised when the client stores a new access token (after login or a refresh).</summary>
    public sealed class MeetHourTokensEventArgs : EventArgs
    {
        /// <summary>The new access token.</summary>
        public string AccessToken { get; }

        /// <summary>The refresh token now held by the client, if any.</summary>
        public string? RefreshToken { get; }

        /// <summary>Creates the event data.</summary>
        public MeetHourTokensEventArgs(string accessToken, string? refreshToken)
        {
            AccessToken = accessToken;
            RefreshToken = refreshToken;
        }
    }

    /// <summary>
    /// Client for the Meet Hour REST API (v1.2). Endpoints are grouped by module
    /// (<c>client.Meetings.ScheduleMeetingAsync(...)</c>) and are also available flat on the client
    /// (<c>client.ScheduleMeetingAsync(...)</c>). All state (base URL, tokens) is per instance.
    /// </summary>
    public sealed partial class MeetHourClient : IDisposable
    {
        /// <summary>SDK version, sent in the User-Agent header.</summary>
        public const string SdkVersion = "1.1.0";

        private readonly HttpClient _http;
        private readonly bool _ownsHttpClient;
        private readonly MeetHourClientOptions _options;
        private readonly SemaphoreSlim _refreshLock = new SemaphoreSlim(1, 1);

        private string? _accessToken;
        private string? _refreshToken;

        /// <summary>Creates a client with default options.</summary>
        public MeetHourClient() : this(new MeetHourClientOptions()) { }

        /// <summary>Creates a client that sends the given access token.</summary>
        public MeetHourClient(string accessToken) : this(new MeetHourClientOptions { AccessToken = accessToken }) { }

        /// <summary>Creates a client with its own <see cref="HttpClient"/>.</summary>
        public MeetHourClient(MeetHourClientOptions options)
            : this(new HttpClient { Timeout = System.Threading.Timeout.InfiniteTimeSpan }, options, ownsHttpClient: true) { }

        /// <summary>
        /// Creates a client on a supplied <see cref="HttpClient"/>, e.g. one from <c>IHttpClientFactory</c>.
        /// The client is not disposed by <see cref="Dispose"/>, and its own settings are left unchanged.
        /// </summary>
        public MeetHourClient(HttpClient httpClient, MeetHourClientOptions? options = null)
            : this(httpClient, options ?? new MeetHourClientOptions(), ownsHttpClient: false) { }

        private MeetHourClient(HttpClient httpClient, MeetHourClientOptions options, bool ownsHttpClient)
        {
            _http = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
            _options = (options ?? throw new ArgumentNullException(nameof(options))).Clone();
            if (string.IsNullOrWhiteSpace(_options.BaseUrl)) _options.BaseUrl = MeetHourClientOptions.DefaultBaseUrl;
            if (string.IsNullOrWhiteSpace(_options.ApiVersion)) _options.ApiVersion = MeetHourClientOptions.DefaultApiVersion;
            _options.BaseUrl = _options.BaseUrl.TrimEnd('/');
            _options.ApiVersion = _options.ApiVersion.Trim('/');
            _ownsHttpClient = ownsHttpClient;
            _accessToken = _options.AccessToken;
            _refreshToken = _options.RefreshToken;
            InitServices();
        }

        /// <summary>API host in use.</summary>
        public string BaseUrl => _options.BaseUrl;

        /// <summary>API version in use for versioned endpoints.</summary>
        public string ApiVersion => _options.ApiVersion;

        /// <summary>OAuth client id, if set.</summary>
        public string? ClientId => _options.ClientId;

        /// <summary>The bearer token sent with authenticated requests. Updated by login and refresh.</summary>
        public string? AccessToken
        {
            get => Volatile.Read(ref _accessToken);
            set => Volatile.Write(ref _accessToken, value);
        }

        /// <summary>The refresh token held by the client. Updated by login and refresh.</summary>
        public string? RefreshToken
        {
            get => Volatile.Read(ref _refreshToken);
            set => Volatile.Write(ref _refreshToken, value);
        }

        /// <summary>Raised after login or a refresh stores new tokens, so they can be persisted.</summary>
        public event EventHandler<MeetHourTokensEventArgs>? TokensUpdated;

        /// <summary>Builds the full URL for an endpoint.</summary>
        public string BuildUrl(EndpointDefinition endpoint)
        {
            if (endpoint == null) throw new ArgumentNullException(nameof(endpoint));
            return BuildUrl(endpoint.Path, endpoint.Versioned);
        }

        /// <summary>Builds the full URL for a path: <c>{baseUrl}/api/{apiVersion}/{path}</c> when versioned, else <c>{baseUrl}/{path}</c>.</summary>
        public string BuildUrl(string path, bool versioned)
        {
            var p = (path ?? string.Empty).TrimStart('/');
            return versioned ? $"{_options.BaseUrl}/api/{_options.ApiVersion}/{p}" : $"{_options.BaseUrl}/{p}";
        }

        /// <summary>
        /// Calls a catalogue endpoint. <paramref name="body"/> may be a dictionary, a <see cref="JsonObject"/>,
        /// an anonymous object or a request record; unknown keys are sent as given.
        /// </summary>
        public Task<JsonElement> SendAsync(EndpointDefinition endpoint, object? body = null, CancellationToken cancellationToken = default)
            => SendCoreAsync(endpoint, body, cancellationToken);

        /// <summary>
        /// Calls any path not (yet) in the catalogue. Required-field checks are skipped.
        /// </summary>
        public Task<JsonElement> SendAsync(HttpMethod method, string path, object? body = null, bool versioned = true, bool auth = true, CancellationToken cancellationToken = default)
        {
            if (method == null) throw new ArgumentNullException(nameof(method));
            var ep = new EndpointDefinition("custom", path, method.Method.ToUpperInvariant(), path, versioned, auth, Array.Empty<string>(), Array.Empty<string>());
            return SendCoreAsync(ep, body, cancellationToken);
        }

        /// <summary>
        /// Calls a catalogue endpoint that answers with text (e.g. CSV) and returns the body as a string.
        /// HTTP errors and <c>"success": false</c> JSON answers still throw <see cref="MeetHourApiException"/>.
        /// </summary>
        public async Task<string> SendTextAsync(EndpointDefinition endpoint, object? body = null, CancellationToken cancellationToken = default)
        {
            var (status, text) = await SendRawAsync(endpoint, body, cancellationToken).ConfigureAwait(false);
            return ParseTextResponse(status, text);
        }

        private async Task<JsonElement> SendCoreAsync(EndpointDefinition endpoint, object? body, CancellationToken cancellationToken)
        {
            var (status, text) = await SendRawAsync(endpoint, body, cancellationToken).ConfigureAwait(false);
            var result = ParseResponse(status, text);
            AfterResponse(endpoint, result, status, text);
            return result;
        }

        private async Task<(int Status, string Text)> SendRawAsync(EndpointDefinition endpoint, object? body, CancellationToken cancellationToken)
        {
            if (endpoint == null) throw new ArgumentNullException(nameof(endpoint));

            var files = MultipartBody.ExtractFiles(endpoint, ref body);
            var payload = ToJsonObject(body);
            ApplyDefaults(endpoint, payload);
            Validate(endpoint, payload, files);

            var usedToken = AccessToken;
            var (status, text) = await SendHttpAsync(endpoint, payload, files, usedToken, cancellationToken).ConfigureAwait(false);

            if (status == 401 && endpoint.Auth && CanAutoRefresh())
            {
                if (await TryAutoRefreshAsync(usedToken, cancellationToken).ConfigureAwait(false))
                {
                    (status, text) = await SendHttpAsync(endpoint, payload, files, AccessToken, cancellationToken).ConfigureAwait(false);
                }
            }

            return (status, text);
        }

        private bool CanAutoRefresh() =>
            _options.AutoRefresh
            && !string.IsNullOrEmpty(RefreshToken)
            && !string.IsNullOrEmpty(_options.ClientId)
            && !string.IsNullOrEmpty(_options.ClientSecret);

        private async Task<bool> TryAutoRefreshAsync(string? failedToken, CancellationToken cancellationToken)
        {
            await _refreshLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                // Another call already refreshed while this one waited.
                if (!string.Equals(AccessToken, failedToken, StringComparison.Ordinal) && !string.IsNullOrEmpty(AccessToken))
                    return true;

                try
                {
                    await SendCoreAsync(EndpointCatalog.RefreshToken, null, cancellationToken).ConfigureAwait(false);
                    return true;
                }
                catch (MeetHourApiException)
                {
                    return false;
                }
            }
            finally
            {
                _refreshLock.Release();
            }
        }

        private void ApplyDefaults(EndpointDefinition endpoint, JsonObject payload)
        {
            if (endpoint.Module == "contacts" && (endpoint.Name == "addContactsToGroup" || endpoint.Name == "removeContactsFromGroup"))
            {
                // contact_id is an array of contact ids; a single id is wrapped for compatibility.
                if (payload.TryGetPropertyValue("contact_id", out var ids) && ids != null && !(ids is JsonArray))
                    payload["contact_id"] = new JsonArray(JsonNode.Parse(ids.ToJsonString()));
                return;
            }
            if (endpoint.Module != "auth") return;
            switch (endpoint.Name)
            {
                case "login":
                    SetIfMissing(payload, "grant_type", "password");
                    SetIfMissing(payload, "client_id", _options.ClientId);
                    SetIfMissing(payload, "client_secret", _options.ClientSecret);
                    break;
                case "refreshToken":
                    SetIfMissing(payload, "grant_type", "refresh_token");
                    SetIfMissing(payload, "client_id", _options.ClientId);
                    SetIfMissing(payload, "client_secret", _options.ClientSecret);
                    SetIfMissing(payload, "refresh_token", RefreshToken);
                    break;
                case "forgotPassword":
                    SetIfMissing(payload, "client_id", _options.ClientId);
                    SetIfMissing(payload, "client_secret", _options.ClientSecret);
                    break;
            }
        }

        private void AfterResponse(EndpointDefinition endpoint, JsonElement result, int status, string text)
        {
            if (endpoint.Module != "auth" || (endpoint.Name != "login" && endpoint.Name != "refreshToken")) return;

            // oauth/token answers wrong credentials with HTTP 200 and {"error": "invalid_grant", ...}:
            // a token response without an access token is a failure, whatever the status.
            if (result.ValueKind != JsonValueKind.Object
                || !result.TryGetProperty("access_token", out var at)
                || at.ValueKind != JsonValueKind.String
                || string.IsNullOrEmpty(at.GetString()))
            {
                var obj = result.ValueKind == JsonValueKind.Object ? result : (JsonElement?)null;
                var message = obj is JsonElement o
                    ? StringOf(o, "error_description") ?? StringOf(o, "message") ?? StringOf(o, "error")
                    : null;
                var code = obj is JsonElement o2 ? StringOf(o2, "code") ?? StringOf(o2, "error") : null;
                JsonElement? errors = obj is JsonElement o3 && o3.TryGetProperty("errors", out var e) && e.ValueKind != JsonValueKind.Null ? e.Clone() : (JsonElement?)null;
                throw new MeetHourApiException(status, message ?? "Token response has no access_token.", code, errors, text);
            }

            AccessToken = at.GetString();
            if (result.TryGetProperty("refresh_token", out var rt) && rt.ValueKind == JsonValueKind.String)
                RefreshToken = rt.GetString();
            TokensUpdated?.Invoke(this, new MeetHourTokensEventArgs(AccessToken!, RefreshToken));
        }

        private static void SetIfMissing(JsonObject payload, string key, string? value)
        {
            if (value == null) return;
            if (!payload.TryGetPropertyValue(key, out var existing) || existing == null)
                payload[key] = value;
        }

        private static void Validate(EndpointDefinition endpoint, JsonObject payload, IReadOnlyList<KeyValuePair<string, MeetHourFile>> files)
        {
            List<string>? missing = null;
            foreach (var field in endpoint.Required)
            {
                if (files.Any(f => f.Key == field)) continue;
                if (!payload.TryGetPropertyValue(field, out var value) || value == null)
                    (missing ??= new List<string>()).Add(field);
            }
            if (missing != null) throw new MeetHourValidationException(endpoint.Name, missing);
        }

        internal static JsonObject ToJsonObject(object? body) => JsonBody.ToJsonObject(body);

        private async Task<(int Status, string Text)> SendHttpAsync(EndpointDefinition endpoint, JsonObject payload, IReadOnlyList<KeyValuePair<string, MeetHourFile>> files, string? token, CancellationToken cancellationToken)
        {
            var isGet = string.Equals(endpoint.Http, "GET", StringComparison.OrdinalIgnoreCase);
            var url = BuildUrl(endpoint);
            if (isGet && payload.Count > 0) url += "?" + ToQueryString(payload);

            using var request = new HttpRequestMessage(isGet ? HttpMethod.Get : new HttpMethod(endpoint.Http.ToUpperInvariant()), url);
            if (endpoint.TextResponse) request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/csv"));
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            request.Headers.TryAddWithoutValidation("User-Agent", $"meethour-dotnet-sdk/{SdkVersion}");
            if (endpoint.Auth && !string.IsNullOrEmpty(token))
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            if (!isGet)
                request.Content = files.Count > 0
                    ? MultipartBody.Build(payload, files)
                    : new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json");

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            if (_options.Timeout > TimeSpan.Zero && _options.Timeout != System.Threading.Timeout.InfiniteTimeSpan)
                timeoutCts.CancelAfter(_options.Timeout);

            try
            {
                using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseContentRead, timeoutCts.Token).ConfigureAwait(false);
#if NET5_0_OR_GREATER
                var text = await response.Content.ReadAsStringAsync(timeoutCts.Token).ConfigureAwait(false);
#else
                var text = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
#endif
                return ((int)response.StatusCode, text);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (OperationCanceledException ex)
            {
                throw new MeetHourNetworkException($"Request to {url} timed out after {_options.Timeout.TotalSeconds:0.#} s.", ex);
            }
            catch (HttpRequestException ex)
            {
                throw new MeetHourNetworkException($"Request to {url} failed: {ex.Message}", ex);
            }
        }

        private static string ToQueryString(JsonObject payload)
        {
            return string.Join("&", payload
                .Where(kv => kv.Value != null)
                .Select(kv =>
                {
                    var v = kv.Value is JsonValue jv && jv.TryGetValue<string>(out var s) ? s : kv.Value!.ToJsonString();
                    return Uri.EscapeDataString(kv.Key) + "=" + Uri.EscapeDataString(v);
                }));
        }

        internal static string ParseTextResponse(int status, string text)
        {
            JsonElement? root = null;
            var trimmed = text.TrimStart();
            if (trimmed.StartsWith("{", StringComparison.Ordinal))
            {
                try
                {
                    using var doc = JsonDocument.Parse(text);
                    root = doc.RootElement.Clone();
                }
                catch (JsonException)
                {
                    root = null;
                }
            }

            if (status >= 400)
                throw BuildApiException(status, root, text, $"HTTP {status}");
            if (root is JsonElement r && r.ValueKind == JsonValueKind.Object && r.TryGetProperty("success", out var success) && IsFalse(success))
                throw BuildApiException(status, r, text, "Request was not successful.");
            return text;
        }

        internal static JsonElement ParseResponse(int status, string text)
        {
            JsonElement root = default;
            var hasJson = false;
            if (!string.IsNullOrWhiteSpace(text))
            {
                try
                {
                    using var doc = JsonDocument.Parse(text);
                    root = doc.RootElement.Clone();
                    hasJson = true;
                }
                catch (JsonException)
                {
                    hasJson = false;
                }
            }

            if (status >= 400)
                throw BuildApiException(status, hasJson ? root : (JsonElement?)null, text, $"HTTP {status}");

            if (!hasJson)
            {
                if (string.IsNullOrWhiteSpace(text))
                {
                    using var empty = JsonDocument.Parse("{}");
                    return empty.RootElement.Clone();
                }
                throw new MeetHourApiException(status, "Response is not valid JSON.", body: text);
            }

            if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("success", out var success) && IsFalse(success))
                throw BuildApiException(status, root, text, "Request was not successful.");

            return root;
        }

        private static bool IsFalse(JsonElement value) =>
            value.ValueKind == JsonValueKind.False
            || (value.ValueKind == JsonValueKind.String && string.Equals(value.GetString(), "false", StringComparison.OrdinalIgnoreCase));

        private static MeetHourApiException BuildApiException(int status, JsonElement? root, string text, string fallbackMessage)
        {
            string? message = null;
            string? code = null;
            JsonElement? errors = null;

            if (root is JsonElement r && r.ValueKind == JsonValueKind.Object)
            {
                message = StringOf(r, "message") ?? StringOf(r, "error_description") ?? StringOf(r, "error");
                code = StringOf(r, "code");
                if (r.TryGetProperty("errors", out var e) && e.ValueKind != JsonValueKind.Null)
                    errors = e.Clone();
            }

            return new MeetHourApiException(status, message ?? fallbackMessage, code, errors, text);
        }

        private static string? StringOf(JsonElement obj, string name)
        {
            if (!obj.TryGetProperty(name, out var v)) return null;
            return v.ValueKind switch
            {
                JsonValueKind.String => v.GetString(),
                JsonValueKind.Number => v.GetRawText(),
                JsonValueKind.True => "true",
                JsonValueKind.False => "false",
                _ => null,
            };
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (_ownsHttpClient) _http.Dispose();
            _refreshLock.Dispose();
        }
    }
}
