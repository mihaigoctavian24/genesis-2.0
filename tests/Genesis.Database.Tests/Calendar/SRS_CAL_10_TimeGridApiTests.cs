using System.Globalization;
using System.Net;
using Genesis.Api.Infrastructure.Caching;
using Genesis.Contracts.Calendar;
using Genesis.Database.Tests.Calendar.Infrastructure;
using Genesis.Database.Tests.Infrastructure;
using Genesis.Scheduling.Time;

namespace Genesis.Database.Tests.Calendar;

/// <summary>
/// SRS-CAL-10 through the API: the seeded grids read back as Q-11 states, a grid definition is validated by the scheduling
/// domain type, names are unique, a change needs the row's entity tag, and there is no delete (D-16).
/// </summary>
public sealed class SRS_CAL_10_TimeGridApiTests(PostgresFixture fixture) : IAsyncLifetime
{
    private static readonly Guid Licence = Guid.Parse("019b3c00-0000-7000-8000-000000000201");
    private static readonly Guid Master = Guid.Parse("019b3c00-0000-7000-8000-000000000202");
    private static readonly Guid ReducedAttendance = Guid.Parse("019b3c00-0000-7000-8000-000000000203");

    private CalendarTestData _data = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _data = await CalendarTestData.CreateAsync(fixture, nameof(SRS_CAL_10_TimeGridApiTests));

    public async ValueTask DisposeAsync() => await _data.DisposeAsync();

    [Fact]
    public async Task SRS_CAL_10_a_user_without_roles_reads_the_three_seeded_grids_as_Q_11_states_them()
    {
        var grids = (await _data.AsUserWithoutRoles().GetFromJsonAsync<TimeGridDto[]>("/api/v1/time-grids", Ct))!;

        grids.Select(g => g.Id).Should().BeEquivalentTo([Licence, Master, ReducedAttendance]);
        var licence = grids.Single(g => g.Id == Licence);
        licence.TickMinutes.Should().Be(10);
        licence.DayWindow.Keys.Should().Equal("1", "2", "3", "4", "5");
        licence.DayWindow.Values.Should().OnlyContain(w => w.Start == "08:30" && w.End == "19:20");
        licence.StartTimes.Should().Equal("08:30", "10:00", "11:30", "13:30", "15:00", "16:30", "18:00");

        var master = grids.Single(g => g.Id == Master);
        master.DayWindow.Keys.Should().Equal("1", "2", "3", "4", "5");
        master.DayWindow.Values.Should().OnlyContain(w => w.Start == "16:30" && w.End == "20:50");
        master.StartTimes.Should().Equal("16:30", "18:00", "19:30");

        var reduced = grids.Single(g => g.Id == ReducedAttendance);
        reduced.DayWindow.Keys.Should().Equal("6", "7");
        reduced.DayWindow.Values.Should().OnlyContain(w => w.Start == "09:00" && w.End == "17:50");
        reduced.StartTimes.Should().Equal("09:00", "10:30", "12:00", "13:30", "15:00", "16:30");
    }

    [Fact]
    public async Task SRS_CAL_10_every_seeded_grid_is_valid_for_the_domain_and_holds_80_minute_sessions_at_each_declared_start()
    {
        var grids = (await _data.AsSg().GetFromJsonAsync<TimeGridDto[]>("/api/v1/time-grids", Ct))!;

        foreach (var dto in grids.Where(g => g.Id == Licence || g.Id == Master || g.Id == ReducedAttendance))
        {
            var grid = ToDomain(dto);
            foreach (var (day, _) in dto.DayWindow)
            {
                foreach (var start in dto.StartTimes)
                {
                    grid.CanStart(int.Parse(day, CultureInfo.InvariantCulture), TimeOnly.ParseExact(start, "HH:mm", CultureInfo.InvariantCulture), 80)
                        .Should().BeTrue(because: $"{dto.Name} day {day} {start}");
                }
            }
        }
    }

    [Fact]
    public async Task SRS_CAL_10_the_licence_grid_accepts_08_30_but_not_09_00()
    {
        var grids = (await _data.AsSg().GetFromJsonAsync<TimeGridDto[]>("/api/v1/time-grids", Ct))!;
        var licence = ToDomain(grids.Single(g => g.Id == Licence));

        licence.CanStart(1, new TimeOnly(8, 30), 80).Should().BeTrue();
        licence.CanStart(1, new TimeOnly(9, 0), 80).Should().BeFalse();
        licence.CanStart(6, new TimeOnly(8, 30), 80).Should().BeFalse(because: "the licence grid declares no weekend day");
    }

