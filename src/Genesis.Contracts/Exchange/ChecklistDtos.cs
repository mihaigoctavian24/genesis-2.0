namespace Genesis.Contracts.Exchange;

/// <summary>One step of the onboarding checklist of a faculty.</summary>
/// <param name="Key">One of <c>programs</c>, <c>groups</c>, <c>plans</c>, <c>teachers</c>, <c>availability</c>, <c>rules</c>.</param>
/// <param name="Status">One of <c>done</c>, <c>incomplete</c>, <c>missing</c>.</param>
/// <param name="Done">How many of the step's items are complete.</param>
/// <param name="Total">How many items the step has.</param>
/// <param name="Issues">Items that need attention: components whose pattern awaits confirmation, or hard contradictions between rules.</param>
public sealed record OnboardingStepDto(string Key, string Status, int Done, int Total, int Issues);

/// <summary>
/// What a faculty has set up for a semester and what is still missing, in the order the secretariat works through it:
/// programmes, groups, the plans offered, teachers, availabilities and rules.
/// </summary>
/// <param name="FacultyId">The faculty.</param>
/// <param name="SemesterId">The semester the plans, availabilities and rules are counted in.</param>
/// <param name="Steps">The six steps, in order.</param>
public sealed record OnboardingChecklistDto(Guid FacultyId, Guid SemesterId, IReadOnlyList<OnboardingStepDto> Steps);
