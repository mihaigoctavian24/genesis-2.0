using System.Text.Json;
using System.Text.Json.Nodes;

namespace Genesis.Api.Modules.Rules.Domain;

/// <summary>
/// The JSON schema (draft 2020-12 subset) of a rule type's parameters, generated from the same <see cref="RuleField"/> list the
/// hand-written validators check (D-56): required members, the member types and bounds, <c>additionalProperties: false</c>.
/// </summary>
internal static class RuleParameterSchema
{
    /// <summary>The pattern of a time of day on a five-minute mark.</summary>
    public const string TimePattern = "^([01][0-9]|2[0-3]):[0-5][05]$";

    private const string Uuid = "uuid";

    /// <summary>The schema of the type's parameters.</summary>
    public static JsonElement For(RuleTypeDefinition type)
    {
        ArgumentNullException.ThrowIfNull(type);

        var properties = new JsonObject();
        foreach (var field in type.Fields)
        {
            properties[field.Name] = Property(field);
        }

        var required = new JsonArray();
        foreach (var field in type.Fields.Where(f => f.Required))
        {
            required.Add(field.Name);
        }

        var schema = new JsonObject
        {
            ["$schema"] = "https://json-schema.org/draft/2020-12/schema",
            ["type"] = "object",
            ["properties"] = properties,
            ["required"] = required,
            ["additionalProperties"] = false,
        };
        return JsonSerializer.SerializeToElement(schema);
    }

    private static JsonObject Property(RuleField field) => field.Kind switch
    {
        RuleFieldKind.Integer => Integer(field.Min, field.Max, field.Step),
        RuleFieldKind.IsoDay => Integer(1, 7, 1),
        RuleFieldKind.IsoDayList => List(Integer(1, 7, 1), 7),
        RuleFieldKind.Time => new JsonObject { ["type"] = "string", ["pattern"] = TimePattern },
        RuleFieldKind.Uuid => new JsonObject { ["type"] = "string", ["format"] = Uuid },
        RuleFieldKind.UuidList => List(new JsonObject { ["type"] = "string", ["format"] = Uuid }, RuleField.MaxIds),
        RuleFieldKind.WeekMask => new JsonObject { ["type"] = "integer", ["minimum"] = 1, ["maximum"] = long.MaxValue },
        _ => new JsonObject(),
    };

    private static JsonObject Integer(long min, long max, long step)
    {
        var node = new JsonObject { ["type"] = "integer", ["minimum"] = min, ["maximum"] = max };
        if (step > 1)
        {
            node["multipleOf"] = step;
        }

        return node;
    }

    private static JsonObject List(JsonObject items, int maxItems) =>
        new() { ["type"] = "array", ["items"] = items, ["minItems"] = 1, ["maxItems"] = maxItems, ["uniqueItems"] = true };
}
