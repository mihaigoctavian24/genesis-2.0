using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Text.Json;
using Genesis.Scheduling.Rules;

namespace Genesis.Api.Modules.Rules.Domain;

/// <summary>
/// The catalog of rule types (D-30), the single place that knows them: SRS-RUL-02 and the class diagram of the rules module list
/// the 17 keys; <c>docs/03-model-de-date.md</c> section 7 gives the parameters and the target kinds. A new type is a new entry
/// here and needs no migration, because <c>rule_type</c> is a text column (SRS-NFR-FLX-06).
/// </summary>
internal static class RuleTypeCatalog
{
    private const string Teacher = RuleTargetKinds.Teacher;
    private const string Component = RuleTargetKinds.Component;
    private const string Section = RuleTargetKinds.Section;
    private const string Group = RuleTargetKinds.Group;
    private const string Program = RuleTargetKinds.Program;
    private const string Faculty = RuleTargetKinds.Faculty;

    private static readonly ImmutableArray<RuleTypeDefinition> Definitions =
    [
        // docs/03 §7, row teacher and row group: max_hours_per_day {"hours": 6}.
        Define("max_hours_per_day", "Maximum de ore pe zi", "Maximum hours per day", [Teacher, Group], null, false,
            p => new RuleParameters.MaxHoursPerDay(RuleParameterReader.Int(p, "hours") ?? 0),
            new RuleField("hours", RuleFieldKind.Integer, Min: 1, Max: 24)),

        // docs/03 §7, row teacher: max_days {"days": 3}.
        Define("max_days", "Maximum de zile", "Maximum days", [Teacher], null, false,
            p => new RuleParameters.MaxDays(RuleParameterReader.Int(p, "days") ?? 0),
            new RuleField("days", RuleFieldKind.Integer, Min: 1, Max: 7)),

        // docs/03 §7, row teacher: day_off {"day": 5}.
        Define("day_off", "Zi liberă", "Day off", [Teacher], null, true,
            p => new RuleParameters.DayOff(RuleParameterReader.Int(p, "day") ?? 0),
            new RuleField("day", RuleFieldKind.IsoDay)),

        // docs/03 §7, row teacher: not_before {"time": "10:00"}.
        Define("not_before", "Nu înainte de oră", "Not before", [Teacher], null, true,
            p => new RuleParameters.NotBefore(RuleParameterReader.Minute(p, "time") ?? 0),
            new RuleField("time", RuleFieldKind.Time)),

        // docs/03 §7, row teacher: building_only {"building_id": …}.
        Define("building_only", "Doar într-o clădire", "Building only", [Teacher], null, false,
            p => new RuleParameters.Other("building_only"),
            new RuleField("building_id", RuleFieldKind.Uuid)),

        // docs/03 §7, row component/section: fixed_day {"days": [2,4]}; D-59 adds the teacher target (the canonical example of SRS-RUL-06).
        Define("fixed_day", "Zile fixe", "Fixed days", [Teacher, Component, Section], null, true,
            p => new RuleParameters.FixedDays(RuleParameterReader.Days(p, "days")),
            new RuleField("days", RuleFieldKind.IsoDayList)),

        // docs/03 §7, rows component/section and program/faculty: time_window {"from": "08:30", "to": "14:50"}; the optional days narrow it.
        Define("time_window", "Fereastră de timp", "Time window", [Component, Section, Program, Faculty], null, true,
            p => new RuleParameters.AllowedWindow(
                RuleParameterReader.Days(p, "days"),
                RuleParameterReader.Minute(p, "from") ?? 0,
                RuleParameterReader.Minute(p, "to") ?? 0),
            new RuleField("from", RuleFieldKind.Time),
            new RuleField("to", RuleFieldKind.Time),
            new RuleField("days", RuleFieldKind.IsoDayList, Required: false)),

        // docs/03 §7, row component/section: room_pin {"room_id": …}.
        Define("room_pin", "Sală fixată", "Pinned room", [Component, Section], null, false,
            p => new RuleParameters.Other("room_pin"),
            new RuleField("room_id", RuleFieldKind.Uuid)),

        // docs/03 §7, row component/section: same_day_as {"section_id": …}; D-59 fixes the parameter name.
        Define("same_day_as", "În aceeași zi cu", "Same day as", [Component, Section], null, false,
            p => new RuleParameters.Other("same_day_as"),
            new RuleField("section_id", RuleFieldKind.Uuid)),

        // docs/03 §7, row component/section: after {"section_id": …} (the seminar after the lecture).
        Define("after", "După", "After", [Component, Section], null, false,
            p => new RuleParameters.Other("after"),
            new RuleField("section_id", RuleFieldKind.Uuid)),

        // docs/03 §7, row component/section: alternate_with {"section_id": …}; D-22 limits the target to a section.
        Define("alternate_with", "Alternează cu", "Alternates with", [Section], null, false,
            p => new RuleParameters.Other("alternate_with"),
            new RuleField("section_id", RuleFieldKind.Uuid)),

        // docs/03 §7, row group: free_day; D-59 gives {"day": n}.
        Define("free_day", "Zi liberă a grupei", "Free day", [Group], null, true,
            p => new RuleParameters.FreeDay(RuleParameterReader.Int(p, "day") ?? 0),
            new RuleField("day", RuleFieldKind.IsoDay)),

        // docs/03 §7, row group: no_gaps_over {"minutes": 120}.
        Define("no_gaps_over", "Fără pauze mai lungi de", "No gaps over", [Group], null, false,
            p => new RuleParameters.NoGapsOver(RuleParameterReader.Int(p, "minutes") ?? 0),
            new RuleField("minutes", RuleFieldKind.Integer, Min: 5, Max: 720, Step: 5)),

        // docs/03 §7, row program/faculty: preferred_buildings; D-59 gives {"building_ids": [...]}, snake_case like the other examples.
        Define("preferred_buildings", "Clădiri preferate", "Preferred buildings", [Program, Faculty], null, false,
            p => new RuleParameters.Other("preferred_buildings"),
            new RuleField("building_ids", RuleFieldKind.UuidList)),

        // docs/03 §7: blocked_window {"day": 4, "from": "08:00", "to": "12:50"}, always hard (BR-23).
        Define("blocked_window", "Fereastră blocată", "Blocked window", [Group, Program, Faculty, Component, Section], RuleStrengths.Hard, true,
            p => new RuleParameters.BlockedWindow(
                RuleParameterReader.Int(p, "day"),
                RuleParameterReader.Minute(p, "from") ?? 0,
                RuleParameterReader.Minute(p, "to") ?? 0),
            new RuleField("day", RuleFieldKind.IsoDay),
            new RuleField("from", RuleFieldKind.Time),
            new RuleField("to", RuleFieldKind.Time)),

        // docs/03 §7: avoid_window, the same interval penalised by weight, always soft (BR-23); the caller marks the typed form soft.
        Define("avoid_window", "Fereastră de evitat", "Avoid window", [Group, Program, Faculty, Component, Section], RuleStrengths.Soft, true,
            p => new RuleParameters.BlockedWindow(
                RuleParameterReader.Int(p, "day"),
                RuleParameterReader.Minute(p, "from") ?? 0,
                RuleParameterReader.Minute(p, "to") ?? 0),
            new RuleField("day", RuleFieldKind.IsoDay),
            new RuleField("from", RuleFieldKind.Time),
            new RuleField("to", RuleFieldKind.Time)),

        // docs/03 §7: online_weeks {"weeks_mask": 3584, "room_id": …}, always hard (BR-23), program or faculty.
        Define("online_weeks", "Săptămâni online", "Online weeks", [Program, Faculty], RuleStrengths.Hard, false,
            p => new RuleParameters.Other("online_weeks"),
            new RuleField("weeks_mask", RuleFieldKind.WeekMask),
            new RuleField("room_id", RuleFieldKind.Uuid)),
    ];