    [Fact]
    public async Task SRS_CAL_10_an_anonymous_caller_is_401()
    {
        using var response = await _data.Anonymous().GetAsync("/api/v1/time-grids", Ct);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task SRS_CAL_10_a_valid_grid_is_created_with_its_location_tag_and_the_stored_shape_of_the_seeded_rows()
    {
        var response = await PostAsync(New("Licență test"));

        response.StatusCode.Should().Be(HttpStatusCode.Created, because: await response.Content.ReadAsStringAsync(Ct));
        var created = (await response.Content.ReadFromJsonAsync<TimeGridDto>(Ct))!;
        response.Headers.Location!.ToString().Should().EndWith($"/api/v1/time-grids/{created.Id}");
        response.Headers.ETag.Should().NotBeNull();
        created.DayWindow["2"].Should().Be(new DayWindowDto("08:30", "19:20"));
        created.StartTimes.Should().Equal("08:30", "10:00");

        (await CalendarApiCalls.TimeGridETagAsync(_data.AsSg(), created.Id, Ct)).Should().Be(response.Headers.ETag!.Tag);

        await using var s = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator);
        (await s.ScalarAsync<string>("SELECT jsonb_typeof(day_window -> '1') FROM time_grid WHERE id = $1", created.Id)).Should().Be("array");
        (await s.ScalarAsync<string>("SELECT start_times ->> 1 FROM time_grid WHERE id = $1", created.Id)).Should().Be("10:00");
    }

    [Fact]
    public async Task SRS_CAL_10_the_session_length_defaults_to_80_and_the_seeded_grids_read_80()
    {
        var created = (await (await PostAsync(New("Grila fara durata"))).Content.ReadFromJsonAsync<TimeGridDto>(Ct))!;

        created.SessionMinutes.Should().Be(80);
        (await _data.AsSg().GetFromJsonAsync<TimeGridDto[]>("/api/v1/time-grids", Ct))!.Should().OnlyContain(g => g.SessionMinutes == 80);
    }

    [Fact]
    public async Task SRS_CAL_10_a_session_length_is_stored_and_a_patch_changes_it_with_the_row_tag()
    {
        var response = await PostAsync(New("Grila 240") with { SessionMinutes = 240 });
        var created = (await response.Content.ReadFromJsonAsync<TimeGridDto>(Ct))!;
        created.SessionMinutes.Should().Be(240);

        var patched = await CalendarApiCalls.PatchTimeGridAsync(_data.AsSg(), created.Id, new TimeGridPatch(SessionMinutes: 100), response.Headers.ETag!.Tag, Ct);

        patched.StatusCode.Should().Be(HttpStatusCode.OK, because: await patched.Content.ReadAsStringAsync(Ct));
        (await patched.Content.ReadFromJsonAsync<TimeGridDto>(Ct))!.SessionMinutes.Should().Be(100);
    }

    [Theory]
    [InlineData(82)]
    [InlineData(0)]
    [InlineData(-80)]
    [InlineData(725)]
    [InlineData(800)]
    public async Task SRS_CAL_10_a_session_length_that_is_not_a_multiple_of_5_or_is_out_of_range_is_422(int minutes)
    {
        var problem = await CalendarApiCalls.ExpectProblemAsync(
            await PostAsync(New("Grila durata " + minutes.ToString(CultureInfo.InvariantCulture)) with { SessionMinutes = minutes }),
            HttpStatusCode.UnprocessableEntity,
            "validation.failed",
            Ct);

        problem.Errors!.Should().ContainKey("sessionMinutes");
    }

    [Fact]
    public async Task SRS_CAL_10_a_session_longer_than_the_widest_day_window_is_422_also_after_a_window_patch()
    {
        // the windows of New() are 08:30-19:20, 650 minutes
        await CalendarApiCalls.ExpectProblemAsync(
            await PostAsync(New("Grila prea lunga") with { SessionMinutes = 700 }),
            HttpStatusCode.UnprocessableEntity,
            "validation.failed",
            Ct);

        var response = await PostAsync(New("Grila lunga") with { SessionMinutes = 600 });
        var created = (await response.Content.ReadFromJsonAsync<TimeGridDto>(Ct))!;
        var shrink = await CalendarApiCalls.PatchTimeGridAsync(
            _data.AsSg(),
            created.Id,
            new TimeGridPatch(DayWindow: new Dictionary<string, DayWindowDto> { ["1"] = new("08:30", "12:30") }, StartTimes: ["08:30"]),
            response.Headers.ETag!.Tag,
            Ct);

        await CalendarApiCalls.ExpectProblemAsync(shrink, HttpStatusCode.UnprocessableEntity, "validation.failed", Ct);
    }

