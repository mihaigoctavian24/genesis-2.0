using System.Text.Json;
using System.Text.Json.Serialization;

namespace Genesis.Contracts.Rules;

/// <summary>A rule that contradicts another one (BR-25): both cannot hold at once.</summary>
/// <param name="RuleId">The other rule.</param>
/// <param name="OwnerFacultyId">The faculty that owns the other rule.</param>
public sealed record RuleContradictionPartyDto(Guid RuleId, Guid OwnerFacultyId);

/// <summary>A hard contradiction a rule is part of, computed when the rules are read, so every faculty involved sees it (D-33).</summary>
/// <param name="Kind">
/// <c>disjoint_fixed_days</c> (the fixed-day sets, "only on these days", share no day), <c>fixed_day_vs_day_off</c> (every day they
/// share is a day off or a free day), <c>disjoint_allowed_windows</c> (the allowed windows of a day share no minute) or
/// <c>allowed_window_blocked</c> (blocked windows cover the allowed window of a day a time window names). The rules of a target are
/// checked with those of the targets above it (component, programme, faculty, parent groups).
/// </param>
/// <param name="Others">The other rules of the contradiction, with their owner faculties.</param>
public sealed record RuleContradictionDto(string Kind, IReadOnlyList<RuleContradictionPartyDto> Others);

/// <summary>A scheduling rule (R-03): a restriction of a secretariat on a teacher, a component, a section, a group, a programme or a faculty.</summary>
/// <param name="Id">Identifier.</param>
/// <param name="SemesterId">The semester the rule holds in.</param>
/// <param name="OwnerFacultyId">The faculty that introduced the rule; its secretariat alone changes it.</param>
/// <param name="TargetKind"><c>teacher</c>, <c>component</c>, <c>section</c>, <c>group</c>, <c>program</c> or <c>faculty</c>.</param>
/// <param name="TargetId">The target.</param>
/// <param name="RuleType">A key of <c>GET /rule-types</c>.</param>
/// <param name="Params">The parameters of the type, a JSON object that follows the schema of the type.</param>
/// <param name="Strength"><c>hard</c> (a mandatory constraint) or <c>soft</c> (a penalised preference).</param>
/// <param name="Weight">The penalty of a soft rule, 1 to 1000; null for a hard one.</param>
/// <param name="IsActive">False for a rule that is kept but not applied.</param>
/// <param name="Note">A free comment of the secretariat.</param>
/// <param name="TargetMissing">True when the target no longer exists; such a rule is left out of the combination and the contradictions.</param>
/// <param name="Contradictions">The hard contradictions the rule is part of; empty for a soft or inactive rule.</param>
public sealed record RuleDto(
    Guid Id,
    Guid SemesterId,
    Guid OwnerFacultyId,
    string TargetKind,
    Guid TargetId,
    string RuleType,
    JsonElement Params,
    string Strength,
    int? Weight,
    bool IsActive,
    string? Note,
    bool TargetMissing,
    IReadOnlyList<RuleContradictionDto> Contradictions);

/// <summary>Body of <c>POST /rules</c>.</summary>
/// <param name="SemesterId">The semester; it must not be archived.</param>
/// <param name="TargetKind"><c>teacher</c>, <c>component</c>, <c>section</c>, <c>group</c>, <c>program</c> or <c>faculty</c>; the type decides which are allowed.</param>
/// <param name="TargetId">The target.</param>
/// <param name="RuleType">A key of <c>GET /rule-types</c>.</param>
/// <param name="Params">The parameters, checked against the schema of the type and for meaning.</param>
/// <param name="OwnerFacultyId">The faculty the rule is introduced for; absent when the caller is the secretariat of one faculty only.</param>
/// <param name="Strength"><c>hard</c> or <c>soft</c>; absent means the strength the type fixes, else <c>hard</c>.</param>
/// <param name="Weight">Required, 1 to 1000, for a soft rule and absent for a hard one.</param>
/// <param name="IsActive">Absent means active.</param>
/// <param name="Note">A comment of at most 500 characters.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RuleCreate(
    Guid SemesterId,
    string TargetKind,
    Guid TargetId,
    string RuleType,
    JsonElement Params,
    Guid? OwnerFacultyId = null,
    string? Strength = null,
    int? Weight = null,
    bool? IsActive = null,
    string? Note = null);

/// <summary>Body of <c>PATCH /rules/{id}</c>; a null member is absent (F-15). The target, the type, the semester and the owner never change.</summary>
/// <param name="Params">The new parameters, which replace the old ones.</param>
/// <param name="Strength">The new strength; hard drops the weight.</param>
/// <param name="Weight">The new weight of a soft rule.</param>
/// <param name="IsActive">Activates or deactivates the rule.</param>
/// <param name="Note">The new comment; an empty text removes it.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RulePatch(JsonElement? Params = null, string? Strength = null, int? Weight = null, bool? IsActive = null, string? Note = null);

