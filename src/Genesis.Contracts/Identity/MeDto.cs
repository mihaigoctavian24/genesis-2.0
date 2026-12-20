namespace Genesis.Contracts.Identity;

/// <summary>The authenticated caller, as identified by the <c>sub</c> claim of the access token.</summary>
public sealed record MeDto(Guid Id);