    [Fact]
    public async Task SRS_CAL_10_a_grid_name_already_taken_is_409()
    {
        (await PostAsync(New("Grila X"))).StatusCode.Should().Be(HttpStatusCode.Created);

        var again = await PostAsync(New("Grila X"));

        await CalendarApiCalls.ExpectProblemAsync(again, HttpStatusCode.Conflict, "calendar.time_grid.name_taken", Ct);
    }

    [Fact]
    public async Task SRS_CAL_10_a_start_outside_the_tick_is_422_naming_the_start()
    {
        var body = New("Grila tick") with { StartTimes = ["08:30", "09:05"] };

        var problem = await CalendarApiCalls.ExpectProblemAsync(await PostAsync(body), HttpStatusCode.UnprocessableEntity, "validation.failed", Ct);

        problem.Errors!.Keys.Should().Equal("startTimes[1]");
    }

    [Fact]
    public async Task SRS_CAL_10_a_day_key_outside_1_to_7_is_422()
    {
        var body = New("Grila zi") with { DayWindow = new Dictionary<string, DayWindowDto> { ["8"] = new("08:30", "19:20") } };

        var problem = await CalendarApiCalls.ExpectProblemAsync(await PostAsync(body), HttpStatusCode.UnprocessableEntity, "validation.failed", Ct);

        problem.Errors!.Keys.Should().Contain("dayWindow[8]");
    }

    [Theory]
    [InlineData("tick", "tickMinutes")]
    [InlineData("time", "dayWindow[1].end")]
    [InlineData("order", "dayWindow[1]")]
    [InlineData("duplicate", "startTimes[1]")]
    [InlineData("name", "name")]
    [InlineData("nokeys", "dayWindow")]
    [InlineData("text", "dayWindow[monday]")]
    [InlineData("padded", "dayWindow[01]")]
    [InlineData("starttime", "startTimes[1]")]
    public async Task SRS_CAL_10_invalid_definitions_are_422_with_the_offending_field(string kind, string expectedKey)
    {
        var body = kind switch
        {
            "tick" => New("T1") with { TickMinutes = 7 },
            "time" => New("T2") with { DayWindow = Days(("1", "08:30", "25:00")) },
            "order" => New("T3") with { DayWindow = Days(("1", "19:20", "08:30")) },
            "duplicate" => New("T4") with { StartTimes = ["08:30", "08:30"] },
            "name" => New("   "),
            "nokeys" => New("T6") with { DayWindow = new Dictionary<string, DayWindowDto>() },
            "text" => New("T7") with { DayWindow = Days(("monday", "08:30", "19:20")) },
            "padded" => New("T8") with { DayWindow = Days(("01", "08:30", "19:20")) },
            _ => New("T9") with { StartTimes = ["08:30", "8:30"] },
        };

        var problem = await CalendarApiCalls.ExpectProblemAsync(await PostAsync(body), HttpStatusCode.UnprocessableEntity, "validation.failed", Ct);

        problem.Errors!.Keys.Should().Contain(expectedKey);
    }

    [Fact]
    public async Task SRS_CAL_10_more_than_288_start_times_or_more_than_7_days_are_422()
    {
        var starts = Enumerable.Range(0, 289).Select(i => $"{i / 12:00}:{(i % 12) * 5:00}").ToList();
        var tooManyStarts = New("Mult") with { TickMinutes = 5, DayWindow = Days(("1", "00:00", "23:59")), StartTimes = starts };
        var days = Enumerable.Range(1, 8).ToDictionary(d => d.ToString(CultureInfo.InvariantCulture), _ => new DayWindowDto("08:30", "19:20"));
        var tooManyDays = New("Zile") with { DayWindow = days };

        (await CalendarApiCalls.ExpectProblemAsync(await PostAsync(tooManyStarts), HttpStatusCode.UnprocessableEntity, "validation.failed", Ct))
            .Errors!.Keys.Should().Contain("startTimes");
        (await CalendarApiCalls.ExpectProblemAsync(await PostAsync(tooManyDays), HttpStatusCode.UnprocessableEntity, "validation.failed", Ct))
            .Errors!.Keys.Should().Contain("dayWindow");
    }

