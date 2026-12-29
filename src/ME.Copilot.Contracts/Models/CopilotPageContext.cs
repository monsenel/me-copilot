using System.Text.Json;
using System.Text.Json.Serialization;

namespace ME.Copilot.Contracts;

/// <summary>Minimal page context supplied by any host so the Copilot can tailor its answers.</summary>
public sealed record CopilotPageContext(
    string Route,
    string? ProjectId,
    string? ProjectName,
    string? EntityType,
    string? EntityId,
    string WorkspaceMode,
    string Language,
    IReadOnlyDictionary<string, string>? Extra = null);

/// <summary>Serializes enums as lower-camel wire strings so JS/Blazor clients agree on names.</summary>
public sealed class CamelCaseEnumConverter<TEnum> : JsonConverter<TEnum> where TEnum : struct, Enum
{
    public override TEnum Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String)
        {
            var raw = reader.GetString();
            if (!string.IsNullOrWhiteSpace(raw) && Enum.TryParse<TEnum>(raw, ignoreCase: true, out var parsed))
                return parsed;
        }
        else if (reader.TokenType == JsonTokenType.Number && reader.TryGetInt32(out var number))
        {
            return (TEnum)Enum.ToObject(typeof(TEnum), number);
        }

        throw new JsonException($"Value is not a valid {typeof(TEnum).Name}.");
    }

    public override void Write(Utf8JsonWriter writer, TEnum value, JsonSerializerOptions options)
    {
        var name = value.ToString();
        writer.WriteStringValue(JsonNamingPolicy.CamelCase.ConvertName(name));
    }
}