    private static readonly FrozenDictionary<string, RuleTypeDefinition> ByKey =
        Definitions.ToFrozenDictionary(d => d.Key, StringComparer.Ordinal);

    /// <summary>The types in catalog order.</summary>
    public static IReadOnlyList<RuleTypeDefinition> All => Definitions;

    /// <summary>The type with this key, or null when the catalog has none.</summary>
    public static RuleTypeDefinition? Find(string? key) => key is not null && ByKey.TryGetValue(key, out var type) ? type : null;

    /// <summary>The typed form of a rule's parameters for the combination logic; an unreadable document becomes <see cref="RuleParameters.Other"/>.</summary>
    public static RuleParameters ToScheduling(RuleTypeDefinition type, string parametersJson)
    {
        ArgumentNullException.ThrowIfNull(type);
        try
        {
            using var document = JsonDocument.Parse(parametersJson, new JsonDocumentOptions { MaxDepth = 8 });
            return RuleParameterValidators.Validate(type, document.RootElement).Count == 0
                ? type.ToScheduling(document.RootElement)
                : new RuleParameters.Other(type.Key);
        }
        catch (JsonException)
        {
            return new RuleParameters.Other(type.Key);
        }
    }

    private static RuleTypeDefinition Define(
        string key,
        string labelRo,
        string labelEn,
        string[] targets,
        string? fixedStrength,
        bool temporal,
        Func<JsonElement, RuleParameters> map,
        params RuleField[] fields) =>
        new(key, labelRo, labelEn, [.. targets], fixedStrength, [.. fields], temporal, map);
}
