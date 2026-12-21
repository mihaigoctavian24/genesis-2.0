using System.Collections.Immutable;

namespace Genesis.Scheduling.Calendar;

/// <summary>Outcome class of <see cref="WeekProposal.Propose"/>.</summary>
public enum WeekProposalStatus
{
    /// <summary>Weeks were proposed.</summary>
    Ok,

    /// <summary>The semester would have more than 63 teaching weeks.</summary>
    TooManyWeeks,

    /// <summary>The request itself is malformed.</summary>
    InvalidInput,
}

/// <summary>
/// The proposed teaching weeks and the no-teaching days of kept weeks, or the reason there are none. Equality compares
/// the weeks and days element by element.
/// </summary>
public sealed record WeekProposalResult
{
    private WeekProposalResult(WeekProposalStatus status, ImmutableArray<ProposedWeek> weeks, ImmutableArray<DateOnly> noTeachingDays, string? message)
    {
        Status = status;
        Weeks = weeks;
        NoTeachingDays = noTeachingDays;
        Message = message;
    }

    /// <summary>Outcome class.</summary>
    public WeekProposalStatus Status { get; }

    /// <summary>The kept weeks, numbered 1..N; empty unless <see cref="Status"/> is Ok.</summary>
    public ImmutableArray<ProposedWeek> Weeks { get; }

    /// <summary>Vacation days that fall inside kept weeks and the semester, sorted ascending.</summary>
    public ImmutableArray<DateOnly> NoTeachingDays { get; }

    /// <summary>Explanation for <see cref="WeekProposalStatus.InvalidInput"/> and <see cref="WeekProposalStatus.TooManyWeeks"/>.</summary>
    public string? Message { get; }

    /// <inheritdoc />
    public bool Equals(WeekProposalResult? other) =>
        other is not null && Status == other.Status && Message == other.Message
        && Weeks.AsSpan().SequenceEqual(other.Weeks.AsSpan())
        && NoTeachingDays.AsSpan().SequenceEqual(other.NoTeachingDays.AsSpan());

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Status, Message, Weeks.Length, NoTeachingDays.Length);

    internal static WeekProposalResult Ok(ImmutableArray<ProposedWeek> weeks, ImmutableArray<DateOnly> noTeachingDays) =>
        new(WeekProposalStatus.Ok, weeks, noTeachingDays, null);

    internal static WeekProposalResult TooManyWeeks(string message) => new(WeekProposalStatus.TooManyWeeks, [], [], message);

    internal static WeekProposalResult InvalidInput(string message) => new(WeekProposalStatus.InvalidInput, [], [], message);
}
