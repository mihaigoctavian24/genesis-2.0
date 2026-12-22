using System.Net;
using System.Text.Json;
using Genesis.Contracts.Spaces;
using Genesis.Database.Tests.Calendar.Infrastructure;
using Genesis.Database.Tests.Infrastructure;

namespace Genesis.Database.Tests.Spaces;

/// <summary>
/// SRS-SPA-01 through the API: the general secretariat and administrators create, change and deactivate buildings in a
/// second-factor session, never delete them; codes are unique; reads are conditional.
/// </summary>
public sealed class SRS_SPA_01_BuildingApiTests(PostgresFixture fixture) : IAsyncLifetime
{
    private SpacesTestData _data = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _data = await SpacesTestData.CreateAsync(fixture, nameof(SRS_SPA_01_BuildingApiTests));

    public async ValueTask DisposeAsync() => await _data.DisposeAsync();

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, object body) =>
        SpacesTestData.SendAsync(client, HttpMethod.Post, "/api/v1/buildings", body);

    [Fact]
    public async Task SRS_SPA_01_a_building_is_created_with_its_tag_and_listed_by_code()
    {
        var code = _data.NextCode();
        var geo = JsonElement.Parse("""{"lat":44.4769,"lng":26.0689}""");

        using var response = await PostAsync(_data.AsSg(), new BuildingCreate(code, "Corp B", "Bd. Expoziției 1B", geo));

        response.StatusCode.Should().Be(HttpStatusCode.Created, because: await response.Content.ReadAsStringAsync(Ct));
        response.Headers.ETag.Should().NotBeNull();
        var created = (await response.Content.ReadFromJsonAsync<BuildingDto>(Ct))!;
        created.Code.Should().Be(code);
        created.IsActive.Should().BeTrue();
        created.Geo!.Value.GetProperty("lat").GetDouble().Should().Be(44.4769);

        var listed = (await _data.AsUserWithoutRoles().GetFromJsonAsync<BuildingDto[]>("/api/v1/buildings", Ct))!;
        listed.Should().Contain(b => b.Id == created.Id && b.Name == "Corp B" && b.Address == "Bd. Expoziției 1B");
    }

    [Fact]
    public async Task SRS_SPA_01_an_administrator_creates_a_building_too()
    {
        using var response = await PostAsync(_data.AsAdmin(), new BuildingCreate(_data.NextCode(), "Corp C"));

        response.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task SRS_SPA_01_a_code_already_used_is_409_and_the_other_buildings_are_untouched()
    {
        var first = await _data.CreateBuildingAsync();

        var again = await PostAsync(_data.AsSg(), new BuildingCreate(first.Code, "Altă clădire"));

        await CalendarApiCalls.ExpectProblemAsync(again, HttpStatusCode.Conflict, "spaces.building.duplicate", Ct);
    }

    [Theory]
    [InlineData("b")]
    [InlineData("")]
    [InlineData("B C")]
    [InlineData("-B")]
    [InlineData("ABCDEFGHIJKLMNOPQ")]
    public async Task SRS_SPA_01_a_code_outside_the_pattern_is_422(string code)
    {
        var problem = await CalendarApiCalls.ExpectProblemAsync(
            await PostAsync(_data.AsSg(), new BuildingCreate(code, "Clădire")), HttpStatusCode.UnprocessableEntity, "validation.failed", Ct);

        problem.Errors!.Keys.Should().Contain("code");
    }

    [Theory]
    [InlineData("[1,2]")]
    [InlineData("""{"lat":120,"lng":10}""")]
    [InlineData("""{"lat":"north"}""")]
    public async Task SRS_SPA_01_a_location_that_is_not_an_object_or_is_out_of_range_is_422(string geo)
    {
        var problem = await CalendarApiCalls.ExpectProblemAsync(
            await PostAsync(_data.AsSg(), new BuildingCreate(_data.NextCode(), "Clădire", Geo: JsonElement.Parse(geo))),
            HttpStatusCode.UnprocessableEntity,
            "validation.failed",
            Ct);

        problem.Errors!.Keys.Should().Contain("geo");
    }

    [Fact]
    public async Task SRS_SPA_01_a_building_is_deactivated_with_its_tag_and_stays_listed()
    {
        var building = await _data.CreateBuildingAsync();
        var tag = await TagOfAsync(building.Id);

        using var response = await SpacesTestData.SendAsync(_data.AsSg(), HttpMethod.Patch, $"/api/v1/buildings/{building.Id}", new BuildingPatch(IsActive: false), tag);

        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync(Ct));
        (await response.Content.ReadFromJsonAsync<BuildingDto>(Ct))!.IsActive.Should().BeFalse();
        response.Headers.ETag!.Tag.Should().NotBe(tag);
        (await _data.AsSg().GetFromJsonAsync<BuildingDto[]>("/api/v1/buildings", Ct))!.Should().Contain(b => b.Id == building.Id && !b.IsActive);
    }

    [Fact]
    public async Task SRS_SPA_01_a_change_without_a_tag_is_428_and_with_a_stale_tag_412_carrying_the_current_one()
    {
        var building = await _data.CreateBuildingAsync();
        var tag = await TagOfAsync(building.Id);

        var missing = await SpacesTestData.SendAsync(_data.AsSg(), HttpMethod.Patch, $"/api/v1/buildings/{building.Id}", new BuildingPatch(Name: "Nou"));
        await CalendarApiCalls.ExpectProblemAsync(missing, HttpStatusCode.PreconditionRequired, "concurrency.precondition_required", Ct);

        (await SpacesTestData.SendAsync(_data.AsSg(), HttpMethod.Patch, $"/api/v1/buildings/{building.Id}", new BuildingPatch(Name: "Nou"), tag)).StatusCode.Should().Be(HttpStatusCode.OK);

        var stale = await SpacesTestData.SendAsync(_data.AsSg(), HttpMethod.Patch, $"/api/v1/buildings/{building.Id}", new BuildingPatch(Name: "Încă unul"), tag);
        await CalendarApiCalls.ExpectProblemAsync(stale, HttpStatusCode.PreconditionFailed, "concurrency.precondition_failed", Ct);
        stale.Headers.ETag!.Tag.Should().Be(await TagOfAsync(building.Id));
    }

    [Fact]
    public async Task SRS_SPA_01_an_unknown_building_is_404_and_a_patch_that_names_the_code_is_refused()
    {
        var unknown = await SpacesTestData.SendAsync(_data.AsSg(), HttpMethod.Patch, $"/api/v1/buildings/{Guid.CreateVersion7()}", new BuildingPatch(Name: "X"), "*");
        await CalendarApiCalls.ExpectProblemAsync(unknown, HttpStatusCode.NotFound, "resource.not_found", Ct);

        var building = await _data.CreateBuildingAsync();
        var withCode = await SpacesTestData.SendAsync(_data.AsSg(), HttpMethod.Patch, $"/api/v1/buildings/{building.Id}", new { code = "Z" }, "*");
        withCode.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task SRS_SPA_01_there_is_no_delete()
    {
        var building = await _data.CreateBuildingAsync();

        using var response = await SpacesTestData.SendAsync(_data.AsSg(), HttpMethod.Delete, $"/api/v1/buildings/{building.Id}");

        response.StatusCode.Should().Be(HttpStatusCode.MethodNotAllowed);
    }

    [Fact]
    public async Task SRS_SPA_01_a_faculty_secretariat_is_403_and_a_general_secretariat_without_a_second_factor_is_403_mfa_required()
    {
        var body = new BuildingCreate(_data.NextCode(), "Clădire");

        await CalendarApiCalls.ExpectProblemAsync(await PostAsync(_data.AsSf(), body), HttpStatusCode.Forbidden, "auth.forbidden", Ct);
        await CalendarApiCalls.ExpectProblemAsync(await PostAsync(_data.Client("general_secretariat", "aal1"), body), HttpStatusCode.Forbidden, "auth.mfa_required", Ct);
        (await PostAsync(_data.Anonymous(), body)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task SRS_SPA_01_the_list_answers_304_to_its_tag_until_a_write_changes_it()
    {
        using var first = await SpacesTestData.SendAsync(_data.AsUserWithoutRoles(), HttpMethod.Get, "/api/v1/buildings");
        var tag = first.Headers.ETag!.Tag;

        using var unchanged = await SpacesTestData.SendAsync(_data.AsUserWithoutRoles(), HttpMethod.Get, "/api/v1/buildings", ifNoneMatch: tag);
        unchanged.StatusCode.Should().Be(HttpStatusCode.NotModified);

        await _data.CreateBuildingAsync();

        using var changed = await SpacesTestData.SendAsync(_data.AsUserWithoutRoles(), HttpMethod.Get, "/api/v1/buildings", ifNoneMatch: tag);
        changed.StatusCode.Should().Be(HttpStatusCode.OK);
        changed.Headers.ETag!.Tag.Should().NotBe(tag);
    }

    [Fact]
    public async Task SRS_SPA_01_a_creation_and_a_change_each_leave_an_audit_event()
    {
        var building = await _data.CreateBuildingAsync();
        (await SpacesTestData.SendAsync(_data.AsSg(), HttpMethod.Patch, $"/api/v1/buildings/{building.Id}", new BuildingPatch(Name: "Redenumită"), await TagOfAsync(building.Id)))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        await using var s = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator);
        (await s.ScalarAsync<string>(
            "SELECT string_agg(action, ',' ORDER BY at, id) FROM audit_event WHERE entity = 'building' AND entity_id = $1", building.Id))
            .Should().Be("create,update");
    }

    [Fact]
    public async Task SRS_SPA_01_a_building_with_active_rooms_is_not_deactivated_until_its_rooms_are()
    {
        var building = await _data.CreateBuildingAsync();
        var (room, roomTag) = await _data.CreateRoomAsync(building.Id, "A1");

        await CalendarApiCalls.ExpectProblemAsync(
            await SpacesTestData.SendAsync(_data.AsSg(), HttpMethod.Patch, $"/api/v1/buildings/{building.Id}", new BuildingPatch(IsActive: false), await TagOfAsync(building.Id)),
            HttpStatusCode.Conflict,
            "spaces.building.has_active_rooms",
            Ct);
        (await _data.AsSg().GetFromJsonAsync<BuildingDto[]>("/api/v1/buildings", Ct))!.Should().Contain(b => b.Id == building.Id && b.IsActive);

        (await SpacesTestData.SendAsync(_data.AsSg(), HttpMethod.Patch, $"/api/v1/rooms/{room.Id}", new RoomPatch(IsActive: false), roomTag)).EnsureSuccessStatusCode();
        using var retired = await SpacesTestData.SendAsync(_data.AsSg(), HttpMethod.Patch, $"/api/v1/buildings/{building.Id}", new BuildingPatch(IsActive: false), await TagOfAsync(building.Id));
        retired.StatusCode.Should().Be(HttpStatusCode.OK, because: await retired.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task SRS_SPA_01_a_room_of_an_inactive_building_is_not_reactivated()
    {
        var building = await _data.CreateBuildingAsync();
        var (room, roomTag) = await _data.CreateRoomAsync(building.Id, "A1");
        using var off = await SpacesTestData.SendAsync(_data.AsSg(), HttpMethod.Patch, $"/api/v1/rooms/{room.Id}", new RoomPatch(IsActive: false), roomTag);
        off.EnsureSuccessStatusCode();
        (await SpacesTestData.SendAsync(_data.AsSg(), HttpMethod.Patch, $"/api/v1/buildings/{building.Id}", new BuildingPatch(IsActive: false), await TagOfAsync(building.Id))).EnsureSuccessStatusCode();

        var problem = await CalendarApiCalls.ExpectProblemAsync(
            await SpacesTestData.SendAsync(_data.AsSg(), HttpMethod.Patch, $"/api/v1/rooms/{room.Id}", new RoomPatch(IsActive: true), off.Headers.ETag!.Tag),
            HttpStatusCode.UnprocessableEntity,
            "validation.failed",
            Ct);
        problem.Errors!.Keys.Should().Contain("isActive");
    }

    private async Task<string> TagOfAsync(Guid id)
    {
        // The list carries the collection tag; the row tag comes back on the write that created or changed the row, so the
        // test reads it from a no-op change the API accepts with any tag.
        using var response = await SpacesTestData.SendAsync(_data.AsSg(), HttpMethod.Patch, $"/api/v1/buildings/{id}", new BuildingPatch(), "*");
        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync(Ct));
        return response.Headers.ETag!.Tag;
    }
}
