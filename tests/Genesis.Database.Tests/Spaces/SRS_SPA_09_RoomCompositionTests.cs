using System.Net;
using Genesis.Contracts.Spaces;
using Genesis.Database.Tests.Calendar.Infrastructure;
using Genesis.Database.Tests.Infrastructure;

namespace Genesis.Database.Tests.Spaces;

/// <summary>
/// SRS-SPA-09 and SRS-SPA-10 through the API: a divisible room is the set of its parts, which are in the same building,
/// active, physical, not divisible themselves and no larger than the whole; each rule has its own refusal.
/// </summary>
public sealed class SRS_SPA_09_RoomCompositionTests(PostgresFixture fixture) : IAsyncLifetime
{
    private SpacesTestData _data = null!;
    private BuildingDto _building = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _data = await SpacesTestData.CreateAsync(fixture, nameof(SRS_SPA_09_RoomCompositionTests));
        _building = await _data.CreateBuildingAsync();
    }

    public async ValueTask DisposeAsync() => await _data.DisposeAsync();

    private static Task<HttpResponseMessage> ComposeAsync(HttpClient client, Guid whole, string? tag, params Guid[] parts) =>
        SpacesTestData.SendAsync(client, HttpMethod.Put, $"/api/v1/rooms/{whole}/composition", new RoomCompositionUpdate(parts), tag);

    private async Task<Guid> ExpectInvalidAsync(Guid whole, params Guid[] parts)
    {
        var (_, tag) = await _data.ReadRoomAsync(whole);
        var problem = await CalendarApiCalls.ExpectProblemAsync(
            await ComposeAsync(_data.AsSg(), whole, tag, parts), HttpStatusCode.UnprocessableEntity, "spaces.room.composition_invalid", Ct);
        problem.Detail.Should().NotBeNullOrEmpty();
        return whole;
    }

    [Fact]
    public async Task SRS_SPA_09_the_parts_of_a_room_are_set_read_back_on_both_sides_and_replaced()
    {
        var (whole, _) = await _data.CreateRoomAsync(_building.Id, "AMF", "amphitheatre", 200);
        var (left, _) = await _data.CreateRoomAsync(_building.Id, "AMF-L", capacity: 100);
        var (right, _) = await _data.CreateRoomAsync(_building.Id, "AMF-R", capacity: 100);
        var (third, _) = await _data.CreateRoomAsync(_building.Id, "AMF-C", capacity: 50);

        var first = await ComposeAsync(_data.AsSg(), whole.Id, (await _data.ReadRoomAsync(whole.Id)).ETag, left.Id, right.Id);
        first.StatusCode.Should().Be(HttpStatusCode.OK, because: await first.Content.ReadAsStringAsync(Ct));
        (await first.Content.ReadFromJsonAsync<RoomDto>(Ct))!.PartRoomIds.Should().BeEquivalentTo([left.Id, right.Id]);
        (await _data.ReadRoomAsync(left.Id)).Room.WholeRoomIds.Should().Equal(whole.Id);

        var replaced = await ComposeAsync(_data.AsSg(), whole.Id, first.Headers.ETag!.Tag, right.Id, third.Id);
        replaced.StatusCode.Should().Be(HttpStatusCode.OK, because: await replaced.Content.ReadAsStringAsync(Ct));
        (await _data.ReadRoomAsync(whole.Id)).Room.PartRoomIds.Should().BeEquivalentTo([right.Id, third.Id]);
        (await _data.ReadRoomAsync(left.Id)).Room.WholeRoomIds.Should().BeEmpty();

        var cleared = await ComposeAsync(_data.AsSg(), whole.Id, replaced.Headers.ETag!.Tag);
        cleared.StatusCode.Should().Be(HttpStatusCode.OK);
        (await _data.ReadRoomAsync(whole.Id)).Room.PartRoomIds.Should().BeEmpty();
    }

    [Fact]
    public async Task SRS_SPA_09_a_change_of_parts_changes_the_tag_of_the_whole_and_of_each_part()
    {
        var (whole, wholeTag) = await _data.CreateRoomAsync(_building.Id, "T1", capacity: 60);
        var (part, partTag) = await _data.CreateRoomAsync(_building.Id, "T1-A", capacity: 30);

        (await ComposeAsync(_data.AsSg(), whole.Id, wholeTag, part.Id)).EnsureSuccessStatusCode();

        (await _data.ReadRoomAsync(whole.Id)).ETag.Should().NotBe(wholeTag);
        (await _data.ReadRoomAsync(part.Id)).ETag.Should().NotBe(partTag);
        using var stale = await SpacesTestData.SendAsync(_data.AsSg(), HttpMethod.Get, $"/api/v1/rooms/{part.Id}", ifNoneMatch: partTag);
        stale.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task SRS_SPA_09_each_rule_has_its_refusal()
    {
        var (whole, _) = await _data.CreateRoomAsync(_building.Id, "R", capacity: 100);
        var (small, _) = await _data.CreateRoomAsync(_building.Id, "R-1", capacity: 40);
        var (big, _) = await _data.CreateRoomAsync(_building.Id, "R-BIG", capacity: 150);
        var (virtualRoom, _) = await _data.CreateRoomAsync(_building.Id, "R-V", "virtual");
        var (inactive, inactiveTag) = await _data.CreateRoomAsync(_building.Id, "R-X", capacity: 20);
        (await SpacesTestData.SendAsync(_data.AsSg(), HttpMethod.Patch, $"/api/v1/rooms/{inactive.Id}", new RoomPatch(IsActive: false), inactiveTag)).EnsureSuccessStatusCode();
        var otherBuilding = await _data.CreateBuildingAsync();
        var (elsewhere, _) = await _data.CreateRoomAsync(otherBuilding.Id, "R-E", capacity: 20);

        await ExpectInvalidAsync(whole.Id, whole.Id);
        await ExpectInvalidAsync(whole.Id, elsewhere.Id);
        await ExpectInvalidAsync(whole.Id, virtualRoom.Id);
        await ExpectInvalidAsync(whole.Id, inactive.Id);
        await ExpectInvalidAsync(whole.Id, big.Id);
        await ExpectInvalidAsync(whole.Id, small.Id, small.Id);
        await ExpectInvalidAsync(whole.Id, Guid.CreateVersion7());
    }

    [Fact]
    public async Task SRS_SPA_09_there_is_one_level_only_a_part_is_not_divided_and_a_whole_is_not_a_part()
    {
        var (whole, _) = await _data.CreateRoomAsync(_building.Id, "L1", capacity: 100);
        var (middle, _) = await _data.CreateRoomAsync(_building.Id, "L1-M", capacity: 50);
        var (leaf, _) = await _data.CreateRoomAsync(_building.Id, "L1-L", capacity: 20);
        (await ComposeAsync(_data.AsSg(), whole.Id, (await _data.ReadRoomAsync(whole.Id)).ETag, middle.Id)).EnsureSuccessStatusCode();

        // a part cannot be divided, a whole cannot be a part, a virtual room is neither
        await ExpectInvalidAsync(middle.Id, leaf.Id);
        var (another, _) = await _data.CreateRoomAsync(_building.Id, "L2", capacity: 200);
        await ExpectInvalidAsync(another.Id, whole.Id);
    }

    [Fact]
    public async Task SRS_SPA_10_a_virtual_room_cannot_be_divided()
    {
        var (virtualRoom, _) = await _data.CreateRoomAsync(_building.Id, "VV", "virtual");
        var (part, _) = await _data.CreateRoomAsync(_building.Id, "VV-1", capacity: 10);

        await ExpectInvalidAsync(virtualRoom.Id, part.Id);
    }

    [Fact]
    public async Task SRS_SPA_09_a_room_in_a_composition_stays_physical_and_keeps_the_capacities_consistent()
    {
        var (whole, _) = await _data.CreateRoomAsync(_building.Id, "K", capacity: 100);
        var (part, _) = await _data.CreateRoomAsync(_building.Id, "K-1", capacity: 60);
        (await ComposeAsync(_data.AsSg(), whole.Id, (await _data.ReadRoomAsync(whole.Id)).ETag, part.Id)).EnsureSuccessStatusCode();

        var (_, wholeTag) = await _data.ReadRoomAsync(whole.Id);
        var (_, partTag) = await _data.ReadRoomAsync(part.Id);
        async Task<HttpResponseMessage> PatchAsync(Guid id, string tag, RoomPatch patch) =>
            await SpacesTestData.SendAsync(_data.AsSg(), HttpMethod.Patch, $"/api/v1/rooms/{id}", patch, tag);

        await CalendarApiCalls.ExpectProblemAsync(await PatchAsync(whole.Id, wholeTag, new RoomPatch(RoomType: "virtual")), HttpStatusCode.UnprocessableEntity, "spaces.room.composition_invalid", Ct);
        await CalendarApiCalls.ExpectProblemAsync(await PatchAsync(whole.Id, wholeTag, new RoomPatch(Capacity: 50)), HttpStatusCode.UnprocessableEntity, "spaces.room.composition_invalid", Ct);
        await CalendarApiCalls.ExpectProblemAsync(await PatchAsync(part.Id, partTag, new RoomPatch(Capacity: 120)), HttpStatusCode.UnprocessableEntity, "spaces.room.composition_invalid", Ct);
        (await PatchAsync(whole.Id, wholeTag, new RoomPatch(Capacity: 80))).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task SRS_SPA_09_the_change_needs_the_tag_and_is_for_the_general_secretariat_and_administrators_only()
    {
        var (whole, tag) = await _data.CreateRoomAsync(_building.Id, "G", capacity: 100);
        var (part, _) = await _data.CreateRoomAsync(_building.Id, "G-1", capacity: 40);

        await CalendarApiCalls.ExpectProblemAsync(await ComposeAsync(_data.AsSg(), whole.Id, null, part.Id), HttpStatusCode.PreconditionRequired, "concurrency.precondition_required", Ct);
        await CalendarApiCalls.ExpectProblemAsync(await ComposeAsync(_data.AsSg(), whole.Id, "\"stale\"", part.Id), HttpStatusCode.PreconditionFailed, "concurrency.precondition_failed", Ct);
        await CalendarApiCalls.ExpectProblemAsync(await ComposeAsync(_data.AsSf(), whole.Id, tag, part.Id), HttpStatusCode.Forbidden, "auth.forbidden", Ct);
        await CalendarApiCalls.ExpectProblemAsync(await ComposeAsync(_data.Client("admin", "aal1"), whole.Id, tag, part.Id), HttpStatusCode.Forbidden, "auth.mfa_required", Ct);
        await CalendarApiCalls.ExpectProblemAsync(await ComposeAsync(_data.AsSg(), Guid.CreateVersion7(), "*", part.Id), HttpStatusCode.NotFound, "resource.not_found", Ct);
        (await ComposeAsync(_data.AsAdmin(), whole.Id, tag, part.Id)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task SRS_SPA_09_a_change_of_parts_leaves_one_audit_event_under_the_whole_and_a_repeat_none()
    {
        var (whole, tag) = await _data.CreateRoomAsync(_building.Id, "H", capacity: 100);
        var (part, _) = await _data.CreateRoomAsync(_building.Id, "H-1", capacity: 40);
        var done = await ComposeAsync(_data.AsSg(), whole.Id, tag, part.Id);
        done.EnsureSuccessStatusCode();
        (await ComposeAsync(_data.AsSg(), whole.Id, done.Headers.ETag!.Tag, part.Id)).EnsureSuccessStatusCode();

        await using var s = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator);
        (await s.ScalarAsync<long>("SELECT count(*) FROM audit_event WHERE entity = 'room_composition' AND entity_id = $1 AND action = 'update'", whole.Id)).Should().Be(1);
    }

    [Fact]
    public async Task SRS_SPA_09_a_part_of_one_divisible_room_cannot_become_a_part_of_another()
    {
        var (first, _) = await _data.CreateRoomAsync(_building.Id, "D1", capacity: 100);
        var (second, _) = await _data.CreateRoomAsync(_building.Id, "D2", capacity: 100);
        var (shared, _) = await _data.CreateRoomAsync(_building.Id, "D-S", capacity: 40);
        (await ComposeAsync(_data.AsSg(), first.Id, (await _data.ReadRoomAsync(first.Id)).ETag, shared.Id)).EnsureSuccessStatusCode();

        await ExpectInvalidAsync(second.Id, shared.Id);

        (await _data.ReadRoomAsync(shared.Id)).Room.WholeRoomIds.Should().Equal(first.Id);
        // Restating the parts of the whole the part already belongs to is not a second whole.
        (await ComposeAsync(_data.AsSg(), first.Id, (await _data.ReadRoomAsync(first.Id)).ETag, shared.Id)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task SRS_SPA_09_the_database_refuses_a_second_whole_for_one_part()
    {
        var (first, _) = await _data.CreateRoomAsync(_building.Id, "U1", capacity: 100);
        var (second, _) = await _data.CreateRoomAsync(_building.Id, "U2", capacity: 100);
        var (part, _) = await _data.CreateRoomAsync(_building.Id, "U-P", capacity: 40);

        await using var s = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator);
        await s.ExecAsync("INSERT INTO room_composition (whole_room_id, part_room_id) VALUES ($1, $2)", first.Id, part.Id);
        await s.ExpectErrorAsync("23505", "room_composition_part_uk", "INSERT INTO room_composition (whole_room_id, part_room_id) VALUES ($1, $2)", second.Id, part.Id);
    }

    [Fact]
    public async Task SRS_SPA_09_a_part_or_a_whole_cannot_be_deactivated_while_it_is_in_a_composition()
    {
        var (whole, _) = await _data.CreateRoomAsync(_building.Id, "Z", capacity: 100);
        var (part, _) = await _data.CreateRoomAsync(_building.Id, "Z-1", capacity: 40);
        (await ComposeAsync(_data.AsSg(), whole.Id, (await _data.ReadRoomAsync(whole.Id)).ETag, part.Id)).EnsureSuccessStatusCode();

        foreach (var room in new[] { whole.Id, part.Id })
        {
            var (_, tag) = await _data.ReadRoomAsync(room);
            await CalendarApiCalls.ExpectProblemAsync(
                await SpacesTestData.SendAsync(_data.AsSg(), HttpMethod.Patch, $"/api/v1/rooms/{room}", new RoomPatch(IsActive: false), tag),
                HttpStatusCode.UnprocessableEntity,
                "spaces.room.composition_invalid",
                Ct);
            (await _data.ReadRoomAsync(room)).Room.IsActive.Should().BeTrue();
        }

        // Once the composition is cleared, the part may go.
        (await ComposeAsync(_data.AsSg(), whole.Id, (await _data.ReadRoomAsync(whole.Id)).ETag)).EnsureSuccessStatusCode();
        var (_, partTag) = await _data.ReadRoomAsync(part.Id);
        (await SpacesTestData.SendAsync(_data.AsSg(), HttpMethod.Patch, $"/api/v1/rooms/{part.Id}", new RoomPatch(IsActive: false), partTag)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task SRS_SPA_09_two_changes_of_parts_with_the_same_tag_do_not_both_win()
    {
        var (whole, _) = await _data.CreateRoomAsync(_building.Id, "C", capacity: 100);
        var (left, _) = await _data.CreateRoomAsync(_building.Id, "C-L", capacity: 40);
        var (right, _) = await _data.CreateRoomAsync(_building.Id, "C-R", capacity: 40);

        for (var round = 0; round < 5; round++)
        {
            var current = (await _data.ReadRoomAsync(whole.Id)).ETag;
            var answers = await Task.WhenAll(
                ComposeAsync(_data.AsSg(), whole.Id, current, left.Id),
                ComposeAsync(_data.AsSg(), whole.Id, current, right.Id));
            var statuses = answers.Select(a => a.StatusCode).ToList();
            foreach (var answer in answers)
            {
                answer.Dispose();
            }

            statuses.Count(c => c == HttpStatusCode.OK).Should().Be(1, because: "the second writer's tag is stale once the first has written");
            statuses.Should().Contain(HttpStatusCode.PreconditionFailed);
            (await _data.ReadRoomAsync(whole.Id)).Room.PartRoomIds.Should().HaveCount(1);

            (await ComposeAsync(_data.AsSg(), whole.Id, (await _data.ReadRoomAsync(whole.Id)).ETag)).EnsureSuccessStatusCode();
        }
    }

    [Fact]
    public async Task SRS_SPA_09_two_wholes_claiming_the_same_part_at_once_leave_it_in_one()
    {
        for (var round = 0; round < 5; round++)
        {
            var (first, firstTag) = await _data.CreateRoomAsync(_building.Id, $"Y{round}-A", capacity: 100);
            var (second, secondTag) = await _data.CreateRoomAsync(_building.Id, $"Y{round}-B", capacity: 100);
            var (part, _) = await _data.CreateRoomAsync(_building.Id, $"Y{round}-P", capacity: 40);

            var answers = await Task.WhenAll(
                ComposeAsync(_data.AsSg(), first.Id, firstTag, part.Id),
                ComposeAsync(_data.AsSg(), second.Id, secondTag, part.Id));
            var statuses = answers.Select(a => a.StatusCode).ToList();
            foreach (var answer in answers)
            {
                answer.Dispose();
            }

            statuses.Count(c => c == HttpStatusCode.OK).Should().Be(1);
            statuses.Should().Contain(HttpStatusCode.UnprocessableEntity);
            (await _data.ReadRoomAsync(part.Id)).Room.WholeRoomIds.Should().HaveCount(1);
        }
    }
}
