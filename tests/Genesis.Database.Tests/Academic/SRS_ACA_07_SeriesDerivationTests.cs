using System.Net;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Academic.Domain;
using Genesis.Api.Modules.Academic.Persistence;
using Genesis.Api.Modules.Academic.Public;
using Genesis.Api.Modules.Calendar.Domain;
using Genesis.Api.Modules.Calendar.Persistence;
using Genesis.Contracts.Academic;
using Genesis.Contracts.Calendar;
using Genesis.Database.Tests.Infrastructure;
using Genesis.Scheduling.Model;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Genesis.Database.Tests.Academic;

/// <summary>
/// SRS-ACA-07 (D-19): the meeting series of a generated component follow the derivation cases of P04.15 (weekly series per full
/// period, a biweekly series for the rest, a spread custom series when no regular pattern fits), carry masks inside the delivery
/// period, and are written by ordinal in the caller's transaction from the period as that transaction sees it.
/// </summary>
public sealed class SRS_ACA_07_SeriesDerivationTests(PostgresFixture fixture) : IAsyncLifetime
{
    private const ulong FullMask = 0x3FFF;

    private AcademicTestData _academic = null!;
    private OfferingTestData _offerings = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _academic = await AcademicTestData.CreateAsync(fixture, nameof(SRS_ACA_07_SeriesDerivationTests));
        _offerings = new OfferingTestData(_academic);
    }

    public async ValueTask DisposeAsync() => await _academic.DisposeAsync();

    private HttpClient Sf1 => _academic.Sf(_academic.F1);

    // The series of the lecture of the course's offering: one section (the series SA), so the rows are the series of that section.
    private async Task<List<(int Ordinal, string Pattern, string Parity, long? Mask, int Duration)>> LectureSeriesAsync(Guid course)
    {
        await using var s = await Session.BeginAsync(_academic.Data.Database, DatabaseRoles.Migrator);
        var rows = await s.RowsAsync(
            "SELECT m.ordinal, m.week_pattern, m.parity, m.fixed_week_mask, m.duration_minutes FROM meeting_series m " +
            "JOIN component_section s ON s.id = m.section_id JOIN offering_component c ON c.id = s.component_id " +
            "JOIN course_offering o ON o.id = c.offering_id WHERE o.course_id = $1 AND c.activity_type = 'lecture' ORDER BY m.ordinal",
            course);
        return [.. rows.Select(r => ((int)(short)r[0]!, (string)r[1]!, (string)r[2]!, (long?)r[3], (int)(short)r[4]!))];
    }

    private async Task<Guid> NewGridAsync(int sessionMinutes)
    {
        using var grid = await AcademicTestData.SendAsync(
            _academic.Data.AsSg(),
            HttpMethod.Post,
            "/api/v1/time-grids",
            new TimeGridCreate("Grilă de " + sessionMinutes, 5, new Dictionary<string, DayWindowDto> { ["1"] = new("08:00", "20:00") }, [], sessionMinutes));
        return (await AcademicTestData.ReadAsync<TimeGridDto>(grid)).Id;
    }

    private async Task<Guid> OfferLectureAsync(string code, int weeklyHours, string calendarMode = "standard", Guid? grid = null)
    {
        ProgramDto program;
        if (grid is null)
        {
            (program, _) = await _academic.CreateProgramAsync(calendarMode: calendarMode);
        }
        else
        {
            using var response = await AcademicTestData.SendAsync(
                Sf1,
                HttpMethod.Post,
                "/api/v1/programs",
                new ProgramCreate(_academic.F1, _academic.NextUpperCode(), "Program cu grilă proprie", "bachelor", "ro", "full_time", calendarMode, grid.Value, 3));
            program = await AcademicTestData.ReadAsync<ProgramDto>(response);
        }

        await _offerings.NewTreeAsync(program.Id);
        var course = await _offerings.NewCourseAsync(program.Id, code, OfferingTestData.Hours(lecture: weeklyHours));
        var result = await OfferingTestData.GenerateAsync(Sf1, OfferingTestData.Request(_offerings.Semester, [program.Id], 1));
        result.Created.Should().Be(1, because: string.Join(',', result.Skipped.Select(s => s.Reason)));
        return course.Id;
    }

    [Fact]
    public async Task SRS_ACA_07_a_whole_number_of_periods_gives_weekly_series_by_ordinal()
    {
        await _offerings.AddFullPeriodAsync();

        // 2 weekly hours on 14 weeks are 14 sessions: one weekly series; 4 hours are 28: two
        var one = await LectureSeriesAsync(await OfferLectureAsync("W2", 2));
        var two = await LectureSeriesAsync(await OfferLectureAsync("W4", 4));

        one.Should().Equal([(1, "weekly", "free", (long?)null, 80)]);
        two.Should().Equal([(1, "weekly", "free", (long?)null, 80), (2, "weekly", "free", (long?)null, 80)]);
    }

    [Fact]
    public async Task SRS_ACA_07_half_a_period_of_sessions_is_one_biweekly_series_with_a_free_parity()
    {
        await _offerings.AddFullPeriodAsync();

        // 7 sessions on 14 weeks: odd and even weeks both have 7, so the parity stays free
        var series = await LectureSeriesAsync(await OfferLectureAsync("B1", 1));

        series.Should().Equal([(1, "biweekly", "free", (long?)null, 80)]);
    }

    [Fact]
    public async Task SRS_ACA_07_a_period_and_a_half_is_a_weekly_series_then_a_biweekly_one()
    {
        await _offerings.AddFullPeriodAsync();

        var series = await LectureSeriesAsync(await OfferLectureAsync("M3", 3));

        series.Select(s => (s.Ordinal, s.Pattern, s.Parity)).Should().Equal([(1, "weekly", "free"), (2, "biweekly", "free")]);
    }

    [Fact]
    public async Task SRS_ACA_07_a_period_of_seven_weeks_has_one_parity_with_the_right_number_of_weeks_and_the_series_records_it()
    {
        // M1 has the 7 weeks 1..7; 1 weekly hour is (2·1·7·40 + 80) / 160 = 4 sessions: the odd weeks 1, 3, 5, 7
        var series = await LectureSeriesAsync(await OfferLectureAsync("MOD4", 1, "modular"));

        series.Should().Equal([(1, "biweekly", "odd", (long?)null, 80)]);
    }

    [Fact]
    public async Task SRS_ACA_07_sessions_that_fit_no_regular_pattern_are_one_custom_series_spread_inside_the_period_and_flagged()
    {
        await _offerings.AddFullPeriodAsync();
        var gridId = await NewGridAsync(55);

        // 1 weekly hour in sessions of 55 minutes over 14 weeks: (2·14·40 + 55) / 110 = 10 sessions, neither 14 nor 7
        var course = await OfferLectureAsync("AMB10", 1, grid: gridId);

        var series = await LectureSeriesAsync(course);
        var only = series.Should().ContainSingle().Subject;
        only.Should().Match<(int Ordinal, string Pattern, string Parity, long? Mask, int Duration)>(s => s.Ordinal == 1 && s.Pattern == "custom" && s.Parity == "free" && s.Duration == 55);
        var mask = WeekMask.FromInt64(only.Mask!.Value);
        mask.Count.Should().Be(10);
        mask.IsSubsetOf(new WeekMask(FullMask)).Should().BeTrue();

        var offering = await _offerings.OfferingOfAsync(course);
        using var components = await AcademicTestData.SendAsync(Sf1, HttpMethod.Get, $"/api/v1/offerings/{offering}/components");
        var lecture = (await AcademicTestData.ReadAsync<ComponentDto[]>(components)).Single();
        lecture.Should().Match<ComponentDto>(c => c.TotalSessions == 10 && c.SessionMinutes == 55 && c.RecurrencePolicy == "derived" && c.NeedsPattern);
        lecture.Sections.Single().Series.Single().Weeks.Should().Equal(mask.Weeks());
    }

    [Fact]
    public async Task SRS_ACA_07_every_series_mask_lies_inside_the_delivery_period()
    {
        await _offerings.AddFullPeriodAsync();
        // on the 7 weeks of M1 and sessions of 55 minutes, 1 weekly hour is 5 sessions and 3 hours are 15: both leave a rest that spreads
        using var response = await AcademicTestData.SendAsync(
            Sf1,
            HttpMethod.Post,
            "/api/v1/programs",
            new ProgramCreate(_academic.F1, _academic.NextUpperCode(), "Program modular", "bachelor", "ro", "full_time", "modular", await NewGridAsync(55), 3));
        var program = await AcademicTestData.ReadAsync<ProgramDto>(response);
        await _offerings.NewTreeAsync(program.Id);
        foreach (var hours in new[] { 1, 2, 3 })
        {
            await _offerings.NewCourseAsync(program.Id, "IN" + hours, OfferingTestData.Hours(lecture: hours, seminar: hours));
        }

        await OfferingTestData.GenerateAsync(Sf1, OfferingTestData.Request(_offerings.Semester, [program.Id], 1));

        await using var s = await Session.BeginAsync(_academic.Data.Database, DatabaseRoles.Migrator);
        var masks = await s.RowsAsync(
            "SELECT m.fixed_week_mask FROM meeting_series m JOIN component_section s ON s.id = m.section_id JOIN offering_component c ON c.id = s.component_id " +
            "JOIN course_offering o ON o.id = c.offering_id JOIN course k ON k.id = o.course_id WHERE k.owner_program_id = $1 AND m.fixed_week_mask IS NOT NULL",
            program.Id);
        masks.Should().NotBeEmpty();
        masks.Select(r => WeekMask.FromInt64((long)r[0]!)).Should().OnlyContain(m => m.IsSubsetOf(WeekMask.Range(1, 7)));
    }

    // The service reads the delivery period in the caller's transaction: a period written there and not committed is the one used.
    private async Task<(IServiceScope Services, IUnitOfWorkScope Scope)> BeginScopeAsync()
    {
        var services = _academic.Data.Factory.Services.CreateScope();
        var scope = await services.ServiceProvider.GetRequiredService<IUnitOfWork>().BeginAsync(TestRlsContextProvider.ForFaculties(_academic.Data.Actor, _academic.F1), ct: Ct);
        return (services, scope);
    }

    private async Task<(Guid Offering, Guid Component, Guid Section)> WriteOfferingOnNewPeriodAsync(IUnitOfWorkScope scope, int weeks, short sessions)
    {
        await using var calendar = scope.CreateDbContext<CalendarDbContext>();
        var period = new DeliveryPeriod(_offerings.Semester, "UNCOM", "Not committed", WeekMask.Range(1, weeks));
        calendar.DeliveryPeriods.Add(period);
        await calendar.SaveChangesAsync(Ct);

        await using var db = scope.CreateDbContext<AcademicDbContext>();

        // a course that is not offered in the semester yet
        var freeCourse = await db.Courses.AsNoTracking().FirstAsync(c => !db.Offerings.Any(o => o.CourseId == c.Id && o.SemesterId == _offerings.Semester), Ct);
        var offering = new CourseOffering(freeCourse.Id, _offerings.Semester, _academic.F1, period.Id);
        db.Offerings.Add(offering);
        var component = new OfferingComponent(offering.Id, "lecture", sessions, 80, "year", ["lecture_room"]);
        db.Components.Add(component);
        var section = new ComponentSection(component.Id, _academic.F1, "A", 30);
        db.Sections.Add(section);
        await db.SaveChangesAsync(Ct);
        return (offering.Id, component.Id, section.Id);
    }

    [Fact]
    public async Task SRS_ACA_07_a_period_written_in_the_scope_and_not_committed_is_the_one_the_derivation_uses()
    {
        var (_, programCourse) = await SeedFreeCourseAsync();
        var (services, scope) = await BeginScopeAsync();
        using (services)
        {
            await using (scope)
            {
                var (_, component, section) = await WriteOfferingOnNewPeriodAsync(scope, weeks: 4, sessions: 4);

                var result = await services.ServiceProvider.GetRequiredService<ISeriesDerivationService>().DeriveForComponentAsync(scope, component, Ct);

                result.IsSuccess.Should().BeTrue(because: result.IsSuccess ? string.Empty : result.Failure.Detail);
                result.Value.Should().Equal(new SeriesChange(section, 1, SeriesChangeKind.Added));
                await using var db = scope.CreateDbContext<AcademicDbContext>();
                (await db.Series.AsNoTracking().SingleAsync(s => s.SectionId == section, Ct)).WeekPattern.Should().Be("weekly");
            }
        }

        // the scope was not committed: neither the period nor the series exist outside it
        await using var check = await Session.BeginAsync(_academic.Data.Database, DatabaseRoles.Migrator);
        (await check.ScalarAsync<long>("SELECT count(*) FROM delivery_period WHERE code = 'UNCOM'")).Should().Be(0);
        programCourse.Should().NotBeNull();
    }

    private async Task<(Guid Program, CourseDto Course)> SeedFreeCourseAsync()
    {
        var (program, _) = await _academic.CreateProgramAsync();
        var course = await _offerings.NewCourseAsync(program.Id, "FREE1", OfferingTestData.Hours(lecture: 2));
        return (program.Id, course);
    }

    [Fact]
    public async Task SRS_ACA_07_deriving_again_keeps_the_series_and_a_change_adds_updates_or_removes_by_ordinal()
    {
        var (_, _) = await SeedFreeCourseAsync();
        var (services, scope) = await BeginScopeAsync();
        using (services)
        {
            await using (scope)
            {
                var (_, component, section) = await WriteOfferingOnNewPeriodAsync(scope, weeks: 4, sessions: 4);
                var derivation = services.ServiceProvider.GetRequiredService<ISeriesDerivationService>();
                await derivation.DeriveForComponentAsync(scope, component, Ct);

                var again = await derivation.DeriveForComponentAsync(scope, component, Ct);
                again.Value.Should().Equal(new SeriesChange(section, 1, SeriesChangeKind.Kept));

                // 8 sessions on 4 weeks are two weekly series: ordinal 1 stays, ordinal 2 is new
                await SetComponentAsync(scope, component, c => c.TotalSessions = 8);
                (await derivation.DeriveForComponentAsync(scope, component, Ct)).Value
                    .Should().Equal(new SeriesChange(section, 1, SeriesChangeKind.Kept), new SeriesChange(section, 2, SeriesChangeKind.Added));

                // another session length changes the series in place
                await SetComponentAsync(scope, component, c => c.SessionMinutes = 100);
                await using (var db = scope.CreateDbContext<AcademicDbContext>())
                {
                    var before = await db.Series.AsNoTracking().Where(s => s.SectionId == section).Select(s => s.Id).ToListAsync(Ct);
                    (await derivation.DeriveForComponentAsync(scope, component, Ct)).Value
                        .Should().Equal(new SeriesChange(section, 1, SeriesChangeKind.Updated), new SeriesChange(section, 2, SeriesChangeKind.Updated));
                    (await db.Series.AsNoTracking().Where(s => s.SectionId == section).Select(s => s.Id).ToListAsync(Ct)).Should().BeEquivalentTo(before, because: "the series keep their identity");
                }

                // back to 4 sessions: ordinal 2 goes
                await SetComponentAsync(scope, component, c => c.TotalSessions = 4);
                (await derivation.DeriveForComponentAsync(scope, component, Ct)).Value
                    .Should().Equal(new SeriesChange(section, 1, SeriesChangeKind.Kept), new SeriesChange(section, 2, SeriesChangeKind.Removed));
                await using var final = scope.CreateDbContext<AcademicDbContext>();
                (await final.Series.AsNoTracking().Where(s => s.SectionId == section).Select(s => (int)s.Ordinal).ToListAsync(Ct)).Should().Equal(1);
            }
        }
    }

    private static async Task SetComponentAsync(IUnitOfWorkScope scope, Guid component, Action<OfferingComponent> change)
    {
        await using var db = scope.CreateDbContext<AcademicDbContext>();
        var row = await db.Components.FirstAsync(c => c.Id == component, Ct);
        change(row);
        await db.SaveChangesAsync(Ct);
    }

    [Fact]
    public async Task SRS_ACA_07_a_refused_derivation_is_422_with_the_derivation_code_and_writes_nothing()
    {
        var (_, _) = await SeedFreeCourseAsync();
        var (services, scope) = await BeginScopeAsync();
        using (services)
        {
            await using (scope)
            {
                var (_, component, section) = await WriteOfferingOnNewPeriodAsync(scope, weeks: 4, sessions: 4);
                var derivation = services.ServiceProvider.GetRequiredService<ISeriesDerivationService>();
                await derivation.DeriveForComponentAsync(scope, component, Ct);

                // 3 sessions on 4 weeks with the odd parity fixed: the odd weeks are 2, not 3
                await SetComponentAsync(scope, component, c =>
                {
                    c.TotalSessions = 3;
                    c.Parity = "odd";
                });
                var refused = await derivation.DeriveForComponentAsync(scope, component, Ct);

                refused.IsSuccess.Should().BeFalse();
                refused.Failure.Status.Should().Be((int)HttpStatusCode.UnprocessableEntity);
                refused.Failure.Code.Should().Be("validation.failed");
                refused.Failure.Detail.Should().StartWith("derivation.parity_count_mismatch");
                await using var db = scope.CreateDbContext<AcademicDbContext>();
                (await db.Series.AsNoTracking().CountAsync(s => s.SectionId == section, Ct)).Should().Be(1, because: "the series written before the refusal is untouched");

                // a custom policy with a mask outside the period and an unknown component are refused too
                await SetComponentAsync(scope, component, c =>
                {
                    c.Parity = "free";
                    c.RecurrencePolicy = "custom";
                    c.CustomWeekMask = WeekMask.FromWeeks([1, 9]);
                });
                (await derivation.DeriveForComponentAsync(scope, component, Ct)).Failure.Detail.Should().StartWith("derivation.custom_mask_outside_period");
                (await derivation.DeriveForComponentAsync(scope, Guid.CreateVersion7(), Ct)).Failure.Status.Should().Be((int)HttpStatusCode.NotFound);
            }
        }
    }

    [Fact]
    public async Task SRS_ACA_07_a_custom_policy_stores_its_weeks_as_the_series_mask()
    {
        var (_, _) = await SeedFreeCourseAsync();
        var (services, scope) = await BeginScopeAsync();
        using (services)
        {
            await using (scope)
            {
                var (_, component, section) = await WriteOfferingOnNewPeriodAsync(scope, weeks: 6, sessions: 3);
                await SetComponentAsync(scope, component, c =>
                {
                    c.RecurrencePolicy = "custom";
                    c.CustomWeekMask = WeekMask.FromWeeks([1, 3, 6]);
                });

                var result = await services.ServiceProvider.GetRequiredService<ISeriesDerivationService>().DeriveForComponentAsync(scope, component, Ct);

                result.IsSuccess.Should().BeTrue(because: result.IsSuccess ? string.Empty : result.Failure.Detail);
                await using var db = scope.CreateDbContext<AcademicDbContext>();
                var series = await db.Series.AsNoTracking().SingleAsync(s => s.SectionId == section, Ct);
                series.WeekPattern.Should().Be("custom");
                series.FixedWeekMask!.Value.Weeks().Should().Equal(1, 3, 6);
                series.Parity.Should().Be("free");
            }
        }
    }
}
