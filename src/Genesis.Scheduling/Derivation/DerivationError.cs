namespace Genesis.Scheduling.Derivation;

/// <summary>A refused derivation request.</summary>
/// <param name="Code">Stable code: derivation.invalid_input, derivation.parity_count_mismatch, derivation.custom_mask_empty or derivation.custom_mask_outside_period.</param>
/// <param name="Message">English description.</param>
public sealed record DerivationError(string Code, string Message);
