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
        var removed = new List<string>();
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
            var desired = derivation.Series.Select(s => Planned(s, period, component.SessionMinutes)).ToList();

            var changes = new List<SeriesChange>();
            foreach (var section in sections)
            {
                var rows = existing.Where(s => s.SectionId == section.Id).ToDictionary(s => (int)s.Ordinal);
                var plan = SeriesRegeneration.Plan([.. rows.Values.Select(Stored)], desired, new HashSet<int>());
                removed.AddRange(plan.Removed.Select(ordinal => $"{section.Label}#{ordinal}"));
                Apply(db, section.Id, plan, rows, changes);
            }

            // A series something refers to cannot be deleted: the database refuses and the whole operation is refused with it.
            await db.SaveChangesAsync(ct);
            return AcademicResult.Success<IReadOnlyList<SeriesChange>>(changes);
        }
        catch (Exception exception) when (exception is not OperationCanceledException
            && AcademicErrors.Translate<IReadOnlyList<SeriesChange>>(exception) is { } failure)
        {
            return failure.IsSuccess || failure.Failure.Code != ErrorCodes.AcademicSeriesRegenerationConflict
                ? failure
                : AcademicResult.Failed<IReadOnlyList<SeriesChange>>(failure.Failure with
                {
                    Errors = new Dictionary<string, string[]> { ["series"] = [.. removed.Select(r => $"{r} is used by placements or scheduled sessions.")] },
                });
        }
    }

    private static void Apply(
        AcademicDbContext db,
        Guid sectionId,
        RegenerationPlan plan,
        Dictionary<int, MeetingSeries> rows,
        List<SeriesChange> changes)
    {
        foreach (var ordinal in plan.Kept)
        {
            changes.Add(new SeriesChange(sectionId, ordinal, SeriesChangeKind.Kept));
        }

        foreach (var update in plan.Updated)
        {
            Set(rows[update.New.Ordinal], update.New);
            changes.Add(new SeriesChange(sectionId, update.New.Ordinal, SeriesChangeKind.Updated));
        }

        foreach (var addition in plan.Added)
        {
            var series = addition.Series;
            if (addition.Revives)
            {
                var row = rows[series.Ordinal];
                Set(row, series);
                row.RetiredAt = null;
            }
            else
            {
                db.Series.Add(new MeetingSeries(sectionId, (short)series.Ordinal, series.Pattern, series.Parity, series.Mask, (short)series.DurationMinutes));
            }

            changes.Add(new SeriesChange(sectionId, series.Ordinal, SeriesChangeKind.Added));
        }

        foreach (var ordinal in plan.Removed)
        {
            db.Series.Remove(rows[ordinal]);
            changes.Add(new SeriesChange(sectionId, ordinal, SeriesChangeKind.Removed));
        }
    }

    private static void Set(MeetingSeries row, PlannedSeries series)
    {
        row.WeekPattern = series.Pattern;
        row.Parity = series.Parity;
        row.FixedWeekMask = series.Mask;
        row.DurationMinutes = (short)series.DurationMinutes;
    }

    private static ExistingSeries Stored(MeetingSeries row) =>
        new(row.Ordinal, row.WeekPattern, row.Parity, row.FixedWeekMask, row.DurationMinutes, row.RetiredAt is not null);

    private static PlannedSeries Planned(DerivedSeries series, WeekMask period, short sessionMinutes)
    {
        var (pattern, parity, mask) = Persisted(series, period);
        return new PlannedSeries(series.Ordinal, pattern, parity, mask, sessionMinutes);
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
