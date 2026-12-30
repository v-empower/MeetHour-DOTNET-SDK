using System;
using System.Collections.Generic;
using System.Text.Json;

namespace MeetHour
{
    /// <summary>
    /// Thrown when the API answers with HTTP status 400 or above, or with HTTP 2xx and <c>"success": false</c>.
    /// </summary>
    public class MeetHourApiException : Exception
    {
        /// <summary>HTTP status code of the response.</summary>
        public int Status { get; }

        /// <summary>The body's <c>code</c> value, as text, when present.</summary>
        public string? Code { get; }

        /// <summary>The body's <c>errors</c> value (validation errors), when present.</summary>
        public JsonElement? Errors { get; }

        /// <summary>The raw response body.</summary>
        public string? Body { get; }

        /// <summary>Creates the exception.</summary>
        public MeetHourApiException(int status, string message, string? code = null, JsonElement? errors = null, string? body = null)
            : base(message)
        {
            Status = status;
            Code = code;
            Errors = errors;
            Body = body;
        }
    }

    /// <summary>
    /// Thrown when the request never got an HTTP response: DNS, connection or TLS failure, or the client timeout.
    /// </summary>
    public class MeetHourNetworkException : Exception
    {
        /// <summary>Creates the exception.</summary>
        public MeetHourNetworkException(string message, Exception innerException) : base(message, innerException) { }
    }

    /// <summary>
    /// Thrown before sending when required fields are missing from the request body.
    /// </summary>
    public class MeetHourValidationException : ArgumentException
    {
        /// <summary>The endpoint name from the catalogue.</summary>
        public string Endpoint { get; }

        /// <summary>The required fields that were missing or null.</summary>
        public IReadOnlyList<string> MissingFields { get; }

        /// <summary>Creates the exception.</summary>
        public MeetHourValidationException(string endpoint, IReadOnlyList<string> missingFields)
            : base($"{endpoint}: missing required field(s): {string.Join(", ", missingFields)}")
        {
            Endpoint = endpoint;
            MissingFields = missingFields;
        }
    }

    /// <summary>Thrown by <see cref="MeetHourWebhooks.ConstructEvent"/> when a webhook cannot be trusted or read.</summary>
    public class MeetHourWebhookException : Exception
    {
        /// <summary>Creates the exception.</summary>
        public MeetHourWebhookException(string message, Exception? innerException = null) : base(message, innerException) { }
    }
}
