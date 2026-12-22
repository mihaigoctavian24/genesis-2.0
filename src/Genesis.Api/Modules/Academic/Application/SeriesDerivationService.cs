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

        OfferingComponent? component;
        CourseOffering offering;
        await using (var db = scope.CreateDbContext<AcademicDbContext>())
        {
            component = await db.Components.AsNoTracking().FirstOrDefaultAsync(c => c.Id == componentId, ct);
            if (component is null)
            {
                return AcademicValidation.NotFound<IReadOnlyList<SeriesChange>>("component");
            }

            offering = await db.Offerings.AsNoTracking().FirstAsync(o => o.Id == component.OfferingId, ct);
        }

        var view = await calendar.GetAsync(scope, offering.SemesterId, ct);
        return view is null
            ? AcademicValidation.NotFound<IReadOnlyList<SeriesChange>>("semester")
            : await DeriveAsync(scope, [component], view.PeriodMask(offering.DeliveryPeriodId), ct);
    }

    /// <summary>
    /// Derives the series of <paramref name="components"/>, all of one offering whose delivery period has the weeks
    /// <paramref name="period"/>, in one write. The callers that already hold the components and the calendar (the generation, a
    /// change of the delivery period) use it, so nothing is read twice (code review WR-A-05).
    /// </summary>
    internal static async Task<AcademicResult<IReadOnlyList<SeriesChange>>> DeriveAsync(
        IUnitOfWorkScope scope,
        IReadOnlyList<OfferingComponent> components,
        WeekMask period,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(components);

        await using var db = scope.CreateDbContext<AcademicDbContext>();
        var removed = new List<string>();
        try
        {
            var desiredOf = new Dictionary<Guid, List<PlannedSeries>>();
            foreach (var component in components)
            {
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

                desiredOf[component.Id] = [.. derivation.Series.Select(d => Planned(d, period, component.SessionMinutes))];
            }

            var componentIds = desiredOf.Keys.ToList();
            var sections = await db.Sections.Where(s => componentIds.Contains(s.ComponentId)).OrderBy(s => s.Label).ToListAsync(ct);
            var sectionIds = sections.Select(s => s.Id).ToList();
            var existing = await db.Series.Where(s => sectionIds.Contains(s.SectionId)).ToListAsync(ct);
            var inUse = await InUseAsync(db, [.. existing.Select(s => s.Id)], ct);

            // Everything that blocks the regeneration is found before anything is written, so the answer names exactly the series
            // that hold it (D-21, code review WR-A-06): an ordinal that would vanish while something refers to it, and a series in
            // use whose new weeks or length its placements would no longer fit (WR-A-01).
            var plans = new List<(ComponentSection Section, RegenerationPlan Plan, Dictionary<int, MeetingSeries> Rows)>();
            var blocked = new List<string>();
            foreach (var section in sections)
            {
                var rows = existing.Where(s => s.SectionId == section.Id).ToDictionary(s => (int)s.Ordinal);
                var placed = rows.Values.Where(r => inUse.Contains(r.Id)).Select(r => (int)r.Ordinal).ToHashSet();
                var plan = SeriesRegeneration.Plan([.. rows.Values.Select(Stored)], desiredOf[section.ComponentId], placed);
                blocked.AddRange(plan.Conflicts.Select(ordinal => $"{section.Label}#{ordinal} would be removed, but placements or scheduled sessions refer to it."));
                foreach (var update in plan.Updated.Where(u => placed.Contains(u.New.Ordinal)))
                {
                    if (!await FitsAsync(db, rows[update.New.Ordinal].Id, update.New, ct))
                    {
                        blocked.Add($"{section.Label}#{update.New.Ordinal} would change its weeks or length, and its placements would no longer fit.");
                    }
                }

                removed.AddRange(plan.Removed.Select(ordinal => $"{section.Label}#{ordinal}"));
                plans.Add((section, plan, rows));
            }

            if (blocked.Count > 0)
            {
                return AcademicResult.Failed<IReadOnlyList<SeriesChange>>(
                    StatusCodes.Status409Conflict,
                    ErrorCodes.AcademicSeriesRegenerationConflict,
                    "The series cannot be derived again while placements or scheduled sessions depend on what would change; move them first.",
                    new Dictionary<string, string[]> { ["series"] = [.. blocked] });
            }

            var changes = new List<SeriesChange>();
            foreach (var (section, plan, rows) in plans)
            {
                Apply(db, section.Id, plan, rows, changes);
            }

            // The checks above ran on this transaction's snapshot; the database refuses a placement written concurrently (the
            // foreign key of a deleted series, the series guard of a changed one) and the whole operation is refused with it.
            await db.SaveChangesAsync(ct);
            return AcademicResult.Success<IReadOnlyList<SeriesChange>>(changes);
        }
        catch (Exception exception) when (exception is not OperationCanceledException
            && AcademicErrors.Translate<IReadOnlyList<SeriesChange>>(exception) is { } failure)
        {
            return failure.IsSuccess || failure.Failure.Code != ErrorCodes.AcademicSeriesRegenerationConflict || removed.Count == 0
                ? failure
                : AcademicResult.Failed<IReadOnlyList<SeriesChange>>(failure.Failure with
                {
                    Errors = new Dictionary<string, string[]> { ["series"] = [.. removed.Select(r => $"{r} may be used by a placement or a scheduled session written meanwhile.")] },
                });
        }
    }

    // The series a live placement, an occurrence or a reconciliation item refers to. Those are other modules' tables, read through
    // the database function that answers for them.
    private static async Task<HashSet<Guid>> InUseAsync(AcademicDbContext db, Guid[] series, CancellationToken ct) =>
        series.Length == 0
            ? []
            : (await db.Database.SqlQuery<Guid>($"SELECT u AS \"Value\" FROM genesis.meeting_series_in_use({series}) AS u").ToListAsync(ct)).ToHashSet();

    private static Task<bool> FitsAsync(AcademicDbContext db, Guid series, PlannedSeries planned, CancellationToken ct)
    {
        var mask = planned.Mask?.ToInt64();
        return db.Database.SqlQuery<bool>(
                $"SELECT genesis.series_placements_fit({series}, {planned.Pattern}, {planned.Parity}, {mask}::bigint, {planned.DurationMinutes}) AS \"Value\"")
            .SingleAsync(ct);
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
