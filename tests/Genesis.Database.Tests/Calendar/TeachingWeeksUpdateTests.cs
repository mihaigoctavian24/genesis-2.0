using System.Net;
using Genesis.Contracts.Calendar;
using Genesis.Database.Tests.Calendar.Infrastructure;
using Genesis.Database.Tests.Infrastructure;

namespace Genesis.Database.Tests.Calendar;

/// <summary>
/// <c>PUT /semesters/{id}/weeks</c>: the Mondays are replaced, the periods that were never edited follow the new week count,
/// and the unique Monday per semester is never violated while rows move (D-20, D-21, F-12).
/// </summary>
public sealed class TeachingWeeksUpdateTests(PostgresFixture fixture) : IAsyncLifetime
{
    private CalendarTestData _data = null!;
    private SemesterDto _fourteen = null!;
    private SemesterDto _twelve = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _data = await CalendarTestData.CreateAsync(fixture, nameof(TeachingWeeksUpdateTests));
        var year = SRS_CAL_02_SemesterCreationTests.Year202627();
        var first = await CalendarApiCalls.CreateYearAsync(_data.AsSg(), "2026-2027", year.StartDate, year.EndDate, year.Semesters, Ct);
        _fourteen = (await _data.AsSg().GetFromJsonAsync<SemesterDto[]>($"/api/v1/semesters?academicYear={first.Id}", Ct))![0];

