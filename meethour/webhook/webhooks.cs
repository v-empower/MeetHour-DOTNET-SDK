using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;


namespace meethour.webhook 
{
    /// <summary>Kept for existing integrations. New code can use <see cref="global::MeetHour.MeetHourWebhooks"/>.</summary>
    public class WebhookHandler
    {
        private readonly string secret;

        public WebhookHandler(string secret)
        {
            this.secret = secret;
        }

        public Dictionary<string, object> HandleRequest(string requestBody, Dictionary<string, string> headers)
        {
            var payload = requestBody;
            var signature = FindSignature(headers);

            if (signature != null && ValidateSignature(payload, signature))
            {
                try
                {
                    var data = JsonSerializer.Deserialize(payload, global::MeetHour.MeetHourJsonContext.Default.DictionaryStringObject);
                    return ProcessEvent(data, payload);
                }
                catch (JsonException)
                {
                    return GenerateResponse(false, 400, "Invalid JSON payload.", null);
                }
            }
            else
            {
                return GenerateResponse(false, 400, "Invalid signature or signature missing.", null);
            }
        }

        // Meet Hour sends the signature in "X-Signature". Older integrations passed it as
        // "HTTP_MEETHOUR_SIGNATURE" or a CGI-style "HTTP_X_SIGNATURE", so those still work.
        private static readonly string[] SignatureHeaderNames = { "X-Signature", "HTTP_X_SIGNATURE", "HTTP_MEETHOUR_SIGNATURE" };

        private static string? FindSignature(Dictionary<string, string> headers)
        {
            if (headers == null) return null;
            foreach (var name in SignatureHeaderNames)
            {
                foreach (var kv in headers)
                {
                    if (string.Equals(kv.Key, name, StringComparison.OrdinalIgnoreCase))
                        return kv.Value;
                }
            }
            return null;
        }

        private bool ValidateSignature(string payload, string signature)
        {
            return !string.IsNullOrEmpty(secret) && global::MeetHour.MeetHourWebhooks.VerifySignature(payload, signature, secret);
        }

        private Dictionary<string, object> ProcessEvent(Dictionary<string, object> data, string payload)
        {
            // System.Text.Json gives JsonElement values for Dictionary<string, object>, not strings.
            string? eventType = null;
            if (data.TryGetValue("event_type", out var eventTypeObj))
            {
                if (eventTypeObj is string s) eventType = s;
                else if (eventTypeObj is JsonElement el && el.ValueKind == JsonValueKind.String) eventType = el.GetString();
            }
            if (!string.IsNullOrEmpty(eventType))
            {
                return eventType switch
                {
                    "join_meeting" => HandleJoinMeeting(data),
                    "exit_meeting" => HandleExitMeeting(data),
                    "save_meeting_recording" => HandleSaveMeetingRecording(data),
                    _ => GenerateResponse(false, 400, "Unknown event type: " + eventType, data),
                };
            }
            return GenerateResponse(false, 400, "Event type missing.", data);
        }

        private Dictionary<string, object> HandleJoinMeeting(Dictionary<string, object> data)
        {
            return GenerateResponse(true, 200, "Join meeting event processed", data);
        }

        private Dictionary<string, object> HandleExitMeeting(Dictionary<string, object> data)
        {
            return GenerateResponse(true, 200, "Exit meeting event processed", data);
        }

        private Dictionary<string, object> HandleSaveMeetingRecording(Dictionary<string, object> data)
        {
            return GenerateResponse(true, 200, "Save meeting recording event processed", data);
        }

        private Dictionary<string, object> GenerateResponse(bool status, int code, string message, Dictionary<string, object> data)
        {
            var response = new Dictionary<string, object>
            {
                { "status", status },
                { "code", code },
                { "message", message }
            };

            if (data != null)
            {
                if (data.TryGetValue("event_type", out var eventType))
                {
                    response["event_type"] = eventType;
                }

                if (data.TryGetValue("event_id", out var eventId))
                {
                    response["event_id"] = eventId;
                }

                if (data.TryGetValue("timestamp", out var timestamp))
                {
                    response["timestamp"] = timestamp;
                }

                response["data"] = data;
            }

            return response;
        }
    }
}
