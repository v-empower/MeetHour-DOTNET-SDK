using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace MeetHour
{
    /// <summary>A webhook delivery from Meet Hour.</summary>
    public sealed class MeetHourWebhookEvent
    {
        /// <summary><c>join_meeting</c>, <c>exit_meeting</c> or <c>save_meeting_recording</c>.</summary>
        public string? EventType { get; }

        /// <summary>The event id, as text.</summary>
        public string? EventId { get; }

        /// <summary>The event timestamp, as text.</summary>
        public string? Timestamp { get; }

        /// <summary>The <c>data</c> object, or the whole payload when there is no <c>data</c> key.</summary>
        public JsonElement Data { get; }

        /// <summary>The whole decoded payload.</summary>
        public JsonElement Payload { get; }

        internal MeetHourWebhookEvent(string? eventType, string? eventId, string? timestamp, JsonElement data, JsonElement payload)
        {
            EventType = eventType;
            EventId = eventId;
            Timestamp = timestamp;
            Data = data;
            Payload = payload;
        }
    }

    /// <summary>
    /// Verifies and reads Meet Hour webhooks. The signature header is <c>X-Signature</c>: the lowercase hex
    /// HMAC-SHA256 of the raw request body, keyed with the webhook signing secret.
    /// </summary>
    public static class MeetHourWebhooks
    {
        /// <summary>Name of the HTTP header that carries the signature.</summary>
        public const string SignatureHeader = "X-Signature";

        /// <summary>Known event types.</summary>
        public static readonly IReadOnlyList<string> EventTypes = new[] { "join_meeting", "exit_meeting", "save_meeting_recording" };

        /// <summary>Returns true when <paramref name="signature"/> matches the HMAC-SHA256 of <paramref name="rawBody"/>. Compares in constant time.</summary>
        public static bool VerifySignature(string rawBody, string? signature, string secret)
        {
            if (rawBody == null) throw new ArgumentNullException(nameof(rawBody));
            return VerifySignature(Encoding.UTF8.GetBytes(rawBody), signature, secret);
        }

        /// <summary>Returns true when <paramref name="signature"/> matches the HMAC-SHA256 of <paramref name="rawBody"/>. Compares in constant time.</summary>
        public static bool VerifySignature(byte[] rawBody, string? signature, string secret)
        {
            if (rawBody == null) throw new ArgumentNullException(nameof(rawBody));
            if (string.IsNullOrEmpty(secret)) throw new ArgumentException("Signing secret is required.", nameof(secret));
            if (string.IsNullOrWhiteSpace(signature)) return false;

            var expected = Encoding.ASCII.GetBytes(ComputeSignature(rawBody, secret));
            var given = Encoding.ASCII.GetBytes(signature!.Trim().ToLowerInvariant());
            return FixedTimeEquals(expected, given);
        }

        /// <summary>Lowercase hex HMAC-SHA256 of the body with the secret.</summary>
        public static string ComputeSignature(string rawBody, string secret) => ComputeSignature(Encoding.UTF8.GetBytes(rawBody), secret);

        /// <summary>Lowercase hex HMAC-SHA256 of the body with the secret.</summary>
        public static string ComputeSignature(byte[] rawBody, string secret)
        {
            using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
            var hash = hmac.ComputeHash(rawBody);
            var sb = new StringBuilder(hash.Length * 2);
            foreach (var b in hash) sb.Append(b.ToString("x2"));
            return sb.ToString();
        }

        /// <summary>Decodes a webhook body. Does not check the signature; see <see cref="ConstructEvent"/>.</summary>
        /// <exception cref="MeetHourWebhookException">The body is not a JSON object.</exception>
        public static MeetHourWebhookEvent ParseEvent(string rawBody)
        {
            JsonElement root;
            try
            {
                using var doc = JsonDocument.Parse(rawBody ?? string.Empty);
                root = doc.RootElement.Clone();
            }
            catch (JsonException ex)
            {
                throw new MeetHourWebhookException("Webhook body is not valid JSON.", ex);
            }

            if (root.ValueKind != JsonValueKind.Object)
                throw new MeetHourWebhookException("Webhook body must be a JSON object.");

            var data = root.TryGetProperty("data", out var d) ? d : root;
            return new MeetHourWebhookEvent(Text(root, "event_type"), Text(root, "event_id"), Text(root, "timestamp"), data, root);
        }

        /// <summary>Verifies the signature, then decodes the body.</summary>
        /// <exception cref="MeetHourWebhookException">The signature is missing or wrong, or the body is not a JSON object.</exception>
        public static MeetHourWebhookEvent ConstructEvent(string rawBody, string? signature, string secret)
        {
            if (!VerifySignature(rawBody, signature, secret))
                throw new MeetHourWebhookException("Invalid or missing webhook signature.");
            return ParseEvent(rawBody);
        }

        internal static bool FixedTimeEquals(byte[] a, byte[] b)
        {
#if NETCOREAPP2_1_OR_GREATER
            return CryptographicOperations.FixedTimeEquals(a, b);
#else
            if (a.Length != b.Length) return false;
            var diff = 0;
            for (var i = 0; i < a.Length; i++) diff |= a[i] ^ b[i];
            return diff == 0;
#endif
        }

        private static string? Text(JsonElement obj, string name)
        {
            if (!obj.TryGetProperty(name, out var v)) return null;
            return v.ValueKind switch
            {
                JsonValueKind.String => v.GetString(),
                JsonValueKind.Null => null,
                JsonValueKind.Undefined => null,
                _ => v.GetRawText(),
            };
        }
    }
}