/// <summary>Something a secretariat should look at in a rule the API accepted; never a refusal.</summary>
/// <param name="Code"><c>rules.contradiction</c> or <c>rules.teacher.shared</c>.</param>
/// <param name="Message">A short explanation in English; interfaces show their own text for the code.</param>
/// <param name="Data">The values the warning is about, a JSON object that depends on the code.</param>
public sealed record RuleWarningDto(string Code, string? Message, JsonElement Data);

/// <summary>The answer to a write of a rule: the rule, the estimated impact of a temporal rule and the warnings.</summary>
/// <param name="Rule">The rule as stored.</param>
/// <param name="Impact">The fraction, 0 to 1, of the start times of the target programme's time grid the rule removes; null for a rule that does not restrict days or times, and for a target with no single programme (a teacher or a faculty).</param>
/// <param name="Warnings">The contradictions with other rules and the notice that a teacher's rule holds for every faculty the teacher belongs to.</param>
public sealed record RuleWriteResultDto(RuleDto Rule, double? Impact, IReadOnlyList<RuleWarningDto> Warnings);

/// <summary>A numeric limit of the combination and the rules it comes from.</summary>
/// <param name="Value">The combined value.</param>
/// <param name="RuleIds">The rules that contribute, sorted.</param>
public sealed record CombinedLimitDto(int Value, IReadOnlyList<Guid> RuleIds);

/// <summary>The earliest start of the day of the combination and the rules it comes from.</summary>
/// <param name="Time">The time as <c>HH:mm</c>.</param>
/// <param name="RuleIds">The rules that contribute, sorted.</param>
public sealed record CombinedTimeDto(string Time, IReadOnlyList<Guid> RuleIds);

/// <summary>A weekday of the combination and the rules that set it.</summary>
/// <param name="Day">ISO weekday, 1 (Monday) to 7 (Sunday).</param>
/// <param name="RuleIds">The rules that contribute, sorted.</param>
public sealed record CombinedDayDto(int Day, IReadOnlyList<Guid> RuleIds);

/// <summary>An interval of one day in the combination.</summary>
/// <param name="Day">ISO weekday.</param>
/// <param name="From">Start as <c>HH:mm</c>.</param>
/// <param name="To">End as <c>HH:mm</c>.</param>
/// <param name="IsEmpty">True when the allowed windows of the day share no minute.</param>
/// <param name="RuleIds">The rules that contribute, sorted.</param>
public sealed record CombinedIntervalDto(int Day, string From, string To, bool IsEmpty, IReadOnlyList<Guid> RuleIds);

/// <summary>The combination of the rules of one strength (BR-24): limits take the minimum, days off and blocked windows the union, allowed windows and fixed days the intersection.</summary>
/// <param name="MaxHoursPerDay">The smallest hour limit.</param>
/// <param name="MaxDays">The smallest day limit.</param>
/// <param name="NoGapsOver">The smallest gap limit, in minutes.</param>
/// <param name="NotBefore">The latest earliest start.</param>
/// <param name="DaysOff">The days kept free, by day.</param>
/// <param name="FixedDays">The only days the target may be held on: the intersection of the fixed-day rules, by day; see <paramref name="FixedDayRuleIds"/>.</param>
/// <param name="BlockedWindows">The intervals in which nothing may happen, by day and start.</param>
/// <param name="AllowedWindows">The intersection of the allowed windows of each constrained day; a day with no entry is not constrained.</param>
/// <param name="FixedDayRuleIds">The fixed-day rules, sorted; empty when none applies. Non-empty with an empty <paramref name="FixedDays"/> means no day is left.</param>
public sealed record ConstraintSetDto(
    CombinedLimitDto? MaxHoursPerDay,
    CombinedLimitDto? MaxDays,
    CombinedLimitDto? NoGapsOver,
    CombinedTimeDto? NotBefore,
    IReadOnlyList<CombinedDayDto> DaysOff,
    IReadOnlyList<CombinedDayDto> FixedDays,
    IReadOnlyList<CombinedIntervalDto> BlockedWindows,
    IReadOnlyList<CombinedIntervalDto> AllowedWindows,
    IReadOnlyList<Guid> FixedDayRuleIds);

/// <summary>The combined constraints of one target, hard and soft kept apart.</summary>
/// <param name="Hard">The combination of the hard rules.</param>
/// <param name="Soft">The combination of the soft rules.</param>
public sealed record CombinedConstraintsDto(ConstraintSetDto Hard, ConstraintSetDto Soft);

/// <summary>The answer of <c>GET /rules</c>.</summary>
/// <param name="Items">The rules the caller may see, by target, type and identifier.</param>
/// <param name="Combined">With <c>targetKind=teacher&amp;targetId=...</c>: the combination of every visible active rule of that teacher, across faculties; otherwise null.</param>
public sealed record RuleListDto(IReadOnlyList<RuleDto> Items, CombinedConstraintsDto? Combined);
