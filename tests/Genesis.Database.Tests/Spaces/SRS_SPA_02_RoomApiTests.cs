using System.Net;
using System.Text.Json;
using Genesis.Contracts.Spaces;
using Genesis.Database.Tests.Calendar.Infrastructure;
using Genesis.Database.Tests.Infrastructure;

namespace Genesis.Database.Tests.Spaces;

/// <summary>
/// SRS-SPA-02 and SRS-SPA-10 through the API: a physical room has a capacity and a virtual one has none, the number is unique
/// inside the building, a room is changed with its tag and deactivated, never deleted, and reads are conditional and limited to
/// staff and teachers.
/// </summary>
public sealed class SRS_SPA_02_RoomApiTests(PostgresFixture fixture) : IAsyncLifetime
{
    private SpacesTestData _data = null!;
    private BuildingDto _building = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _data = await SpacesTestData.CreateAsync(fixture, nameof(SRS_SPA_02_RoomApiTests));
        _building = await _data.CreateBuildingAsync();
    }

    public async ValueTask DisposeAsync() => await _data.DisposeAsync();

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, object body) =>
        SpacesTestData.SendAsync(client, HttpMethod.Post, "/api/v1/rooms", body);

    private static Task<HttpResponseMessage> PatchAsync(HttpClient client, Guid id, object body, string? tag) =>
        SpacesTestData.SendAsync(client, HttpMethod.Patch, $"/api/v1/rooms/{id}", body, tag);

    [Fact]
    public async Task SRS_SPA_02_a_physical_room_is_created_with_its_location_and_tag_and_read_back()
    {
        var response = await PostAsync(_data.AsSg(), new RoomCreate(_building.Id, "A1", "amphitheatre", 1, 200, "Amfiteatrul 1", JsonElement.Parse("""{"projector":true,"pcs":0}""")));

        response.StatusCode.Should().Be(HttpStatusCode.Created, because: await response.Content.ReadAsStringAsync(Ct));
        var created = (await response.Content.ReadFromJsonAsync<RoomDto>(Ct))!;
        response.Headers.Location!.ToString().Should().EndWith($"/api/v1/rooms/{created.Id}");
        created.BuildingCode.Should().Be(_building.Code);
        created.Capacity.Should().Be(200);
        created.EventsOnly.Should().BeFalse();
        created.PartRoomIds.Should().BeEmpty();

        var (read, tag) = await _data.ReadRoomAsync(created.Id);
        tag.Should().Be(response.Headers.ETag!.Tag);
        read.Features.GetProperty("projector").GetBoolean().Should().BeTrue();
        read.Name.Should().Be("Amfiteatrul 1");
    }

    [Fact]
    public async Task SRS_SPA_02_a_physical_room_without_a_capacity_is_422()
    {
        var problem = await CalendarApiCalls.ExpectProblemAsync(
            await PostAsync(_data.AsSg(), new RoomCreate(_building.Id, "N1", "seminar", 1)), HttpStatusCode.UnprocessableEntity, "validation.failed", Ct);

        problem.Errors!.Keys.Should().Contain("capacity");
    }

    [Fact]
    public async Task SRS_SPA_10_a_virtual_room_with_a_capacity_is_422_and_without_one_is_201()
    {
        var problem = await CalendarApiCalls.ExpectProblemAsync(
            await PostAsync(_data.AsSg(), new RoomCreate(_building.Id, "V1", "virtual", 0, 10)), HttpStatusCode.UnprocessableEntity, "validation.failed", Ct);
        problem.Errors!.Keys.Should().Contain("capacity");

        var (virtualRoom, _) = await _data.CreateRoomAsync(_building.Id, "V2", "virtual");
        virtualRoom.Capacity.Should().BeNull();
    }

    [Fact]
    public async Task SRS_SPA_02_the_number_is_unique_inside_a_building_but_free_in_another()
    {
        await _data.CreateRoomAsync(_building.Id, "100");

        var again = await PostAsync(_data.AsSg(), new RoomCreate(_building.Id, "100", "seminar", 1, 30));
        await CalendarApiCalls.ExpectProblemAsync(again, HttpStatusCode.Conflict, "spaces.room.duplicate", Ct);

        var other = await _data.CreateBuildingAsync();
        var (sameNumber, _) = await _data.CreateRoomAsync(other.Id, "100");
        sameNumber.BuildingId.Should().Be(other.Id);
    }

    [Theory]
    [InlineData("amphitheater")]
    [InlineData("")]
    public async Task SRS_SPA_02_an_unknown_room_type_is_422(string type)
    {
        var problem = await CalendarApiCalls.ExpectProblemAsync(
            await PostAsync(_data.AsSg(), new RoomCreate(_building.Id, "T1", type, 1, 30)), HttpStatusCode.UnprocessableEntity, "validation.failed", Ct);

        problem.Errors!.Keys.Should().Contain("roomType");
    }

    [Fact]
    public async Task SRS_SPA_02_a_priority_room_needs_a_faculty_and_an_unknown_one_is_422()
    {
        var withoutFaculty = await PostAsync(_data.AsSg(), new RoomCreate(_building.Id, "P1", "seminar", 1, 30, BookingPolicy: "priority"));
        var problem = await CalendarApiCalls.ExpectProblemAsync(withoutFaculty, HttpStatusCode.UnprocessableEntity, "validation.failed", Ct);
        problem.Errors!.Keys.Should().Contain("priorityFacultyId");

        var unknownFaculty = await PostAsync(_data.AsSg(), new RoomCreate(_building.Id, "P2", "seminar", 1, 30, PriorityFacultyId: Guid.CreateVersion7(), BookingPolicy: "priority"));
        await CalendarApiCalls.ExpectProblemAsync(unknownFaculty, HttpStatusCode.UnprocessableEntity, "validation.failed", Ct);

        var faculty = await _data.SeedFacultyAsync();
        var ok = await PostAsync(_data.AsSg(), new RoomCreate(_building.Id, "P3", "seminar", 1, 30, PriorityFacultyId: faculty, BookingPolicy: "priority"));
        ok.StatusCode.Should().Be(HttpStatusCode.Created, because: await ok.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task SRS_SPA_02_an_open_room_keeps_no_priority_faculty()
    {
        var faculty = await _data.SeedFacultyAsync();
        using var created = await PostAsync(_data.AsSg(), new RoomCreate(_building.Id, "PO", "seminar", 1, 30, PriorityFacultyId: faculty, BookingPolicy: "priority"));
        created.StatusCode.Should().Be(HttpStatusCode.Created, because: await created.Content.ReadAsStringAsync(Ct));
        var room = (await created.Content.ReadFromJsonAsync<RoomDto>(Ct))!;

        using var opened = await PatchAsync(_data.AsSg(), room.Id, new RoomPatch(BookingPolicy: "open"), created.Headers.ETag!.Tag);

        opened.StatusCode.Should().Be(HttpStatusCode.OK, because: await opened.Content.ReadAsStringAsync(Ct));
        (await opened.Content.ReadFromJsonAsync<RoomDto>(Ct))!.Should().Match<RoomDto>(r => r.BookingPolicy == "open" && r.PriorityFacultyId == null);

        using var openWithFaculty = await PostAsync(_data.AsSg(), new RoomCreate(_building.Id, "PO2", "seminar", 1, 30, PriorityFacultyId: faculty));
        openWithFaculty.StatusCode.Should().Be(HttpStatusCode.Created);
        (await openWithFaculty.Content.ReadFromJsonAsync<RoomDto>(Ct))!.PriorityFacultyId.Should().BeNull();
    }

    [Fact]
    public async Task SRS_SPA_02_a_room_in_an_unknown_or_inactive_building_is_422()
    {
        await CalendarApiCalls.ExpectProblemAsync(
            await PostAsync(_data.AsSg(), new RoomCreate(Guid.CreateVersion7(), "U1", "seminar", 1, 30)), HttpStatusCode.UnprocessableEntity, "validation.failed", Ct);

        var inactive = await _data.CreateBuildingAsync();
        (await SpacesTestData.SendAsync(_data.AsSg(), HttpMethod.Patch, $"/api/v1/buildings/{inactive.Id}", new BuildingPatch(IsActive: false), "*")).EnsureSuccessStatusCode();

        await CalendarApiCalls.ExpectProblemAsync(
            await PostAsync(_data.AsSg(), new RoomCreate(inactive.Id, "U2", "seminar", 1, 30)), HttpStatusCode.UnprocessableEntity, "validation.failed", Ct);
    }

    [Fact]
    public async Task SRS_SPA_02_a_read_answers_304_to_its_tag_and_a_change_gives_a_new_tag()
    {
        var (room, tag) = await _data.CreateRoomAsync(_building.Id, "R1");

        using var unchanged = await SpacesTestData.SendAsync(_data.AsTeacher(), HttpMethod.Get, $"/api/v1/rooms/{room.Id}", ifNoneMatch: tag);
        unchanged.StatusCode.Should().Be(HttpStatusCode.NotModified);

        using var patched = await PatchAsync(_data.AsSg(), room.Id, new RoomPatch(Name: "Sala R1"), tag);
        patched.StatusCode.Should().Be(HttpStatusCode.OK, because: await patched.Content.ReadAsStringAsync(Ct));
        var newTag = patched.Headers.ETag!.Tag;
        newTag.Should().NotBe(tag);

        using var changed = await SpacesTestData.SendAsync(_data.AsTeacher(), HttpMethod.Get, $"/api/v1/rooms/{room.Id}", ifNoneMatch: tag);
        changed.StatusCode.Should().Be(HttpStatusCode.OK);
        changed.Headers.ETag!.Tag.Should().Be(newTag);
        (await changed.Content.ReadFromJsonAsync<RoomDto>(Ct))!.Name.Should().Be("Sala R1");
    }

    [Fact]
    public async Task SRS_SPA_02_a_change_needs_the_tag_and_a_stale_one_is_412_with_the_current_tag()
    {
        var (room, tag) = await _data.CreateRoomAsync(_building.Id, "R2");

        await CalendarApiCalls.ExpectProblemAsync(
            await PatchAsync(_data.AsSg(), room.Id, new RoomPatch(Floor: 2), null), HttpStatusCode.PreconditionRequired, "concurrency.precondition_required", Ct);
        (await PatchAsync(_data.AsSg(), room.Id, new RoomPatch(Floor: 2), tag)).EnsureSuccessStatusCode();

        var stale = await PatchAsync(_data.AsSg(), room.Id, new RoomPatch(Floor: 3), tag);
        await CalendarApiCalls.ExpectProblemAsync(stale, HttpStatusCode.PreconditionFailed, "concurrency.precondition_failed", Ct);
        stale.Headers.ETag!.Tag.Should().Be((await _data.ReadRoomAsync(room.Id)).ETag);
    }

    [Fact]
    public async Task SRS_SPA_02_the_changes_of_a_room_are_applied_and_events_only_is_kept()
    {
        var (room, tag) = await _data.CreateRoomAsync(_building.Id, "R3");

        var patched = await PatchAsync(_data.AsSg(), room.Id, new RoomPatch(Number: "R3b", Capacity: 45, EventsOnly: true, IsActive: false), tag);

        patched.StatusCode.Should().Be(HttpStatusCode.OK, because: await patched.Content.ReadAsStringAsync(Ct));
        var changed = (await patched.Content.ReadFromJsonAsync<RoomDto>(Ct))!;
        (changed.Number, changed.Capacity, changed.EventsOnly, changed.IsActive).Should().Be(("R3b", 45, true, false));
    }

    [Fact]
    public async Task SRS_SPA_10_a_room_becomes_virtual_without_its_capacity_and_a_virtual_one_needs_a_capacity_to_become_physical()
    {
        var (room, tag) = await _data.CreateRoomAsync(_building.Id, "R4");

        var toVirtual = await PatchAsync(_data.AsSg(), room.Id, new RoomPatch(RoomType: "virtual"), tag);
        toVirtual.StatusCode.Should().Be(HttpStatusCode.OK, because: await toVirtual.Content.ReadAsStringAsync(Ct));
        (await toVirtual.Content.ReadFromJsonAsync<RoomDto>(Ct))!.Capacity.Should().BeNull();

        var withCapacity = await PatchAsync(_data.AsSg(), room.Id, new RoomPatch(Capacity: 20), toVirtual.Headers.ETag!.Tag);
        await CalendarApiCalls.ExpectProblemAsync(withCapacity, HttpStatusCode.UnprocessableEntity, "validation.failed", Ct);

        var needsCapacity = await PatchAsync(_data.AsSg(), room.Id, new RoomPatch(RoomType: "seminar"), toVirtual.Headers.ETag!.Tag);
        await CalendarApiCalls.ExpectProblemAsync(needsCapacity, HttpStatusCode.UnprocessableEntity, "validation.failed", Ct);

        var back = await PatchAsync(_data.AsSg(), room.Id, new RoomPatch(RoomType: "seminar", Capacity: 20), toVirtual.Headers.ETag!.Tag);
        back.StatusCode.Should().Be(HttpStatusCode.OK, because: await back.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task SRS_SPA_02_an_unknown_room_is_404_and_there_is_no_delete()
    {
        await CalendarApiCalls.ExpectProblemAsync(
            await SpacesTestData.SendAsync(_data.AsSg(), HttpMethod.Get, $"/api/v1/rooms/{Guid.CreateVersion7()}"), HttpStatusCode.NotFound, "resource.not_found", Ct);
        await CalendarApiCalls.ExpectProblemAsync(
            await PatchAsync(_data.AsSg(), Guid.CreateVersion7(), new RoomPatch(Floor: 1), "*"), HttpStatusCode.NotFound, "resource.not_found", Ct);

        var (room, _) = await _data.CreateRoomAsync(_building.Id, "R5");
        (await SpacesTestData.SendAsync(_data.AsSg(), HttpMethod.Delete, $"/api/v1/rooms/{room.Id}")).StatusCode.Should().Be(HttpStatusCode.MethodNotAllowed);
    }

    [Fact]
    public async Task SRS_SPA_02_staff_and_teachers_read_a_room_and_a_student_does_not()
    {
        var (room, _) = await _data.CreateRoomAsync(_building.Id, "R6");

        foreach (var client in new[] { _data.AsSg(), _data.AsAdmin(), _data.AsSf(), _data.Client("dean_office"), _data.AsTeacher() })
        {
            (await SpacesTestData.SendAsync(client, HttpMethod.Get, $"/api/v1/rooms/{room.Id}")).StatusCode.Should().Be(HttpStatusCode.OK);
        }

        await CalendarApiCalls.ExpectProblemAsync(
            await SpacesTestData.SendAsync(_data.AsStudent(), HttpMethod.Get, $"/api/v1/rooms/{room.Id}"), HttpStatusCode.Forbidden, "auth.forbidden", Ct);
    }

    [Fact]
    public async Task SRS_SPA_02_only_the_general_secretariat_and_administrators_write_and_with_a_second_factor()
    {
        var body = new RoomCreate(_building.Id, "W1", "seminar", 1, 30);

        await CalendarApiCalls.ExpectProblemAsync(await PostAsync(_data.AsSf(), body), HttpStatusCode.Forbidden, "auth.forbidden", Ct);
        await CalendarApiCalls.ExpectProblemAsync(await PostAsync(_data.AsTeacher(), body), HttpStatusCode.Forbidden, "auth.forbidden", Ct);
        await CalendarApiCalls.ExpectProblemAsync(await PostAsync(_data.Client("admin", "aal1"), body), HttpStatusCode.Forbidden, "auth.mfa_required", Ct);
        (await PostAsync(_data.AsAdmin(), body)).StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task SRS_SPA_02_a_creation_and_a_change_each_leave_an_audit_event()
    {
        var (room, tag) = await _data.CreateRoomAsync(_building.Id, "A9");
        (await PatchAsync(_data.AsSg(), room.Id, new RoomPatch(Name: "Auditată"), tag)).EnsureSuccessStatusCode();

        await using var s = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator);
        (await s.ScalarAsync<string>("SELECT string_agg(action, ',' ORDER BY at, id) FROM audit_event WHERE entity = 'room' AND entity_id = $1", room.Id))
            .Should().Be("create,update");
    }
}
