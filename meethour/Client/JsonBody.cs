using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace MeetHour
{
    /// <summary>
    /// Source-generated serialization metadata for the types the SDK itself serializes, so it works when
    /// reflection-based serialization is disabled (Native AOT, trimming, .NET file-based apps).
    /// </summary>
    [JsonSerializable(typeof(Dictionary<string, object>))]
    [JsonSerializable(typeof(JsonElement))]
    [JsonSerializable(typeof(JsonNode))]
    [JsonSerializable(typeof(JsonObject))]
    [JsonSerializable(typeof(JsonArray))]
    internal sealed partial class MeetHourJsonContext : JsonSerializerContext
    {
    }

    /// <summary>
    /// Turns request bodies into a <see cref="JsonObject"/>. <see cref="JsonNode"/>, <see cref="JsonElement"/>,
    /// JSON text, dictionaries, lists, arrays and primitive values are converted without reflection; any other
    /// object (anonymous objects, records, classes) needs reflection-based serialization.
    /// </summary>
    internal static class JsonBody
    {
        internal const string ReflectionDisabledMessage =
            "Reflection-based JSON serialization is disabled in this application (Native AOT, trimming or a .NET file-based app), " +
            "so request bodies of type '{0}' cannot be serialized. Pass an IDictionary<string, object?>, a JsonObject/JsonNode or a JsonElement instead.";

        public static JsonObject ToJsonObject(object? body)
        {
            switch (body)
            {
                case null:
                    return new JsonObject();
                case string s:
                    return JsonNode.Parse(s) as JsonObject ?? throw new ArgumentException("Request body must be a JSON object.", nameof(body));
            }

            return ToNode(body) as JsonObject
                ?? throw new ArgumentException("Request body must be a JSON object (a dictionary, JsonObject, JsonElement object or an object with properties).", nameof(body));
        }

        public static JsonNode? ToNode(object? value)
        {
            switch (value)
            {
                case null:
                    return null;
                case JsonNode node:
                    return JsonNode.Parse(node.ToJsonString());
                case JsonElement el:
                    return el.ValueKind == JsonValueKind.Undefined || el.ValueKind == JsonValueKind.Null ? null : JsonNode.Parse(el.GetRawText());
                case JsonDocument doc:
                    return JsonNode.Parse(doc.RootElement.GetRawText());
                case string s:
                    return JsonValue.Create(s);
                case bool b:
                    return JsonValue.Create(b);
                case int i:
                    return JsonValue.Create(i);
                case long l:
                    return JsonValue.Create(l);
                case short sh:
                    return JsonValue.Create(sh);
                case byte by:
                    return JsonValue.Create(by);
                case sbyte sb:
                    return JsonValue.Create(sb);
                case uint ui:
                    return JsonValue.Create(ui);
                case ulong ul:
                    return JsonValue.Create(ul);
                case ushort us:
                    return JsonValue.Create(us);
                case double d:
                    return JsonValue.Create(d);
                case float f:
                    return JsonValue.Create(f);
                case decimal m:
                    return JsonValue.Create(m);
                case char c:
                    return JsonValue.Create(c);
                case DateTime dt:
                    return JsonValue.Create(dt);
                case DateTimeOffset dto:
                    return JsonValue.Create(dto);
                case Guid g:
                    return JsonValue.Create(g);
                case Enum e:
                    // Same as the default serializer: the underlying number.
                    return JsonValue.Create(Convert.ToInt64(e, System.Globalization.CultureInfo.InvariantCulture));
                case IDictionary<string, object?> dict:
                    {
                        var obj = new JsonObject();
                        foreach (var kv in dict) obj[kv.Key] = ToNode(kv.Value);
                        return obj;
                    }
                case IReadOnlyDictionary<string, object?> rdict:
                    {
                        var obj = new JsonObject();
                        foreach (var kv in rdict) obj[kv.Key] = ToNode(kv.Value);
                        return obj;
                    }
                case IDictionary anyDict:
                    {
                        var obj = new JsonObject();
                        foreach (DictionaryEntry kv in anyDict)
                            obj[Convert.ToString(kv.Key, System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty] = ToNode(kv.Value);
                        return obj;
                    }
                case IEnumerable items:
                    {
                        var arr = new JsonArray();
                        foreach (var item in items) arr.Add(ToNode(item));
                        return arr;
                    }
            }

            return SerializeWithReflection(value);
        }

        private static JsonSerializerOptions? _reflectionOptions;

        [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Only reached when reflection-based serialization is enabled for the application.")]
        [UnconditionalSuppressMessage("AOT", "IL3050", Justification = "Only reached when reflection-based serialization is enabled for the application.")]
        private static JsonNode? SerializeWithReflection(object value)
        {
            if (!JsonSerializer.IsReflectionEnabledByDefault)
                throw new NotSupportedException(string.Format(System.Globalization.CultureInfo.InvariantCulture, ReflectionDisabledMessage, value.GetType().FullName));

            var options = _reflectionOptions ??= new JsonSerializerOptions { TypeInfoResolver = new DefaultJsonTypeInfoResolver() };
            return JsonSerializer.SerializeToNode(value, value.GetType(), options);
        }
    }
}
