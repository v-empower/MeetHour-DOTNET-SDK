using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;

namespace MeetHour.Tests;

/// <summary>Fails when spec/endpoints.json lists an endpoint the SDK does not expose, or the two disagree.</summary>
public class CoverageTests
{
    [Fact]
    public void Every_catalogue_name_has_a_service_method_and_a_flat_method()
    {
        var missing = new List<string>();
        foreach (var e in Spec.Endpoints)
        {
            var module = Spec.Pascal(e.GetProperty("module").GetString()!);
            var method = Spec.Pascal(e.GetProperty("name").GetString()!) + "Async";

            var serviceProp = typeof(MeetHourClient).GetProperty(module);
            if (serviceProp == null) { missing.Add($"client.{module}"); continue; }
            if (FindBodyMethod(serviceProp.PropertyType, method) == null) missing.Add($"client.{module}.{method}");
            if (FindBodyMethod(typeof(MeetHourClient), method) == null) missing.Add($"client.{method}");
        }
        Assert.True(missing.Count == 0, "Missing SDK methods: " + string.Join(", ", missing));
    }

    [Fact]
    public void Catalogue_has_114_endpoints_and_text_endpoints_return_strings()
    {
        Assert.Equal(114, Spec.Endpoints.Count());
        Assert.Equal(114, EndpointCatalog.All.Count);
        foreach (var e in Spec.Endpoints)
        {
            var text = e.TryGetProperty("response", out var r) && r.GetString() == "text";
            var m = FindBodyMethod(typeof(MeetHourClient), Spec.Pascal(e.GetProperty("name").GetString()!) + "Async")!;
            Assert.Equal(text ? typeof(Task<string>) : typeof(Task<JsonElement>), m.ReturnType);
        }
    }

    [Fact]
    public void Endpoint_catalog_matches_spec_exactly()
    {
        var specNames = Spec.Endpoints.Select(e => e.GetProperty("name").GetString()!).ToList();
        Assert.Equal(specNames, EndpointCatalog.All.Select(e => e.Name).ToList());

        foreach (var e in Spec.Endpoints)
        {
            var def = EndpointCatalog.All.Single(d => d.Name == e.GetProperty("name").GetString());
            Assert.Equal(e.GetProperty("module").GetString(), def.Module);
            Assert.Equal(e.GetProperty("http").GetString(), def.Http);
            Assert.Equal(e.GetProperty("path").GetString(), def.Path);
            Assert.Equal(e.GetProperty("versioned").GetBoolean(), def.Versioned);
            Assert.Equal(e.GetProperty("auth").GetBoolean(), def.Auth);
            Assert.Equal(Spec.Strings(e, "required"), def.Required);
            Assert.Equal(Spec.Strings(e, "optional"), def.Optional);
            Assert.Equal(e.TryGetProperty("multipart", out _) ? Spec.Strings(e, "multipart") : Array.Empty<string>(), def.Multipart);
            Assert.Equal(e.TryGetProperty("response", out var resp) && resp.GetString() == "text", def.TextResponse);
            Assert.Equal(e.TryGetProperty("pending", out var pend) ? pend.GetString() : null, def.Pending);
        }
    }

    [Theory]
    [MemberData(nameof(Spec.Names), MemberType = typeof(Spec))]
    public async Task Every_endpoint_sends_the_right_request(string name)
    {
        var e = Spec.Get(name);
        var (client, handler) = Clients.Create();
        // Token endpoints must answer with an access_token, or the SDK treats the call as failed.
        handler.Respond(System.Net.HttpStatusCode.OK, "{\"success\":true,\"access_token\":\"at\"}");

        var body = new Dictionary<string, object?> { ["extra_key"] = "kept" };
        foreach (var field in Spec.Strings(e, "required")) body[field] = "v-" + field;

        var method = FindBodyMethod(typeof(MeetHourClient), Spec.Pascal(name) + "Async")!;
        await (Task)method.Invoke(client, new object?[] { body, CancellationToken.None })!;

        var req = Assert.Single(handler.Requests);
        var http = e.GetProperty("http").GetString()!;
        var path = e.GetProperty("path").GetString()!;
        var expectedUrl = e.GetProperty("versioned").GetBoolean()
            ? $"https://api.meethour.io/api/v1.2/{path}"
            : $"https://api.meethour.io/{path}";

        Assert.Equal(http, req.Method.Method);
        if (http == "GET")
        {
            Assert.StartsWith(expectedUrl, req.Url);
            Assert.Null(req.Body);
        }
        else
        {
            Assert.Equal(expectedUrl, req.Url);
            var sent = JsonNode.Parse(req.Body!)!.AsObject();
            Assert.Equal("kept", (string?)sent["extra_key"]);
            foreach (var field in Spec.Strings(e, "required"))
            {
                var value = sent[field];
                // contact_id on the multiple-contacts group endpoints is always sent as an array.
                if ((name == "addContactsToGroup" || name == "removeContactsFromGroup") && field == "contact_id")
                    value = Assert.Single(value!.AsArray());
                Assert.Equal("v-" + field, (string?)value);
            }
        }

        if (e.GetProperty("auth").GetBoolean()) Assert.Equal("Bearer token-1", req.Authorization);
        else Assert.Null(req.Authorization);
    }

    [Theory]
    [MemberData(nameof(Spec.Names), MemberType = typeof(Spec))]
    public async Task Every_endpoint_checks_required_fields_before_sending(string name)
    {
        var e = Spec.Get(name);
        var required = Spec.Strings(e, "required");
        if (required.Length == 0) return;

        // No client credentials/refresh token on the client, so auth defaults cannot fill anything in.
        var (client, handler) = Clients.Create(new MeetHourClientOptions { AccessToken = "t" });
        var method = FindBodyMethod(typeof(MeetHourClient), Spec.Pascal(name) + "Async")!;

        var ex = await Assert.ThrowsAsync<MeetHourValidationException>(() =>
            (Task)method.Invoke(client, new object?[] { new Dictionary<string, object?>(), CancellationToken.None })!);

        Assert.Equal(required, ex.MissingFields);
        Assert.Empty(handler.Requests);
    }

    private static MethodInfo? FindBodyMethod(Type type, string name) =>
        type.GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .FirstOrDefault(m => m.Name == name
                && (m.ReturnType == typeof(Task<JsonElement>) || m.ReturnType == typeof(Task<string>))
                && m.GetParameters().Length == 2
                && m.GetParameters()[0].ParameterType == typeof(object)
                && m.GetParameters()[1].ParameterType == typeof(CancellationToken));
}
