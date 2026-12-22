using System.Net;
using Genesis.Contracts.Exchange;
using Genesis.Contracts.Spaces;
using Genesis.Database.Tests.Calendar.Infrastructure;
using Genesis.Database.Tests.Infrastructure;
using Genesis.Database.Tests.Spaces;

namespace Genesis.Database.Tests.Exchange;

/// <summary>
/// SRS-EXC-01, SRS-EXC-02, SRS-DAT-06 and SRS-DAT-07 for the rooms kind: the preview classifies every row against the registry and
/// writes nothing, the commit applies the valid rows in one transaction and stops when the data changed, and importing the same
/// file again changes nothing, not even an audit event.
/// </summary>
public sealed class SRS_EXC_02_RoomImportTests(PostgresFixture fixture) : IAsyncLifetime
{
    private SpacesTestData _data = null!;
    private BuildingDto _building = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _data = await SpacesTestData.CreateAsync(fixture, nameof(SRS_EXC_02_RoomImportTests));
        _building = await _data.CreateBuildingAsync("BX");
    }

    public async ValueTask DisposeAsync() => await _data.DisposeAsync();

    private static string Line(string building, string number, int capacity = 30, string type = "seminar", string features = "", string name = "") =>
        $"{building};{number};{name};1;{capacity};{type};{features};;";

    [Fact]
    public async Task SRS_EXC_02_an_upload_answers_202_with_the_location_and_the_job_in_its_final_state()
    {
        using var response = await ImportTestCalls.UploadRoomsAsync(_data.AsSg(), [Line("BX", "101"), Line("BX", "102", features: "projector=true")]);

        var job = await ImportTestCalls.JobAsync(response);
        response.Headers.Location!.ToString().Should().Be($"/api/v1/imports/{job.Id}");
        job.Kind.Should().Be("rooms");
        job.Status.Should().Be("validated");
        (job.Rows, job.Valid, job.Errors, job.Warnings, job.Unchanged).Should().Be((2, 2, 0, 0, 0));
        job.Report!.Mapping.Created.Should().HaveCount(2);
        job.Report.Changes.Should().OnlyContain(c => c.Class == "created");
        job.Report.Fingerprint.Should().NotBeNullOrEmpty();

        (await ImportTestCalls.GetAsync(_data.AsSg(), job.Id)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task SRS_DAT_07_a_preview_writes_nothing_to_the_registry_or_the_audit_trail()
    {
        await _data.CreateRoomAsync(_building.Id, "100");
        var rooms = await ImportTestCalls.FingerprintAsync(_data, "room");
        var buildings = await ImportTestCalls.FingerprintAsync(_data, "building");
        var audit = await ImportTestCalls.CountAsync(_data, "audit_event");

        var job = await ImportTestCalls.UploadedAsync(
            _data.AsSg(), [Line("BX", "100", capacity: 80), Line("BX", "103"), Line("NEW", "1")], fields: ("createMissingBuildings", "true"));

        job.Report!.Mapping.Updated.Should().HaveCount(1);
        job.Report.Mapping.Created.Should().HaveCount(2);
        (await ImportTestCalls.FingerprintAsync(_data, "room")).Should().Be(rooms);
        (await ImportTestCalls.FingerprintAsync(_data, "building")).Should().Be(buildings);
        (await ImportTestCalls.CountAsync(_data, "audit_event")).Should().Be(audit);
    }

    [Fact]
    public async Task SRS_EXC_02_the_preview_shows_the_old_and_the_new_value_of_every_changed_column()
    {
        await _data.CreateRoomAsync(_building.Id, "100", capacity: 30, features: """{"projector":true}""");

        var job = await ImportTestCalls.UploadedAsync(_data.AsSg(), [Line("BX", "100", capacity: 45, features: "projector=true,pcs=12", name: "Sala mare")]);

        var change = job.Report!.Changes.Single();
        change.Class.Should().Be("updated");
        change.Key.Should().Be("BX/100");
        change.Row.Should().Be(2);
        change.Columns.Should().BeEquivalentTo(
        [
            new ImportColumnChangeDto("name", null, "Sala mare"),
            new ImportColumnChangeDto("capacity", "30", "45"),
            new ImportColumnChangeDto("features", "projector=true", "pcs=12,projector=true"),
        ]);
    }

    [Fact]
    public async Task SRS_EXC_02_the_commit_creates_and_changes_rooms_and_reports_the_mapping()
    {
        var (existing, _) = await _data.CreateRoomAsync(_building.Id, "100", capacity: 30);
        var job = await ImportTestCalls.UploadedAsync(_data.AsSg(), [Line("BX", "100", capacity: 45), Line("BX", "200", type: "lab", features: "pcs=20")]);

        using var response = await ImportTestCalls.CommitAsync(_data.AsSg(), job.Id);

        var committed = await ImportTestCalls.JobAsync(response);
        committed.Status.Should().Be("committed");
        committed.Report!.Mapping.Updated.Single().EntityId.Should().Be(existing.Id);
        var created = committed.Report.Mapping.Created.Single().EntityId!.Value;
        (await _data.ReadRoomAsync(existing.Id)).Room.Capacity.Should().Be(45);
        var room = (await _data.ReadRoomAsync(created)).Room;
        (room.Number, room.RoomType, room.Capacity).Should().Be(("200", "lab", 30));
        room.Features.GetProperty("pcs").GetInt32().Should().Be(20);
        (await ImportTestCalls.GetAsync(_data.AsSg(), job.Id)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task SRS_DAT_07_importing_the_same_file_again_gives_only_unchanged_rows_and_zero_writes()
    {
        var lines = new[] { Line("BX", "100"), Line("BX", "101", type: "lab", features: "pcs=12,projector=true", name: "Laborator") };
        var first = await ImportTestCalls.UploadedAsync(_data.AsSg(), lines);
        (await ImportTestCalls.JobAsync(await ImportTestCalls.CommitAsync(_data.AsSg(), first.Id))).Status.Should().Be("committed");

        var rooms = await ImportTestCalls.FingerprintAsync(_data, "room");
        var audit = await ImportTestCalls.CountAsync(_data, "audit_event");
        var again = await ImportTestCalls.UploadedAsync(_data.AsSg(), lines);

        (again.Rows, again.Unchanged, again.Valid).Should().Be((2, 2, 2));
        again.Report!.Changes.Should().BeEmpty();
        (await ImportTestCalls.JobAsync(await ImportTestCalls.CommitAsync(_data.AsSg(), again.Id))).Status.Should().Be("committed");
        (await ImportTestCalls.FingerprintAsync(_data, "room")).Should().Be(rooms, because: "no row was written, so no xmin moved");
        (await ImportTestCalls.CountAsync(_data, "audit_event")).Should().Be(audit);
    }

    [Fact]
    public async Task SRS_DAT_06_an_unknown_feature_is_a_row_error_with_the_code_of_the_api_and_a_suggestion()
    {
        await _data.CreateRoomAsync(_building.Id, "100");
        var job = await ImportTestCalls.UploadedAsync(_data.AsSg(), [Line("BX", "100", features: "projektor=true"), Line("BX", "101")]);

        job.Status.Should().Be("invalid");
        var issue = job.Report!.Issues.Single(i => i.Severity == "error");
        (issue.Row, issue.Column, issue.Code).Should().Be((2, "features", "spaces.room.unknown_feature"));
        issue.Suggestion.Should().Contain("projector");
        (job.Valid, job.Errors).Should().Be((1, 1));
    }

    [Fact]
    public async Task SRS_DAT_06_the_same_invalid_room_gets_the_same_code_through_the_api_and_the_import()
    {
        var api = await _data.AsSg().PostAsJsonAsync("/api/v1/rooms", new RoomCreate(_building.Id, "A", "seminar", 1), Ct);
        var apiProblem = await CalendarApiCalls.ExpectProblemAsync(api, HttpStatusCode.UnprocessableEntity, "validation.failed", Ct);

        var job = await ImportTestCalls.UploadedAsync(_data.AsSg(), ["BX;A;;1;;seminar;;;"]);

        var issue = job.Report!.Issues.Single();
        issue.Code.Should().Be(apiProblem.Code);
        issue.Column.Should().Be("capacity");
        apiProblem.Errors!.Keys.Should().Contain("capacity");
    }

    [Fact]
    public async Task SRS_EXC_02_a_decimal_comma_in_a_whole_number_column_is_an_error_naming_the_value()
    {
        var job = await ImportTestCalls.UploadedAsync(_data.AsSg(), ["BX;1;;1;2,5;seminar;;;"]);

        var issue = job.Report!.Issues.Single();
        (issue.Row, issue.Column, issue.Code, issue.Value).Should().Be((2, "capacity", "exchange.import.not_an_integer", "2,5"));
    }

    [Fact]
    public async Task SRS_EXC_02_a_second_row_with_the_same_building_and_number_is_an_error()
    {
        var job = await ImportTestCalls.UploadedAsync(_data.AsSg(), [Line("BX", "100"), Line("bx", "100", capacity: 50), Line("BX", "101")]);

        var issue = job.Report!.Issues.Single();
        (issue.Row, issue.Code).Should().Be((3, "exchange.import.duplicate_in_file"));
        (job.Valid, job.Errors).Should().Be((2, 1));
    }

    [Fact]
    public async Task SRS_EXC_02_a_room_in_an_unknown_building_is_an_error_unless_the_buildings_are_created()
    {
        var refused = await ImportTestCalls.UploadedAsync(_data.AsSg(), [Line("NOPE", "1")]);
        var issue = refused.Report!.Issues.Single();
        (issue.Column, issue.Code, issue.Severity).Should().Be(("building_code", "exchange.import.reference_not_found", "error"));
        refused.Status.Should().Be("invalid");

        var allowed = await ImportTestCalls.UploadedAsync(_data.AsSg(), [Line("NOPE", "1"), Line("NOPE", "2")], fields: ("createMissingBuildings", "true"));
        allowed.Status.Should().Be("validated");
        allowed.Report!.Issues.Should().ContainSingle(i => i.Severity == "warning" && i.Code == "exchange.import.building_created" && i.Row == 2);
        allowed.Warnings.Should().Be(1);
    }

    [Fact]
    public async Task SRS_EXC_02_warnings_need_to_be_accepted_and_then_the_building_is_created()
    {
        var job = await ImportTestCalls.UploadedAsync(_data.AsSg(), [Line("NOPE", "1")], fields: ("createMissingBuildings", "true"));

        await CalendarApiCalls.ExpectProblemAsync(
            await ImportTestCalls.CommitAsync(_data.AsSg(), job.Id), HttpStatusCode.UnprocessableEntity, "exchange.import.warnings_not_accepted", Ct);
        (await ImportTestCalls.CountAsync(_data, "room")).Should().Be(0);

        var committed = await ImportTestCalls.JobAsync(await ImportTestCalls.CommitAsync(_data.AsSg(), job.Id, new ImportCommitRequest(AcceptWarnings: true)));

        committed.Status.Should().Be("committed");
        committed.AcceptedWarnings.Should().BeTrue();
        (await ImportTestCalls.CountAsync(_data, "room")).Should().Be(1);
        await using var s = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator);
        (await s.ScalarAsync<string>("SELECT name FROM building WHERE code = 'NOPE'")).Should().Be("NOPE");
    }

    [Fact]
    public async Task SRS_EXC_02_the_commit_may_confirm_the_missing_buildings_and_is_not_stale_for_it()
    {
        var job = await ImportTestCalls.UploadedAsync(_data.AsSg(), [Line("BX", "100"), Line("NOPE", "1"), Line("NOPE", "2")]);
        job.Status.Should().Be("invalid");
        (job.Valid, job.Errors).Should().Be((1, 2));

        var committed = await ImportTestCalls.JobAsync(
            await ImportTestCalls.CommitAsync(_data.AsSg(), job.Id, new ImportCommitRequest(AcceptWarnings: true, CreateMissingBuildings: true)));

        committed.Status.Should().Be("committed");
        (committed.Valid, committed.Errors).Should().Be((3, 0));
        (await ImportTestCalls.CountAsync(_data, "room")).Should().Be(3);
    }

    [Fact]
    public async Task SRS_EXC_02_a_commit_from_an_invalid_job_skips_the_rows_with_errors_and_reports_them()
    {
        var job = await ImportTestCalls.UploadedAsync(_data.AsSg(), [Line("BX", "100"), Line("NOPE", "1"), Line("BX", "101")]);

        var committed = await ImportTestCalls.JobAsync(await ImportTestCalls.CommitAsync(_data.AsSg(), job.Id));

        committed.Status.Should().Be("committed");
        committed.Report!.Mapping.Skipped.Should().ContainSingle(r => r.Row == 3 && r.EntityId == null);
        committed.Report.Mapping.Created.Select(r => r.Row).Should().Equal(2, 4);
        (await ImportTestCalls.CountAsync(_data, "room")).Should().Be(2);
    }

    [Fact]
    public async Task SRS_EXC_02_a_job_without_a_valid_row_cannot_be_committed()
    {
        var job = await ImportTestCalls.UploadedAsync(_data.AsSg(), [Line("NOPE", "1")]);

        await CalendarApiCalls.ExpectProblemAsync(
            await ImportTestCalls.CommitAsync(_data.AsSg(), job.Id), HttpStatusCode.UnprocessableEntity, "exchange.import.invalid", Ct);
    }

    [Fact]
    public async Task SRS_EXC_02_a_commit_after_the_data_changed_is_409_and_writes_nothing()
    {
        var job = await ImportTestCalls.UploadedAsync(_data.AsSg(), [Line("BX", "100"), Line("BX", "101")]);
        await _data.CreateRoomAsync(_building.Id, "101", capacity: 99);
        var rooms = await ImportTestCalls.FingerprintAsync(_data, "room");

        await CalendarApiCalls.ExpectProblemAsync(
            await ImportTestCalls.CommitAsync(_data.AsSg(), job.Id), HttpStatusCode.Conflict, "exchange.import.stale", Ct);

        (await ImportTestCalls.FingerprintAsync(_data, "room")).Should().Be(rooms);
        var state = await ImportTestCalls.JobAsync(await ImportTestCalls.GetAsync(_data.AsSg(), job.Id), HttpStatusCode.OK);
        state.Status.Should().Be("failed");
        state.Report!.Failure!.Code.Should().Be("exchange.import.stale");
    }

    [Fact]
    public async Task SRS_EXC_02_a_job_is_committed_once()
    {
        var job = await ImportTestCalls.UploadedAsync(_data.AsSg(), [Line("BX", "100")]);
        (await ImportTestCalls.JobAsync(await ImportTestCalls.CommitAsync(_data.AsSg(), job.Id))).Status.Should().Be("committed");

        await CalendarApiCalls.ExpectProblemAsync(
            await ImportTestCalls.CommitAsync(_data.AsSg(), job.Id), HttpStatusCode.Conflict, "exchange.job.invalid_state", Ct);
    }

    [Fact]
    public async Task SRS_EXC_02_only_the_user_who_uploaded_the_file_sees_or_commits_the_job()
    {
        var job = await ImportTestCalls.UploadedAsync(_data.AsSg(), [Line("BX", "100")]);
        var other = ImportTestCalls.ClientOf(_data, await CalendarTestData.SeedActorAsync(_data.Database), "general_secretariat");

        await CalendarApiCalls.ExpectProblemAsync(await ImportTestCalls.GetAsync(other, job.Id), HttpStatusCode.NotFound, "resource.not_found", Ct);
        await CalendarApiCalls.ExpectProblemAsync(await ImportTestCalls.CommitAsync(other, job.Id), HttpStatusCode.NotFound, "resource.not_found", Ct);
        await CalendarApiCalls.ExpectProblemAsync(await ImportTestCalls.GetAsync(_data.AsSg(), Guid.NewGuid()), HttpStatusCode.NotFound, "resource.not_found", Ct);
        (await ImportTestCalls.GetAsync(_data.AsSg(), job.Id)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task SRS_EXC_02_an_expired_job_is_410_for_its_initiator()
    {
        var job = await ImportTestCalls.UploadedAsync(_data.AsSg(), [Line("BX", "100")]);
        _data.Factory.Clock.Advance(TimeSpan.FromDays(8));

        await CalendarApiCalls.ExpectProblemAsync(await ImportTestCalls.GetAsync(_data.AsSg(), job.Id), HttpStatusCode.Gone, "exchange.job.expired", Ct);
        await CalendarApiCalls.ExpectProblemAsync(await ImportTestCalls.CommitAsync(_data.AsSg(), job.Id), HttpStatusCode.Gone, "exchange.job.expired", Ct);
    }

    [Fact]
    public async Task SRS_EXC_02_the_rights_follow_the_kind_and_the_role()
    {
        var csv = ImportTestCalls.Utf8(ImportTestCalls.RoomsCsv([Line("BX", "100")]));

        (await ImportTestCalls.UploadAsync(_data.AsSf(), "rooms", "rooms.csv", csv)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ImportTestCalls.UploadAsync(_data.AsTeacher(), "rooms", "rooms.csv", csv)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ImportTestCalls.UploadAsync(_data.Anonymous(), "rooms", "rooms.csv", csv)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await ImportTestCalls.UploadAsync(_data.Client("general_secretariat", "aal1"), "rooms", "rooms.csv", csv)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ImportTestCalls.UploadAsync(_data.AsAdmin(), "rooms", "rooms.csv", csv)).StatusCode.Should().Be(HttpStatusCode.Accepted);
        (await ImportTestCalls.UploadAsync(_data.AsSg(), "teachers", "teachers.csv", csv)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        await CalendarApiCalls.ExpectProblemAsync(
            await ImportTestCalls.UploadAsync(_data.AsSg(), "users", "users.csv", csv), HttpStatusCode.UnprocessableEntity, "exchange.import.kind_unavailable", Ct);
        await CalendarApiCalls.ExpectProblemAsync(
            await ImportTestCalls.UploadAsync(_data.AsSg(), "sandwiches", "x.csv", csv), HttpStatusCode.NotFound, "resource.not_found", Ct);
    }
}
