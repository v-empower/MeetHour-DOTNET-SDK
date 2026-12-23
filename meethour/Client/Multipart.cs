using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace MeetHour
{
    /// <summary>
    /// A file to upload in a file field (e.g. <c>banner</c> or <c>file</c>). File fields also accept a file path
    /// (<see cref="string"/>, when the file exists), a <see cref="FileInfo"/>, a <see cref="Stream"/> or a <c>byte[]</c> directly.
    /// </summary>
    public sealed class MeetHourFile
    {
        private readonly byte[]? _bytes;
        private readonly string? _path;

        /// <summary>File name sent with the upload.</summary>
        public string FileName { get; }

        /// <summary>MIME type sent with the upload.</summary>
        public string ContentType { get; }

        private MeetHourFile(string fileName, string? contentType, byte[]? bytes, string? path)
        {
            FileName = string.IsNullOrEmpty(fileName) ? "file" : fileName;
            ContentType = string.IsNullOrEmpty(contentType) ? GuessContentType(FileName) : contentType!;
            _bytes = bytes;
            _path = path;
        }

        /// <summary>A file on disk. It is opened when the request is sent.</summary>
        public static MeetHourFile FromPath(string path, string? contentType = null)
        {
            if (string.IsNullOrEmpty(path)) throw new ArgumentException("File path is required.", nameof(path));
            if (!File.Exists(path)) throw new FileNotFoundException("File to upload was not found.", path);
            return new MeetHourFile(Path.GetFileName(path), contentType, null, path);
        }

        /// <summary>File contents in memory.</summary>
        public static MeetHourFile FromBytes(byte[] bytes, string fileName, string? contentType = null)
            => new MeetHourFile(fileName, contentType, bytes ?? throw new ArgumentNullException(nameof(bytes)), null);

        /// <summary>
        /// File contents from a stream, read from its current position to the end now (so the upload can be
        /// retried after a token refresh). The stream is not closed.
        /// </summary>
        public static MeetHourFile FromStream(Stream stream, string fileName, string? contentType = null)
        {
            if (stream == null) throw new ArgumentNullException(nameof(stream));
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            return new MeetHourFile(fileName, contentType, copy.ToArray(), null);
        }

        internal HttpContent CreateContent()
        {
            HttpContent content = _path != null
                ? new StreamContent(File.OpenRead(_path))
                : new ByteArrayContent(_bytes!);
            content.Headers.ContentType = MediaTypeHeaderValue.Parse(ContentType);
            return content;
        }

        /// <summary>Turns a value given for a file field into a file, or returns null when it is not one.</summary>
        internal static MeetHourFile? From(object? value) => value switch
        {
            MeetHourFile f => f,
            FileInfo info => FromPath(info.FullName),
            string path when path.Length > 0 && File.Exists(path) => FromPath(path),
            byte[] bytes => FromBytes(bytes, "file"),
            FileStream fs => FromStream(fs, Path.GetFileName(fs.Name)),
            Stream s => FromStream(s, "file"),
            _ => null,
        };

        private static string GuessContentType(string fileName)
        {
            switch (Path.GetExtension(fileName).ToLowerInvariant())
            {
                case ".png": return "image/png";
                case ".jpg":
                case ".jpeg": return "image/jpeg";
                case ".gif": return "image/gif";
                case ".webp": return "image/webp";
                case ".svg": return "image/svg+xml";
                case ".mp4": return "video/mp4";
                case ".webm": return "video/webm";
                case ".mov": return "video/quicktime";
                case ".csv": return "text/csv";
                case ".pdf": return "application/pdf";
                default: return "application/octet-stream";
            }
        }
    }

    /// <summary>Splits file fields out of a request body and builds <c>multipart/form-data</c>.</summary>
    internal static class MultipartBody
    {
        /// <summary>
        /// For endpoints with file fields, takes those fields out of <paramref name="body"/> when they hold a file.
        /// Returns the files (empty when none) and the body without them.
        /// </summary>
        public static List<KeyValuePair<string, MeetHourFile>> ExtractFiles(EndpointDefinition endpoint, ref object? body)
        {
            var files = new List<KeyValuePair<string, MeetHourFile>>();
            if (endpoint.Multipart.Count == 0 || body == null || body is string || body is JsonNode || body is JsonElement || body is JsonDocument)
                return files;

            IDictionary<string, object?>? rest = null;
            switch (body)
            {
                case IDictionary<string, object?> dict:
                    rest = new Dictionary<string, object?>(dict);
                    break;
                case IReadOnlyDictionary<string, object?> rdict:
                    rest = new Dictionary<string, object?>();
                    foreach (var kv in rdict) rest[kv.Key] = kv.Value;
                    break;
                case IDictionary:
                case IEnumerable:
                    return files;
                default:
                    rest = PropertiesOf(body);
                    if (rest == null) return files;
                    break;
            }

            foreach (var field in endpoint.Multipart)
            {
                if (!rest.TryGetValue(field, out var value) || value == null) continue;
                var file = MeetHourFile.From(value);
                if (file == null) continue;
                files.Add(new KeyValuePair<string, MeetHourFile>(field, file));
                rest.Remove(field);
            }

            if (files.Count > 0) body = rest;
            return files;
        }

        /// <summary>Top-level properties of an object body (anonymous object, record, class), by JSON name.</summary>
        [UnconditionalSuppressMessage("Trimming", "IL2075", Justification = "Only reached when reflection-based serialization is enabled; with it off a NotSupportedException asks for a dictionary.")]
        private static IDictionary<string, object?>? PropertiesOf(object body)
        {
            if (!JsonSerializer.IsReflectionEnabledByDefault)
            {
                // Without reflection the whole object cannot be read; let the normal path raise the clear error
                // unless the caller used a dictionary.
                return null;
            }

            var result = new Dictionary<string, object?>();
            foreach (var p in body.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (p.GetIndexParameters().Length != 0 || p.GetCustomAttribute<JsonIgnoreAttribute>() != null) continue;
                var name = p.GetCustomAttribute<JsonPropertyNameAttribute>()?.Name ?? p.Name;
                result[name] = p.GetValue(body);
            }
            return result;
        }

        /// <summary>
        /// The form: every field of <paramref name="payload"/> as text parts (nested objects and arrays in bracket
        /// notation, e.g. <c>questions[0][label]</c>; booleans as 1/0; null as an empty value), then the files.
        /// </summary>
        public static MultipartFormDataContent Build(JsonObject payload, IReadOnlyList<KeyValuePair<string, MeetHourFile>> files)
        {
            var form = new MultipartFormDataContent();
            foreach (var kv in payload) AddField(form, kv.Key, kv.Value);
            foreach (var file in files)
                form.Add(file.Value.CreateContent(), Quote(file.Key), Quote(file.Value.FileName));
            return form;
        }

        private static void AddField(MultipartFormDataContent form, string name, JsonNode? node)
        {
            switch (node)
            {
                case null:
                    // Laravel turns an empty field into null (e.g. "price": null removes the price).
                    form.Add(new StringContent(string.Empty), Quote(name));
                    break;
                case JsonObject obj:
                    foreach (var kv in obj) AddField(form, $"{name}[{kv.Key}]", kv.Value);
                    break;
                case JsonArray arr:
                    for (var i = 0; i < arr.Count; i++) AddField(form, $"{name}[{i}]", arr[i]);
                    break;
                case JsonValue value:
                    form.Add(new StringContent(Text(value)), Quote(name));
                    break;
            }
        }

        private static string Text(JsonValue value)
        {
            using var doc = JsonDocument.Parse(value.ToJsonString());
            var el = doc.RootElement;
            return el.ValueKind switch
            {
                JsonValueKind.String => el.GetString() ?? string.Empty,
                JsonValueKind.True => "1",
                JsonValueKind.False => "0",
                _ => el.GetRawText(),
            };
        }

        private static string Quote(string name) => "\"" + name.Replace("\"", "\\\"") + "\"";
    }
}
