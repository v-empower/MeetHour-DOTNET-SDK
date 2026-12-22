using System.Collections.Generic;

/// <summary>Builds the request bodies of the 1.0 Type classes.</summary>
internal static class LegacyBody
{
    /// <summary>
    /// Copies the properties of <paramref name="body"/> (an anonymous object) in order, then adds each
    /// extra field only when its value is not null, so unset optional fields are left out of the request.
    /// </summary>
    public static Dictionary<string, object?> WithOptional(object body, params (string Key, object? Value)[] optional)
    {
        var result = new Dictionary<string, object?>();
        foreach (var p in body.GetType().GetProperties())
            result[p.Name] = p.GetValue(body);
        foreach (var (key, value) in optional)
            if (value != null) result[key] = value;
        return result;
    }
}
