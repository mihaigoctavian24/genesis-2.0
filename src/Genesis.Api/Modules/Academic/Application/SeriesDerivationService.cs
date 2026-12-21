using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Academic.Domain;
using Genesis.Api.Modules.Academic.Persistence;
using Genesis.Api.Modules.Academic.Public;
using Genesis.Api.Modules.Calendar.Public;
using Genesis.Scheduling.Derivation;
using Genesis.Scheduling.Model;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Academic.Application;

/// <summary>
/// The series derivation of a component (<see cref="ISeriesDerivationService"/>), run in the caller's transaction. It holds no
/// unit of work and commits nothing. The weeks of the delivery period are read through the scope-taking calendar, never the
/// cached one, so a period the caller has just written and not yet committed is the one the series follow.
/// </summary>
internal sealed class SeriesDerivationService(ISemesterCalendar calendar) : ISeriesDerivationService
{
    /// <inheritdoc />
    public async Task<AcademicResult<IReadOnlyList<SeriesChange>>> DeriveForComponentAsync(IUnitOfWorkScope scope, Guid componentId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);

        await using var db = scope.CreateDbContext<AcademicDbContext>();
        try
        {
            var component = await db.Components.AsNoTracking().FirstOrDefaultAsync(c => c.Id == componentId, ct);
            if (component is null)
            {
                return AcademicValidation.NotFound<IReadOnlyList<SeriesChange>>("component");
            }

            var offering = await db.Offerings.AsNoTracking().FirstAsync(o => o.Id == component.OfferingId, ct);
            var view = await calendar.GetAsync(scope, offering.SemesterId, ct);
            if (view is null)
            {
                return AcademicValidation.NotFound<IReadOnlyList<SeriesChange>>("semester");
            }

            var period = view.PeriodMask(offering.DeliveryPeriodId);
            var derivation = SeriesDerivation.Derive(new DerivationRequest(
                component.TotalSessions,
                period,
                PolicyOf(component.RecurrencePolicy),
                ParityOf(component.Parity),
                component.CustomWeekMask));
            if (derivation.Error is { } error)
            {
                return AcademicResult.Failed<IReadOnlyList<SeriesChange>>(
                    StatusCodes.Status422UnprocessableEntity,
                    ErrorCodes.ValidationFailed,
                    $"{error.Code}: {error.Message}",
                    new Dictionary<string, string[]> { ["series"] = [error.Message] });
            }

            var sections = await db.Sections.Where(s => s.ComponentId == componentId).OrderBy(s => s.Label).ToListAsync(ct);
            var sectionIds = sections.Select(s => s.Id).ToList();
            var existing = await db.Series.Where(s => sectionIds.Contains(s.SectionId)).ToListAsync(ct);

            var changes = new List<SeriesChange>();
            foreach (var section in sections)
            {
                Apply(db, section.Id, component.SessionMinutes, period, derivation.Series, existing.Where(s => s.SectionId == section.Id).ToDictionary(s => (int)s.Ordinal), changes);
            }

            await db.SaveChangesAsync(ct);
            return AcademicResult.Success<IReadOnlyList<SeriesChange>>(changes);
        }
        catch (Exception exception) when (exception is not OperationCanceledException
            && AcademicErrors.Translate<IReadOnlyList<SeriesChange>>(exception) is { } failure)
        {
            return failure;
        }
    }

    private static void Apply(
        AcademicDbContext db,
        Guid sectionId,
        short sessionMinutes,
        WeekMask period,
        IReadOnlyList<DerivedSeries> derived,
        Dictionary<int, MeetingSeries> byOrdinal,
        List<SeriesChange> changes)
    {
        foreach (var series in derived)
        {
            var (pattern, parity, mask) = Persisted(series, period);
            if (!byOrdinal.TryGetValue(series.Ordinal, out var row))
            {
                db.Series.Add(new MeetingSeries(sectionId, (short)series.Ordinal, pattern, parity, mask, sessionMinutes));
                changes.Add(new SeriesChange(sectionId, series.Ordinal, SeriesChangeKind.Added));
                continue;
            }

            // A retired series of the same ordinal is taken back, so the ordinal stays one row.
            var revived = row.RetiredAt is not null;
            var differs = row.WeekPattern != pattern || row.Parity != parity || row.FixedWeekMask != mask || row.DurationMinutes != sessionMinutes;
            if (!revived && !differs)
            {
                changes.Add(new SeriesChange(sectionId, series.Ordinal, SeriesChangeKind.Kept));
                continue;
            }

            row.WeekPattern = pattern;
            row.Parity = parity;
            row.FixedWeekMask = mask;
            row.DurationMinutes = sessionMinutes;
            row.RetiredAt = null;
            changes.Add(new SeriesChange(sectionId, series.Ordinal, revived ? SeriesChangeKind.Added : SeriesChangeKind.Updated));
        }

        var keep = derived.Select(s => s.Ordinal).ToHashSet();
        foreach (var row in byOrdinal.Values.Where(r => r.RetiredAt is null && !keep.Contains(r.Ordinal)).OrderBy(r => r.Ordinal))
        {
            db.Series.Remove(row);
            changes.Add(new SeriesChange(sectionId, row.Ordinal, SeriesChangeKind.Removed));
        }
    }

    // A weekly series follows the whole period and a biweekly one the parity of its weeks, so neither stores a mask; a custom
    // series stores its weeks. A biweekly series whose domain has one parity records it, one that still has both stays free.
    private static (string Pattern, string Parity, WeekMask? Mask) Persisted(DerivedSeries series, WeekMask period) => series.Pattern switch
    {
        SeriesPattern.Weekly => (SeriesPatterns.Weekly, Parities.Free, null),
        SeriesPattern.Biweekly => (SeriesPatterns.Biweekly, FixedParityOf(series.MaskDomain, period), null),
        _ => (SeriesPatterns.Custom, Parities.Free, series.MaskDomain[0]),
    };

    private static string FixedParityOf(System.Collections.Immutable.ImmutableArray<WeekMask> domain, WeekMask period) =>
        domain.Length != 1
            ? Parities.Free
            : domain[0] == WeekMask.Odd(WeekMask.MaxWeeks).Within(period) ? Parities.Odd : Parities.Even;

    private static RecurrencePolicy PolicyOf(string policy) => policy switch
    {
        RecurrencePolicies.Weekly => RecurrencePolicy.Weekly,
        RecurrencePolicies.Biweekly => RecurrencePolicy.Biweekly,
        RecurrencePolicies.Custom => RecurrencePolicy.Custom,
        _ => RecurrencePolicy.Derived,
    };

    private static ParityChoice ParityOf(string parity) => parity switch
    {
        Parities.Odd => ParityChoice.Odd,
        Parities.Even => ParityChoice.Even,
        _ => ParityChoice.Free,
    };
}