    [Fact]
    public async Task SRS_CAL_10_a_body_with_an_unknown_member_is_400()
    {
        using var response = await _data.AsSg().PostAsJsonAsync("/api/v1/time-grids", new { name = "Z", tickMinutes = 10, dayWindow = new { }, startTimes = Array.Empty<string>(), extra = 1 }, Ct);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task SRS_CAL_10_a_user_without_roles_is_403_on_post_and_patch()
    {
        var plain = _data.AsUserWithoutRoles();

        using var post = await plain.PostAsJsonAsync("/api/v1/time-grids", New("Fara rol"), Ct);
        var patch = await CalendarApiCalls.PatchTimeGridAsync(plain, Licence, new { name = "x" }, "\"1\"", Ct);

        post.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        patch.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task SRS_CAL_10_a_patch_with_the_current_tag_changes_the_start_times_and_is_audited()
    {
        var tag = await CalendarApiCalls.TimeGridETagAsync(_data.AsSg(), Licence, Ct);

        var response = await CalendarApiCalls.PatchTimeGridAsync(_data.AsSg(), Licence, new TimeGridPatch(null, null, null, ["08:30", "10:00", "11:30"]), tag, Ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync(Ct));
        var changed = (await response.Content.ReadFromJsonAsync<TimeGridDto>(Ct))!;
        changed.StartTimes.Should().Equal("08:30", "10:00", "11:30");
        changed.DayWindow.Keys.Should().Equal("1", "2", "3", "4", "5");
        response.Headers.ETag!.Tag.Should().NotBe(tag);
        (await CalendarApiCalls.TimeGridETagAsync(_data.AsSg(), Licence, Ct)).Should().Be(response.Headers.ETag.Tag);

        await using var s = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator);
        (await s.ScalarAsync<long>(
            "SELECT count(*) FROM audit_event WHERE entity = 'time_grid' AND entity_id = $1 AND action = 'update' AND actor_id = $2 AND semester_id IS NULL",
            Licence, _data.Actor)).Should().Be(1);
    }

    [Fact]
    public async Task SRS_CAL_10_a_stale_tag_is_412_with_the_current_tag_and_a_missing_one_is_428()
    {
        var tag = await CalendarApiCalls.TimeGridETagAsync(_data.AsSg(), Master, Ct);
        (await CalendarApiCalls.PatchTimeGridAsync(_data.AsSg(), Master, new { name = "Master seral nou" }, tag, Ct)).StatusCode.Should().Be(HttpStatusCode.OK);

        var stale = await CalendarApiCalls.PatchTimeGridAsync(_data.AsSg(), Master, new { name = "Altul" }, tag, Ct);
        var missing = await CalendarApiCalls.PatchTimeGridAsync(_data.AsSg(), Master, new { name = "Altul" }, null, Ct);

        await CalendarApiCalls.ExpectProblemAsync(stale, HttpStatusCode.PreconditionFailed, "concurrency.precondition_failed", Ct);
        stale.Headers.ETag!.Tag.Should().Be(await CalendarApiCalls.TimeGridETagAsync(_data.AsSg(), Master, Ct));
        await CalendarApiCalls.ExpectProblemAsync(missing, HttpStatusCode.PreconditionRequired, "concurrency.precondition_required", Ct);
    }

    [Fact]
    public async Task SRS_CAL_10_a_row_changed_between_the_load_and_the_save_is_412_with_the_current_tag()
    {
        var tag = await CalendarApiCalls.TimeGridETagAsync(_data.AsSg(), ReducedAttendance, Ct);

        // Another writer holds an uncommitted change of the row: the PATCH loads the old version, passes If-Match, then
        // its UPDATE waits for the row and finds a new version once the writer commits.
        await using var other = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator);
        await other.ExecAsync("UPDATE time_grid SET name = 'Schimbat de altcineva' WHERE id = $1", ReducedAttendance);
        var holder = await other.ScalarAsync<int>("SELECT pg_backend_pid()");
        var patch = CalendarApiCalls.PatchTimeGridAsync(_data.AsSg(), ReducedAttendance, new { name = "Frecvență redusă nou" }, tag, Ct);

        await using (var observer = await _data.Database.OpenAsync(DatabaseRoles.Migrator))
        {
            for (var attempt = 0; ; attempt++)
            {
                attempt.Should().BeLessThan(200, "the PATCH waits for the other writer's row lock");
                await using var command = new Npgsql.NpgsqlCommand("SELECT EXISTS (SELECT 1 FROM pg_stat_activity WHERE $1 = ANY (pg_blocking_pids(pid)))", observer);
                command.Parameters.Add(new Npgsql.NpgsqlParameter { Value = holder });
                if (await command.ExecuteScalarAsync(Ct) is true)
                {
                    break;
                }

                await Task.Delay(25, Ct);
            }
        }

        await other.CommitAsync();
        using var response = await patch;

        // The other writer is not this API instance, so its commit never reached this instance's cache.
        await _data.Factory.InvalidateReferenceDataAsync(ReferenceTags.TimeGrids);

        await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.PreconditionFailed, "concurrency.precondition_failed", Ct);
        response.Headers.ETag!.Tag.Should().Be(await CalendarApiCalls.TimeGridETagAsync(_data.AsSg(), ReducedAttendance, Ct));
        (await _data.AsSg().GetFromJsonAsync<TimeGridDto>($"/api/v1/time-grids/{ReducedAttendance}", Ct))!.Name.Should().Be("Schimbat de altcineva");
    }

    [Fact]
    public async Task SRS_CAL_10_a_patch_is_validated_as_a_whole_so_narrowing_a_window_under_a_declared_start_is_422()
    {
        var tag = await CalendarApiCalls.TimeGridETagAsync(_data.AsSg(), Licence, Ct);
        var narrowed = new { dayWindow = Days(("1", "08:30", "12:00"), ("2", "08:30", "12:00")) };

        var response = await CalendarApiCalls.PatchTimeGridAsync(_data.AsSg(), Licence, narrowed, tag, Ct);

        var problem = await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.UnprocessableEntity, "validation.failed", Ct);
        problem.Errors!.Keys.Should().Contain("startTimes[3]");
        (await CalendarApiCalls.TimeGridETagAsync(_data.AsSg(), Licence, Ct)).Should().Be(tag, because: "a refused patch changes nothing");
    }

    [Fact]
    public async Task SRS_CAL_10_a_patch_to_a_name_taken_by_another_grid_is_409_and_an_unknown_grid_is_404()
    {
        var tag = await CalendarApiCalls.TimeGridETagAsync(_data.AsSg(), Licence, Ct);
        var taken = (await _data.AsSg().GetFromJsonAsync<TimeGridDto>($"/api/v1/time-grids/{Master}", Ct))!.Name;

        var conflict = await CalendarApiCalls.PatchTimeGridAsync(_data.AsSg(), Licence, new { name = taken }, tag, Ct);
        var unknown = await CalendarApiCalls.PatchTimeGridAsync(_data.AsSg(), Guid.NewGuid(), new { name = "x" }, tag, Ct);

        await CalendarApiCalls.ExpectProblemAsync(conflict, HttpStatusCode.Conflict, "calendar.time_grid.name_taken", Ct);
        unknown.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task SRS_CAL_10_restating_the_same_grid_writes_nothing_and_leaves_the_tag()
    {
        var tag = await CalendarApiCalls.TimeGridETagAsync(_data.AsSg(), ReducedAttendance, Ct);

        var response = await CalendarApiCalls.PatchTimeGridAsync(
            _data.AsSg(),
            ReducedAttendance,
            new { tickMinutes = 10, dayWindow = Days(("6", "09:00", "17:50"), ("7", "09:00", "17:50")) },
            tag,
            Ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Headers.ETag!.Tag.Should().Be(tag);
    }

    [Fact]
    public async Task SRS_CAL_10_there_is_no_delete_route()
    {
        using var response = await _data.AsSg().DeleteAsync($"/api/v1/time-grids/{Licence}", Ct);

        response.StatusCode.Should().Be(HttpStatusCode.MethodNotAllowed);
    }

    private static TimeGridCreate New(string name) =>
        new(name, 10, Days(("1", "08:30", "19:20"), ("2", "08:30", "19:20")), ["08:30", "10:00"]);

    private static Dictionary<string, DayWindowDto> Days(params (string Day, string Start, string End)[] days) =>
        days.ToDictionary(d => d.Day, d => new DayWindowDto(d.Start, d.End));

    private Task<HttpResponseMessage> PostAsync(TimeGridCreate body) => _data.AsSg().PostAsJsonAsync("/api/v1/time-grids", body, Ct);

    private static Genesis.Scheduling.Time.TimeGrid ToDomain(TimeGridDto dto)
    {
        var windows = dto.DayWindow.ToDictionary(
            pair => int.Parse(pair.Key, CultureInfo.InvariantCulture),
            pair => new DayWindow(TimeOnly.ParseExact(pair.Value.Start, "HH:mm", CultureInfo.InvariantCulture), TimeOnly.ParseExact(pair.Value.End, "HH:mm", CultureInfo.InvariantCulture)));
        var starts = dto.StartTimes.Select(s => TimeOnly.ParseExact(s, "HH:mm", CultureInfo.InvariantCulture)).ToList();
        var result = Genesis.Scheduling.Time.TimeGrid.Create(dto.TickMinutes, windows, starts);
        result.Errors.Should().BeEmpty();
        return result.Grid!;
    }
}
