using System.Net;
using Genesis.Contracts.Calendar;
using Genesis.Database.Tests.Calendar.Infrastructure;
using Genesis.Database.Tests.Infrastructure;

namespace Genesis.Database.Tests.Calendar;

/// <summary>
/// SRS-CAL-04: the default periods and the extra periods an SG defines by clicking weeks; FULL is locked, a period used by an
/// offering cannot be deleted or lose weeks, and periods are structural once a timetable is published (D-21, D-26).
/// </summary>
public sealed class SRS_CAL_04_DeliveryPeriodTests(PostgresFixture fixture) : IAsyncLifetime
{
    private CalendarTestData _data = null!;
    private SemesterDto _semester = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _data = await CalendarTestData.CreateAsync(fixture, nameof(SRS_CAL_04_DeliveryPeriodTests));
        var year = SRS_CAL_02_SemesterCreationTests.Year202627();
        var created = await CalendarApiCalls.CreateYearAsync(_data.AsSg(), "2026-2027", year.StartDate, year.EndDate, year.Semesters, Ct);
        _semester = (await _data.AsSg().GetFromJsonAsync<SemesterDto[]>($"/api/v1/semesters?academicYear={created.Id}", Ct))![0];
    }

    public async ValueTask DisposeAsync() => await _data.DisposeAsync();

    private static DeliveryPeriodInput M1 => new("M1", "Modulul 1", [1, 2, 3, 4, 5, 6, 7]);

    private static DeliveryPeriodInput M2 => new("M2", "Modulul 2", [8, 9, 10, 11, 12, 13, 14]);

    [Fact]
    public async Task SRS_CAL_04_a_fourteen_week_semester_lists_FULL_M1_and_M2_with_masks_and_weeks()
    {
        using var response = await _data.AsSg().GetAsync($"/api/v1/semesters/{_semester.Id}/delivery-periods", Ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Headers.ETag.Should().NotBeNull();
        var periods = (await response.Content.ReadFromJsonAsync<DeliveryPeriodDto[]>(Ct))!;
        periods.Select(p => (p.Code, p.WeekMask, p.FirstWeek, p.LastWeek, p.IsDefault)).Should().Equal(
            ("FULL", 0x3FFFL, 1, 14, true), ("M1", 0x007FL, 1, 7, true), ("M2", 0x3F80L, 8, 14, true));
        periods[0].Weeks.Should().Equal(Enumerable.Range(1, 14));
        periods[2].Weeks.Should().Equal(Enumerable.Range(8, 7));
    }

    [Fact]
    public async Task SRS_CAL_04_weeks_one_to_ten_become_the_mask_0x03FF()
    {
        var response = await PutAsync([M1, M2, new("P10", "Săptămânile 1–10", Enumerable.Range(1, 10).ToList())]);

        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync(Ct));
        response.Headers.ETag.Should().NotBeNull();
        var periods = (await response.Content.ReadFromJsonAsync<DeliveryPeriodDto[]>(Ct))!;
        periods.Select(p => p.Code).Should().Equal("FULL", "M1", "M2", "P10");
        var p10 = periods[3];
        (p10.WeekMask, p10.FirstWeek, p10.LastWeek, p10.IsDefault).Should().Be((1023L, 1, 10, false));
        p10.Label.Should().Be("Săptămânile 1–10");
        (await StoredAsync("P10")).Should().Be((0x03FFL, (short)1, (short)10));
    }

    [Fact]
    public async Task A_non_contiguous_period_stores_its_mask_and_the_first_and_last_week()
    {
        var response = await PutAsync([M1, M2, new("X1", "Alternativ", [9, 1, 3])]);

        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync(Ct));
        (await StoredAsync("X1")).Should().Be((0x105L, (short)1, (short)9));
    }

    [Fact]
    public async Task FULL_in_the_body_is_422()
    {
        var response = await PutAsync([new("FULL", "Tot", [1, 2]), M1, M2]);

        var problem = await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.UnprocessableEntity, "validation.failed", Ct);
        problem.Errors!.Keys.Should().Contain("periods[0].code");
        (await StoredAsync("FULL")).Should().Be((0x3FFFL, (short)1, (short)14));
    }

    [Fact]
    public async Task A_period_without_weeks_is_422()
    {
        var response = await PutAsync([M1, M2, new("EMPTY", "Fără săptămâni", [])]);

        var problem = await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.UnprocessableEntity, "validation.failed", Ct);
        problem.Errors!.Keys.Should().Contain("periods[2].weeks");
    }

    [Fact]
    public async Task Week_15_of_a_fourteen_week_semester_is_422_week_outside_semester()
    {
        var response = await PutAsync([M1, M2, new("LATE", "Prea târziu", [14, 15])]);

        await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.UnprocessableEntity, "calendar.week_outside_semester", Ct);
    }

    [Fact]
    public async Task Week_zero_and_repeated_weeks_are_refused()
    {
        (await PutAsync([M1, M2, new("ZERO", "Zero", [0, 1])])).StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        var repeated = await PutAsync([M1, M2, new("TWICE", "De două ori", [3, 3])]);
        await CalendarApiCalls.ExpectProblemAsync(repeated, HttpStatusCode.UnprocessableEntity, "validation.failed", Ct);
    }

    [Theory]
    [InlineData("m1x")]
    [InlineData("1ABC")]
    [InlineData("ABCDEFGHIJKLMNOPQ")]
    [InlineData("")]
    public async Task An_invalid_code_is_422(string code)
    {
        var response = await PutAsync([M1, M2, new(code, "Cod greșit", [1])]);

        var problem = await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.UnprocessableEntity, "validation.failed", Ct);
        problem.Errors!.Keys.Should().Contain("periods[2].code");
    }

    [Fact]
    public async Task Duplicate_codes_are_422()
    {
        var response = await PutAsync([M1, M2, new("DUP", "Unu", [1]), new("DUP", "Doi", [2])]);

        var problem = await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.UnprocessableEntity, "validation.failed", Ct);
        problem.Errors!.Keys.Should().Contain("periods[3].code");
    }

    [Fact]
    public async Task More_than_thirty_two_periods_are_422()
    {
        var many = Enumerable.Range(0, 33).Select(i => new DeliveryPeriodInput($"P{i}", "Perioadă", [1]));

        var response = await PutAsync(many);

        await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.UnprocessableEntity, "validation.failed", Ct);
    }

    [Fact]
    public async Task Omitting_M2_deletes_it()
    {
        var response = await PutAsync([M1]);

        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync(Ct));
        (await ReadAsync()).Select(p => p.Code).Should().Equal("FULL", "M1");
        (await AuditCountAsync("delivery_period", "delete")).Should().Be(1);
    }

    [Fact]
    public async Task Editing_the_label_of_M1_keeps_it_a_default_period()
    {
        var response = await PutAsync([new("M1", "Primul modul", [1, 2, 3, 4, 5, 6, 7]), M2]);

        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync(Ct));
        var m1 = (await ReadAsync()).Single(p => p.Code == "M1");
        (m1.Label, m1.IsDefault).Should().Be(("Primul modul", true));
        (await AuditCountAsync("delivery_period", "update")).Should().Be(1, because: "only M1 changed");
        (await AuditCountAsync("delivery_period", "create")).Should().Be(6, because: "only the defaults of the two semesters of the year were created, none by the PUT");
    }

    [Fact]
    public async Task Omitting_a_period_used_by_an_offering_is_409_in_use_and_changes_nothing()
    {
        await _data.SeedOfferingAsync(await PeriodIdAsync("M2"));

        var response = await PutAsync([M1]);

        await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.Conflict, "calendar.delivery_period.in_use", Ct);
        (await ReadAsync()).Select(p => p.Code).Should().Equal("FULL", "M1", "M2");
    }

    [Fact]
    public async Task Shrinking_a_period_used_by_an_offering_is_409_in_use_and_enlarging_it_is_200()
    {
        await _data.SeedOfferingAsync(await PeriodIdAsync("M1"));

        var shrink = await PutAsync([new("M1", "Modulul 1", [1, 2, 3, 4, 5, 6]), M2]);
        await CalendarApiCalls.ExpectProblemAsync(shrink, HttpStatusCode.Conflict, "calendar.delivery_period.in_use", Ct);
        (await StoredAsync("M1")).Should().Be((0x7FL, (short)1, (short)7));

        var grow = await PutAsync([new("M1", "Modulul 1", [1, 2, 3, 4, 5, 6, 7, 8]), M2]);
        grow.StatusCode.Should().Be(HttpStatusCode.OK, because: await grow.Content.ReadAsStringAsync(Ct));
        (await StoredAsync("M1")).Should().Be((0xFFL, (short)1, (short)8));
    }

    [Fact]
    public async Task After_a_timetable_is_published_the_periods_are_frozen()
    {
        var etag = await CalendarApiCalls.PeriodsETagAsync(_data.AsSg(), _semester.Id, Ct);
        await _data.PublishTimetableVersionAsync(_semester.Id);

        using var response = await CalendarApiCalls.PutPeriodsAsync(_data.AsSg(), _semester.Id, [M1, M2], etag, Ct);

        await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.Conflict, "calendar.semester.has_published_timetables", Ct);
    }

    [Fact]
    public async Task Without_if_match_the_put_is_428_and_with_a_stale_one_412()
    {
        var stale = await CalendarApiCalls.PeriodsETagAsync(_data.AsSg(), _semester.Id, Ct);
        (await PutAsync([M1])).StatusCode.Should().Be(HttpStatusCode.OK);

        using var missing = await CalendarApiCalls.PutPeriodsAsync(_data.AsSg(), _semester.Id, [M1, M2], null, Ct);
        using var old = await CalendarApiCalls.PutPeriodsAsync(_data.AsSg(), _semester.Id, [M1, M2], stale, Ct);

        await CalendarApiCalls.ExpectProblemAsync(missing, HttpStatusCode.PreconditionRequired, "concurrency.precondition_required", Ct);
        await CalendarApiCalls.ExpectProblemAsync(old, HttpStatusCode.PreconditionFailed, "concurrency.precondition_failed", Ct);
        old.Headers.ETag!.Tag.Should().Be(await CalendarApiCalls.PeriodsETagAsync(_data.AsSg(), _semester.Id, Ct));
    }

    [Fact]
    public async Task A_user_without_roles_can_read_but_not_write_and_an_unknown_semester_is_404()
    {
        using var read = await _data.AsUserWithoutRoles().GetAsync($"/api/v1/semesters/{_semester.Id}/delivery-periods", Ct);
        using var write = await CalendarApiCalls.PutPeriodsAsync(_data.AsUserWithoutRoles(), _semester.Id, [M1, M2], "\"1\"", Ct);
        using var unknown = await _data.AsSg().GetAsync($"/api/v1/semesters/{Guid.NewGuid()}/delivery-periods", Ct);

        read.StatusCode.Should().Be(HttpStatusCode.NotFound, because: "a semester in setup is invisible without a role");
        write.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        unknown.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_mask_in_the_body_is_refused()
    {
        var etag = await CalendarApiCalls.PeriodsETagAsync(_data.AsSg(), _semester.Id, Ct);
        using var request = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/semesters/{_semester.Id}/delivery-periods")
        {
            Content = new StringContent("""[{"code":"X","label":"X","weeks":[1],"weekMask":3}]""", System.Text.Encoding.UTF8, "application/json"),
        };
        request.Headers.TryAddWithoutValidation("If-Match", etag);

        using var response = await _data.AsSg().SendAsync(request, Ct);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task More_than_63_weeks_are_422_with_their_own_message()
    {
        var response = await PutAsync([new DeliveryPeriodInput("LONG", "Prea lung", [.. Enumerable.Range(1, 64)])]);

        var problem = await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.UnprocessableEntity, "validation.failed", Ct);
        problem.Errors!["periods[0].weeks"].Should().ContainSingle().Which.Should().Contain("at most 63");
    }

    [Fact]
    public async Task A_week_sent_as_a_numeric_string_is_400_request_malformed()
    {
        // Strict number handling: integers are JSON numbers only, as the contract types them.
        var etag = await CalendarApiCalls.PeriodsETagAsync(_data.AsSg(), _semester.Id, Ct);
        using var request = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/semesters/{_semester.Id}/delivery-periods")
        {
            Content = new StringContent("""[{"code":"X","label":"X","weeks":["5"]}]""", System.Text.Encoding.UTF8, "application/json"),
        };
        request.Headers.TryAddWithoutValidation("If-Match", etag);

        using var response = await _data.AsSg().SendAsync(request, Ct);

        await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.BadRequest, "request.malformed", Ct);
    }

    private async Task<HttpResponseMessage> PutAsync(IEnumerable<DeliveryPeriodInput> periods)
    {
        var client = _data.AsSg();
        return await CalendarApiCalls.PutPeriodsAsync(client, _semester.Id, periods, await CalendarApiCalls.PeriodsETagAsync(client, _semester.Id, Ct), Ct);
    }

    private async Task<DeliveryPeriodDto[]> ReadAsync() =>
        (await _data.AsSg().GetFromJsonAsync<DeliveryPeriodDto[]>($"/api/v1/semesters/{_semester.Id}/delivery-periods", Ct))!;

    private async Task<Guid> PeriodIdAsync(string code) => (await ReadAsync()).Single(p => p.Code == code).Id;

    private async Task<(long Mask, short First, short Last)> StoredAsync(string code)
    {
        await using var s = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator);
        var rows = await s.RowsAsync("SELECT week_mask, first_week, last_week FROM delivery_period WHERE semester_id = $1 AND code = $2", _semester.Id, code);
        return ((long)rows.Single()[0]!, (short)rows.Single()[1]!, (short)rows.Single()[2]!);
    }

    private async Task<long> AuditCountAsync(string entity, string action)
    {
        await using var s = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator);
        return await s.ScalarAsync<long>("SELECT count(*) FROM audit_event WHERE entity = $1 AND action = $2", entity, action);
    }
}
