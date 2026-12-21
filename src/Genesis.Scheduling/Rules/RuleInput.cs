namespace Genesis.Scheduling.Rules;

/// <summary>Whether a rule is a mandatory constraint or a penalised preference (BR-23). The caller decides.</summary>
public enum RuleStrength
{
    /// <summary>A mandatory constraint.</summary>
    Hard = 0,

    /// <summary>A preference penalised by weight.</summary>
    Soft = 1,
}

/// <summary>One active scheduling rule of an effective target, in the form the pure combination logic reads.</summary>
/// <param name="RuleId">Rule identity.</param>
/// <param name="OwnerFacultyId">Faculty that introduced the rule.</param>
/// <param name="TargetKind">Target kind (teacher, group, section, ...).</param>
/// <param name="TargetId">Target identity.</param>
/// <param name="Strength">Hard or soft.</param>
/// <param name="Parameters">Typed parameters; times are minutes since midnight and days are ISO 1..7.</param>
public sealed record RuleInput(Guid RuleId, Guid OwnerFacultyId, string TargetKind, Guid TargetId, RuleStrength Strength, RuleParameters Parameters);
