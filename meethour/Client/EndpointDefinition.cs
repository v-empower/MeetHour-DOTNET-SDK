using System.Collections.Generic;

namespace MeetHour
{
    /// <summary>
    /// One public API endpoint, as listed in <c>spec/endpoints.json</c>.
    /// </summary>
    public sealed class EndpointDefinition
    {
        /// <summary>Catalogue module, e.g. <c>meetings</c>.</summary>
        public string Module { get; }

        /// <summary>Catalogue name, e.g. <c>scheduleMeeting</c>.</summary>
        public string Name { get; }

        /// <summary><c>GET</c> or <c>POST</c>.</summary>
        public string Http { get; }

        /// <summary>Path relative to <c>{baseUrl}/api/{apiVersion}/</c> when <see cref="Versioned"/>, else to <c>{baseUrl}/</c>.</summary>
        public string Path { get; }

        /// <summary>Whether the path is under <c>/api/{apiVersion}/</c>.</summary>
        public bool Versioned { get; }

        /// <summary>Whether the request sends the bearer token.</summary>
        public bool Auth { get; }

        /// <summary>Fields that must be present and not null.</summary>
        public IReadOnlyList<string> Required { get; }

        /// <summary>Known optional fields. Other keys are passed through as well.</summary>
        public IReadOnlyList<string> Optional { get; }

        /// <summary>Fields sent as files. When one is present the request is <c>multipart/form-data</c>.</summary>
        public IReadOnlyList<string> Multipart { get; }

        /// <summary>Whether the endpoint answers with text (e.g. CSV) instead of JSON.</summary>
        public bool TextResponse { get; }

        /// <summary>When set, the server change this endpoint needs (e.g. a portal PR) is not deployed everywhere yet.</summary>
        public string? Pending { get; }

        /// <summary>Creates a definition.</summary>
        public EndpointDefinition(string module, string name, string http, string path, bool versioned, bool auth, string[] required, string[] optional,
            string[]? multipart = null, bool textResponse = false, string? pending = null)
        {
            Multipart = multipart ?? System.Array.Empty<string>();
            TextResponse = textResponse;
            Pending = pending;
            Module = module;
            Name = name;
            Http = http;
            Path = path;
            Versioned = versioned;
            Auth = auth;
            Required = required;
            Optional = optional;
        }

        /// <inheritdoc />
        public override string ToString() => $"{Module}.{Name} ({Http} {Path})";
    }
}
