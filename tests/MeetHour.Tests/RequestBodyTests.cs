using System.Collections;
using System.Collections.ObjectModel;
using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;

namespace MeetHour.Tests;

/// <summary>
/// Bodies converted without reflection (dictionaries, lists, JSON types, primitives) must produce the same JSON
/// as System.Text.Json's reflection-based serializer. samples/AotSmoke checks the same with reflection turned off.
/// </summary>
public class RequestBodyTests
{
    private enum Level { Low = 1, High = 2 }

    private static async Task<JsonObject> Sent(object body)
    {
        var (client, handler) = Clients.Create();
        await client.SendAsync(HttpMethod.Post, "custom/echo", body);
        return JsonNode.Parse(handler.Requests[0].Body!)!.AsObject();
    }

    [Fact]
    public async Task Dictionary_with_nested_values_matches_reflection_serializer()
    {
        var body = new Dictionary<string, object?>
        {
            ["s"] = "text", ["i"] = 1, ["l"] = 5_000_000_000L, ["d"] = 1.5, ["m"] = 2.25m, ["f"] = 0.5f,
            ["b"] = true, ["n"] = null, ["sh"] = (short)3, ["by"] = (byte)4, ["u"] = 7u, ["c"] = 'x',
            ["g"] = Guid.Parse("4d1e2f6b-8c1a-4a77-9d36-1f0c8f6a2b11"),
            ["dt"] = new DateTime(2026, 12, 24, 10, 30, 0, DateTimeKind.Utc),
            ["dto"] = new DateTimeOffset(2026, 12, 24, 10, 30, 0, TimeSpan.FromHours(5.5)),
            ["e"] = Level.High,
            ["arr"] = new[] { 2, 4 },
            ["list"] = new List<object?> { 1, "two", null, new[] { "x" } },
            ["nested"] = new Dictionary<string, object?> { ["k"] = new Dictionary<string, int> { ["deep"] = 9 } },
            ["ro"] = new ReadOnlyDictionary<string, object?>(new Dictionary<string, object?> { ["r"] = 1 }),
            ["ht"] = new Hashtable { ["h"] = "v" },
        };

        var sent = await Sent(body);
        var expected = JsonSerializer.SerializeToNode(body)!.AsObject();
        Assert.Equal(expected.ToJsonString(), sent.ToJsonString());
    }

    [Fact]
    public async Task Json_types_and_text_are_sent_as_given()
    {
        var obj = new JsonObject { ["a"] = 1, ["b"] = new JsonArray(1, 2) };
        using var doc = JsonDocument.Parse("{\"a\":1,\"b\":[1,2]}");

        Assert.Equal("{\"a\":1,\"b\":[1,2]}", (await Sent(obj)).ToJsonString());
        Assert.Equal("{\"a\":1,\"b\":[1,2]}", (await Sent(doc.RootElement)).ToJsonString());
        Assert.Equal("{\"a\":1,\"b\":[1,2]}", (await Sent("{\"a\":1,\"b\":[1,2]}")).ToJsonString());
        Assert.Equal(1, (int)obj["a"]!); // caller's object is not modified or detached
    }

    [Fact]
    public async Task Non_object_bodies_are_rejected()
    {
        var (client, _) = Clients.Create();
        await Assert.ThrowsAsync<ArgumentException>(() => client.SendAsync(HttpMethod.Post, "x", new[] { 1, 2 }));
        await Assert.ThrowsAsync<ArgumentException>(() => client.SendAsync(HttpMethod.Post, "x", "[1,2]"));
    }

    [Fact]
    public async Task Objects_use_reflection_when_it_is_enabled()
    {
        // Reflection-based serialization is on in this test host; with it off (samples/AotSmoke) the same call
        // throws NotSupportedException asking for a dictionary or JsonNode.
        Assert.True(JsonSerializer.IsReflectionEnabledByDefault);
        var sent = await Sent(new { meeting_id = "M", options = new { share_audio = 1 } });
        Assert.Equal("{\"meeting_id\":\"M\",\"options\":{\"share_audio\":1}}", sent.ToJsonString());
    }
}