        var second = await CalendarApiCalls.CreateYearAsync(
            _data.AsSg(),
            "2027-2028",
            new DateOnly(2027, 10, 4),
            new DateOnly(2028, 9, 30),
            [new SemesterCreateItem(1, new DateOnly(2027, 10, 4), new DateOnly(2028, 1, 2), [new DateRangeDto(new DateOnly(2027, 11, 1), new DateOnly(2027, 11, 7))])],
            Ct);
        _twelve = (await _data.AsSg().GetFromJsonAsync<SemesterDto[]>($"/api/v1/semesters?academicYear={second.Id}", Ct))![0];
    }

    public async ValueTask DisposeAsync() => await _data.DisposeAsync();

    [Fact]
    public async Task Dropping_the_last_week_shrinks_FULL_and_M2_and_keeps_M1()
    {
        var mondays = await MondaysAsync(_fourteen);

        var response = await PutAsync(_fourteen, mondays.Take(13));

        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync(Ct));
        (await response.Content.ReadFromJsonAsync<TeachingWeekDto[]>(Ct))!.Should().HaveCount(13);
        response.Headers.ETag.Should().NotBeNull();
        (await PeriodsAsync(_fourteen)).Should().Equal(("FULL", 0x1FFFL), ("M1", 0x7FL), ("M2", 0x1F80L));
        (await WeekCountAsync(_fourteen)).Should().Be(13);
    }

    [Fact]
    public async Task Dropping_a_week_that_holds_a_calendar_exception_is_422_naming_it_until_the_exception_is_deleted()
    {
        var mondays = await MondaysAsync(_fourteen);
        var inLastWeek = mondays[^1].AddDays(1);
        using var created = await _data.AsSg().PostAsJsonAsync(
            $"/api/v1/semesters/{_fourteen.Id}/exceptions", new CalendarExceptionCreate(inLastWeek, "no_teaching"), Ct);
        created.StatusCode.Should().Be(HttpStatusCode.Created, because: await created.Content.ReadAsStringAsync(Ct));
        var exception = (await created.Content.ReadFromJsonAsync<CalendarExceptionDto>(Ct))!;

        var refused = await PutAsync(_fourteen, mondays.Take(13));

        var problem = await CalendarApiCalls.ExpectProblemAsync(refused, HttpStatusCode.UnprocessableEntity, "calendar.week_outside_semester", Ct);
        problem.Errors!["exceptions"].Should().ContainSingle().Which.Should().Contain(inLastWeek.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture))
            .And.Contain(exception.Id.ToString());
        (await WeekCountAsync(_fourteen)).Should().Be(14);

        (await _data.AsSg().DeleteAsync($"/api/v1/semesters/{_fourteen.Id}/exceptions/{exception.Id}", Ct)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await PutAsync(_fourteen, mondays.Take(13))).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Seven_weeks_remove_M2_and_a_later_growth_adds_it_back()
    {
        var mondays = await MondaysAsync(_fourteen);

        (await PutAsync(_fourteen, mondays.Take(7))).StatusCode.Should().Be(HttpStatusCode.OK);
        (await PeriodsAsync(_fourteen)).Should().Equal(("FULL", 0x7FL), ("M1", 0x7FL));

        (await PutAsync(_fourteen, mondays)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await PeriodsAsync(_fourteen)).Should().Equal(("FULL", 0x3FFFL), ("M1", 0x7FL), ("M2", 0x3F80L));
    }

    [Fact]
    public async Task Growing_by_a_week_extends_FULL_only()
    {
        var mondays = (await MondaysAsync(_fourteen)).Append(new DateOnly(2027, 1, 25)).ToList();
        await PatchEndAsync(_fourteen, "2027-01-31");

        var response = await PutAsync(_fourteen, mondays);

        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync(Ct));
        (await PeriodsAsync(_fourteen)).Should().Equal(("FULL", 0x7FFFL), ("M1", 0x7FL), ("M2", 0x3F80L));
    }

    [Fact]
    public async Task An_extra_period_that_covers_the_dropped_week_is_422_week_outside_semester()
    {
        await InsertPeriodAsync(_fourteen, "EXTRA", 0x2000L, 14, 14);

        var response = await PutAsync(_fourteen, (await MondaysAsync(_fourteen)).Take(13));

        var problem = await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.UnprocessableEntity, "calendar.week_outside_semester", Ct);
        problem.Errors!.Keys.Should().Contain("periods[EXTRA]");
        (await WeekCountAsync(_fourteen)).Should().Be(14);
    }

    [Fact]
    public async Task An_edited_M2_that_reaches_week_14_is_422_when_the_semester_shrinks_to_13()
    {
        await using (var s = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator))
        {
            await s.ExecAsync("UPDATE delivery_period SET week_mask = $2, first_week = 9 WHERE semester_id = $1 AND code = 'M2'", _fourteen.Id, 0x3F00L);
            await s.CommitAsync();
        }

        var response = await PutAsync(_fourteen, (await MondaysAsync(_fourteen)).Take(13));

        await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.UnprocessableEntity, "calendar.week_outside_semester", Ct);
    }

    [Fact]
    public async Task A_period_used_by_an_offering_cannot_lose_weeks()
    {
        await using (var s = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator))
        {
            var full = await s.ScalarAsync<Guid>("SELECT id FROM delivery_period WHERE semester_id = $1 AND code = 'FULL'", _fourteen.Id);
            await s.CommitAsync();
            await _data.SeedOfferingAsync(full);
        }

        var response = await PutAsync(_fourteen, (await MondaysAsync(_fourteen)).Take(13));

        await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.Conflict, "calendar.delivery_period.in_use", Ct);
        (await WeekCountAsync(_fourteen)).Should().Be(14);
    }

    [Fact]
    public async Task A_period_used_by_an_offering_may_grow()
    {
        await using (var s = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator))
        {
            var full = await s.ScalarAsync<Guid>("SELECT id FROM delivery_period WHERE semester_id = $1 AND code = 'FULL'", _fourteen.Id);
            await s.CommitAsync();
            await _data.SeedOfferingAsync(full);
        }

        await PatchEndAsync(_fourteen, "2027-01-31");
        var response = await PutAsync(_fourteen, (await MondaysAsync(_fourteen)).Append(new DateOnly(2027, 1, 25)));

        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task A_Tuesday_a_repeated_Monday_and_a_week_outside_the_semester_are_422_per_index()
    {
        var mondays = (await MondaysAsync(_fourteen)).ToList();
        mondays[2] = mondays[2].AddDays(1);
        mondays[5] = mondays[4];
        mondays[13] = new DateOnly(2027, 3, 1);

        var response = await PutAsync(_fourteen, mondays);

        var problem = await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.UnprocessableEntity, "validation.failed", Ct);
        problem.Errors!.Keys.Should().Contain(["mondays[2]", "mondays[5]", "mondays[13]"]);
        (await WeekCountAsync(_fourteen)).Should().Be(14);
    }

    [Fact]
    public async Task An_empty_list_is_422()
    {
        var response = await PutAsync(_fourteen, []);

        await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.UnprocessableEntity, "validation.failed", Ct);
    }

    [Fact]
    public async Task Sixty_four_Mondays_are_refused_as_too_many_weeks()
    {
        var mondays = Enumerable.Range(0, 64).Select(i => new DateOnly(2026, 9, 28).AddDays(7 * i));

        var response = await PutAsync(_fourteen, mondays);

        await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.UnprocessableEntity, "calendar.semester.too_many_weeks", Ct);
    }

    [Fact]
    public async Task Without_if_match_the_put_is_428_and_with_a_stale_one_412()
    {
        var mondays = await MondaysAsync(_fourteen);
        var stale = await CalendarApiCalls.WeeksETagAsync(_data.AsSg(), _fourteen.Id, Ct);
        (await PutAsync(_fourteen, mondays.Take(13))).StatusCode.Should().Be(HttpStatusCode.OK);

        using var missing = await CalendarApiCalls.PutWeeksAsync(_data.AsSg(), _fourteen.Id, mondays, null, Ct);
        using var old = await CalendarApiCalls.PutWeeksAsync(_data.AsSg(), _fourteen.Id, mondays, stale, Ct);

        await CalendarApiCalls.ExpectProblemAsync(missing, HttpStatusCode.PreconditionRequired, "concurrency.precondition_required", Ct);
        await CalendarApiCalls.ExpectProblemAsync(old, HttpStatusCode.PreconditionFailed, "concurrency.precondition_failed", Ct);
        old.Headers.ETag!.Tag.Should().Be(await CalendarApiCalls.WeeksETagAsync(_data.AsSg(), _fourteen.Id, Ct));
    }

    [Fact]
    public async Task The_etag_of_the_weeks_changes_with_a_new_replacement()
    {
        var before = await CalendarApiCalls.WeeksETagAsync(_data.AsSg(), _fourteen.Id, Ct);
        var response = await PutAsync(_fourteen, (await MondaysAsync(_fourteen)).Take(13));

        response.Headers.ETag!.Tag.Should().NotBe(before).And.Be(await CalendarApiCalls.WeeksETagAsync(_data.AsSg(), _fourteen.Id, Ct));
    }

    [Fact]
    public async Task A_user_without_roles_is_403()
    {
        using var forbidden = await CalendarApiCalls.PutWeeksAsync(_data.AsUserWithoutRoles(), _fourteen.Id, await MondaysAsync(_fourteen), "\"1\"", Ct);

        forbidden.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task mid_sequence_insert_moves_the_following_weeks_earlier_without_a_unique_violation()
    {
        // The vacation week of 1 November is a gap between weeks 4 and 5; putting it back as week 5 moves weeks 5..12 one number on.
        var old = await MondaysAsync(_twelve);
        old[4].Should().Be(new DateOnly(2027, 11, 8));
        var newList = old.Take(4).Append(new DateOnly(2027, 11, 1)).Concat(old.Skip(4)).ToList();

        var response = await PutAsync(_twelve, newList);

        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync(Ct));
        (await PairsAsync(_twelve)).Should().Equal(newList.Select((monday, index) => (index + 1, monday)));
        (await AuditCountAsync("teaching_week", "update")).Should().Be(8, because: "weeks 5 to 12 changed their Monday");
        (await AuditCountAsync("teaching_week", "create")).Should().Be(14 + 14 + 12 + 1, because: "three semesters were created with their weeks and week 13 is new");
    }

    [Fact]
    public async Task mid_sequence_removal_moves_the_following_weeks_later_without_a_unique_violation()
    {
        var old = await MondaysAsync(_fourteen);
        var newList = old.Take(4).Concat(old.Skip(5)).ToList();

        var response = await PutAsync(_fourteen, newList);

        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync(Ct));
        (await PairsAsync(_fourteen)).Should().Equal(newList.Select((monday, index) => (index + 1, monday)));
        (await AuditCountAsync("teaching_week", "delete")).Should().Be(1, because: "week 14 left");
        (await AuditCountAsync("teaching_week", "update")).Should().Be(9, because: "weeks 5 to 13 took the Monday of the next week");
    }

    [Fact]
    public async Task shift_all_weeks_a_week_later_moves_every_row_onto_the_Monday_of_the_next()
    {
        await PatchEndAsync(_twelve, "2028-01-09");
        var old = await MondaysAsync(_twelve);
        var shifted = old.Select(monday => monday.AddDays(7)).ToList();

        var response = await PutAsync(_twelve, shifted);

        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync(Ct));
        (await PairsAsync(_twelve)).Should().Equal(shifted.Select((monday, index) => (index + 1, monday)));
        (await AuditCountAsync("teaching_week", "update")).Should().Be(12);
    }

    private async Task<List<DateOnly>> MondaysAsync(SemesterDto semester) =>
        [.. (await _data.AsSg().GetFromJsonAsync<TeachingWeekDto[]>($"/api/v1/semesters/{semester.Id}/weeks", Ct))!.Select(w => w.Monday)];

    private async Task<List<(int WeekNo, DateOnly Monday)>> PairsAsync(SemesterDto semester) =>
        [.. (await _data.AsSg().GetFromJsonAsync<TeachingWeekDto[]>($"/api/v1/semesters/{semester.Id}/weeks", Ct))!.Select(w => (w.WeekNo, w.Monday))];

    private async Task<HttpResponseMessage> PutAsync(SemesterDto semester, IEnumerable<DateOnly> mondays)
    {
        var client = _data.AsSg();
        return await CalendarApiCalls.PutWeeksAsync(client, semester.Id, mondays, await CalendarApiCalls.WeeksETagAsync(client, semester.Id, Ct), Ct);
    }

    private async Task PatchEndAsync(SemesterDto semester, string end)
    {
        var client = _data.AsSg();
        using var response = await CalendarApiCalls.PatchSemesterAsync(
            client, semester.Id, new { endDate = end }, await CalendarApiCalls.SemesterETagAsync(client, semester.Id, Ct), Ct);
        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync(Ct));
    }

    private async Task<int> WeekCountAsync(SemesterDto semester)
    {
        await using var s = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator);
        return (int)await s.ScalarAsync<long>("SELECT count(*) FROM teaching_week WHERE semester_id = $1", semester.Id);
    }

    private async Task<List<(string Code, long Mask)>> PeriodsAsync(SemesterDto semester)
    {
        await using var s = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator);
        var rows = await s.RowsAsync("SELECT code, week_mask FROM delivery_period WHERE semester_id = $1 ORDER BY code", semester.Id);
        return [.. rows.Select(row => ((string)row[0]!, (long)row[1]!))];
    }

    private async Task InsertPeriodAsync(SemesterDto semester, string code, long mask, int first, int last)
    {
        await using var s = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator);
        await s.ExecAsync(
            "INSERT INTO delivery_period (id, semester_id, code, label, first_week, last_week, week_mask) VALUES ($1, $2, $3, $3, $4, $5, $6)",
            Guid.CreateVersion7(), semester.Id, code, (short)first, (short)last, mask);
        await s.CommitAsync();
    }

    private async Task<long> AuditCountAsync(string entity, string action)
    {
        await using var s = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator);
        return await s.ScalarAsync<long>("SELECT count(*) FROM audit_event WHERE entity = $1 AND action = $2", entity, action);
    }
}
