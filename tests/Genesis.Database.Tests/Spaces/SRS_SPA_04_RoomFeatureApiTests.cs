using System.Net;
using System.Text.Json;
using Genesis.Contracts.Spaces;
using Genesis.Database.Tests.Calendar.Infrastructure;
using Genesis.Database.Tests.Infrastructure;

namespace Genesis.Database.Tests.Spaces;

/// <summary>
/// SRS-SPA-03, SRS-SPA-04 and SRS-NFR-FLX-06 through the API: the catalog is editable without a schema change, a room's features
/// are validated against it, and a change the rooms still depend on is refused.
/// </summary>
public sealed class SRS_SPA_04_RoomFeatureApiTests(PostgresFixture fixture) : IAsyncLifetime
{
    private SpacesTestData _data = null!;
    private BuildingDto _building = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _data = await SpacesTestData.CreateAsync(fixture, nameof(SRS_SPA_04_RoomFeatureApiTests));
        _building = await _data.CreateBuildingAsync();
    }

    public async ValueTask DisposeAsync() => await _data.DisposeAsync();

    private static Task<HttpResponseMessage> PutAsync(HttpClient client, string key, object body, string? tag = null) =>
        SpacesTestData.SendAsync(client, HttpMethod.Put, $"/api/v1/room-features/{key}", body, tag);

    private static RoomFeatureUpsert Boolean(string labelEn = "Feature") => new("Dotare", labelEn, "boolean");

    [Fact]
    public async Task SRS_SPA_03_the_catalog_lists_the_seeded_features_and_answers_304_to_its_tag()
    {
        using var response = await SpacesTestData.SendAsync(_data.AsUserWithoutRoles(), HttpMethod.Get, "/api/v1/room-features");

        var catalog = (await response.Content.ReadFromJsonAsync<RoomFeatureDto[]>(Ct))!;
        catalog.Select(f => f.Key).Should().Equal("projector", "pcs", "os", "video_conf", "accessible", "smartboard");
        catalog.Single(f => f.Key == "os").Options.Should().Equal("windows", "linux", "macos");
        catalog.Single(f => f.Key == "pcs").ValueType.Should().Be("integer");

        using var unchanged = await SpacesTestData.SendAsync(_data.AsUserWithoutRoles(), HttpMethod.Get, "/api/v1/room-features", ifNoneMatch: response.Headers.ETag!.Tag);
        unchanged.StatusCode.Should().Be(HttpStatusCode.NotModified);
    }

    [Fact]
    public async Task SRS_NFR_FLX_06_a_new_feature_is_a_row_and_a_room_can_use_it_at_once_without_a_migration()
    {
        var put = await PutAsync(_data.AsSg(), "wifi", new RoomFeatureUpsert("Wi-Fi", "Wi-Fi", "boolean", IsFilterable: true, SortOrder: 70));

        put.StatusCode.Should().Be(HttpStatusCode.Created, because: await put.Content.ReadAsStringAsync(Ct));
        put.Headers.ETag.Should().NotBeNull();
        (await put.Content.ReadFromJsonAsync<RoomFeatureDto>(Ct))!.Key.Should().Be("wifi");

        var (room, _) = await _data.CreateRoomAsync(_building.Id, "W1", features: """{"wifi":true}""");
        room.Features.GetProperty("wifi").GetBoolean().Should().BeTrue();

        var catalog = (await _data.AsSg().GetFromJsonAsync<RoomFeatureDto[]>("/api/v1/room-features", Ct))!;
        catalog.Last().Key.Should().Be("wifi");
    }

    [Fact]
    public async Task SRS_SPA_04_an_unknown_feature_is_422_with_the_close_catalog_keys_as_suggestion()
    {
        var response = await SpacesTestData.SendAsync(
            _data.AsSg(), HttpMethod.Post, "/api/v1/rooms", new RoomCreate(_building.Id, "U1", "computer_lab", 1, 24, Features: JsonElement.Parse("""{"pcz":24}""")));

        var problem = await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.UnprocessableEntity, "spaces.room.unknown_feature", Ct);

        problem.Errors!["features.pcz"].Single().Should().Contain("pcs");
    }

    [Theory]
    [InlineData("""{"pcs":"24"}""")]
    [InlineData("""{"pcs":-1}""")]
    [InlineData("""{"os":"beos"}""")]
    [InlineData("""{"projector":"yes"}""")]
    [InlineData("""{"projector":{"a":1}}""")]
    public async Task SRS_SPA_04_a_value_of_the_wrong_type_is_422_validation_failed_naming_the_feature(string features)
    {
        var response = await SpacesTestData.SendAsync(
            _data.AsSg(), HttpMethod.Post, "/api/v1/rooms", new RoomCreate(_building.Id, "T" + Guid.CreateVersion7().ToString("N")[^6..], "seminar", 1, 24, Features: JsonElement.Parse(features)));

        var problem = await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.UnprocessableEntity, "validation.failed", Ct);

        problem.Errors!.Keys.Should().ContainSingle().Which.Should().StartWith("features.");
    }

    [Fact]
    public async Task SRS_SPA_04_a_patch_validates_its_features_against_the_catalog_too()
    {
        var (room, tag) = await _data.CreateRoomAsync(_building.Id, "P1", features: """{"projector":true}""");

        var bad = await SpacesTestData.SendAsync(_data.AsSg(), HttpMethod.Patch, $"/api/v1/rooms/{room.Id}", new RoomPatch(Features: JsonElement.Parse("""{"nope":1}""")), tag);
        await CalendarApiCalls.ExpectProblemAsync(bad, HttpStatusCode.UnprocessableEntity, "spaces.room.unknown_feature", Ct);

        var good = await SpacesTestData.SendAsync(_data.AsSg(), HttpMethod.Patch, $"/api/v1/rooms/{room.Id}", new RoomPatch(Features: JsonElement.Parse("""{"pcs":12}""")), tag);
        good.StatusCode.Should().Be(HttpStatusCode.OK, because: await good.Content.ReadAsStringAsync(Ct));
        (await good.Content.ReadFromJsonAsync<RoomDto>(Ct))!.Features.GetRawText().Should().Be("""{"pcs":12}""");
    }

    [Fact]
    public async Task SRS_SPA_04_changing_the_type_of_a_feature_rooms_use_is_409_and_of_an_unused_one_is_fine()
    {
        await _data.CreateRoomAsync(_building.Id, "L1", "computer_lab", 24, """{"pcs":24}""");
        var asText = new RoomFeatureUpsert("Calculatoare", "Computers", "text");

        var refused = await PutAsync(_data.AsSg(), "pcs", asText, "*");
        await CalendarApiCalls.ExpectProblemAsync(refused, HttpStatusCode.Conflict, "spaces.room_feature.in_use", Ct);

        var unused = await PutAsync(_data.AsSg(), "smartboard", new RoomFeatureUpsert("Tablă inteligentă", "Smartboard", "text"), "*");
        unused.StatusCode.Should().Be(HttpStatusCode.OK, because: await unused.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task SRS_SPA_04_removing_an_enum_option_rooms_use_is_409_and_removing_an_unused_one_is_fine()
    {
        await _data.CreateRoomAsync(_building.Id, "L2", "computer_lab", 24, """{"os":"linux"}""");

        var refused = await PutAsync(_data.AsSg(), "os", new RoomFeatureUpsert("Sistem de operare", "Operating system", "enum", ["windows", "macos"], SortOrder: 30), "*");
        await CalendarApiCalls.ExpectProblemAsync(refused, HttpStatusCode.Conflict, "spaces.room_feature.in_use", Ct);

        var allowed = await PutAsync(_data.AsSg(), "os", new RoomFeatureUpsert("Sistem de operare", "Operating system", "enum", ["windows", "linux"], SortOrder: 30), "*");
        allowed.StatusCode.Should().Be(HttpStatusCode.OK, because: await allowed.Content.ReadAsStringAsync(Ct));
        (await allowed.Content.ReadFromJsonAsync<RoomFeatureDto>(Ct))!.Options.Should().Equal("windows", "linux");
    }

    [Fact]
    public async Task SRS_SPA_04_replacing_an_entry_needs_a_tag_the_tag_of_the_list_counts_and_a_stale_one_is_412()
    {
        var created = await PutAsync(_data.AsSg(), "beamer", Boolean("Beamer"));
        var rowTag = created.Headers.ETag!.Tag;

        await CalendarApiCalls.ExpectProblemAsync(
            await PutAsync(_data.AsSg(), "beamer", Boolean("Beamer 2")), HttpStatusCode.PreconditionRequired, "concurrency.precondition_required", Ct);

        using var list = await SpacesTestData.SendAsync(_data.AsSg(), HttpMethod.Get, "/api/v1/room-features");
        var listTag = list.Headers.ETag!.Tag;
        (await PutAsync(_data.AsSg(), "beamer", Boolean("Beamer 2"), listTag)).StatusCode.Should().Be(HttpStatusCode.OK);

        var stale = await PutAsync(_data.AsSg(), "beamer", Boolean("Beamer 3"), rowTag);
        await CalendarApiCalls.ExpectProblemAsync(stale, HttpStatusCode.PreconditionFailed, "concurrency.precondition_failed", Ct);
    }

    [Theory]
    [InlineData("Wifi")]
    [InlineData("1wifi")]
    [InlineData("wi-fi")]
    public async Task SRS_SPA_04_a_key_outside_the_pattern_is_422(string key)
    {
        var problem = await CalendarApiCalls.ExpectProblemAsync(
            await PutAsync(_data.AsSg(), key, Boolean()), HttpStatusCode.UnprocessableEntity, "validation.failed", Ct);

        problem.Errors!.Keys.Should().Contain("key");
    }

    [Fact]
    public async Task SRS_SPA_04_an_enum_needs_options_and_the_other_types_take_none()
    {
        var noOptions = await PutAsync(_data.AsSg(), "tier", new RoomFeatureUpsert("Nivel", "Tier", "enum"));
        (await CalendarApiCalls.ExpectProblemAsync(noOptions, HttpStatusCode.UnprocessableEntity, "validation.failed", Ct)).Errors!.Keys.Should().Contain("options");

        var duplicate = await PutAsync(_data.AsSg(), "tier", new RoomFeatureUpsert("Nivel", "Tier", "enum", ["a", "a"]));
        await CalendarApiCalls.ExpectProblemAsync(duplicate, HttpStatusCode.UnprocessableEntity, "validation.failed", Ct);

        var extra = await PutAsync(_data.AsSg(), "tier", new RoomFeatureUpsert("Nivel", "Tier", "boolean", ["a"]));
        await CalendarApiCalls.ExpectProblemAsync(extra, HttpStatusCode.UnprocessableEntity, "validation.failed", Ct);

        var badType = await PutAsync(_data.AsSg(), "tier", new RoomFeatureUpsert("Nivel", "Tier", "decimal"));
        await CalendarApiCalls.ExpectProblemAsync(badType, HttpStatusCode.UnprocessableEntity, "validation.failed", Ct);
    }

    [Fact]
    public async Task SRS_SPA_04_only_the_general_secretariat_and_administrators_write_the_catalog()
    {
        await CalendarApiCalls.ExpectProblemAsync(await PutAsync(_data.AsSf(), "wifi", Boolean()), HttpStatusCode.Forbidden, "auth.forbidden", Ct);
        await CalendarApiCalls.ExpectProblemAsync(await PutAsync(_data.Client("general_secretariat", "aal1"), "wifi", Boolean()), HttpStatusCode.Forbidden, "auth.mfa_required", Ct);
        (await PutAsync(_data.AsAdmin(), "wifi", Boolean())).StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task SRS_SPA_04_a_change_of_the_catalog_leaves_an_audit_event_and_a_repeated_one_does_not()
    {
        var put = await PutAsync(_data.AsSg(), "audited", Boolean("Audited"));
        var tag = put.Headers.ETag!.Tag;
        (await PutAsync(_data.AsSg(), "audited", Boolean("Audited"), tag)).EnsureSuccessStatusCode();
        (await PutAsync(_data.AsSg(), "audited", Boolean("Audited again"), tag)).EnsureSuccessStatusCode();

        await using var s = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator);
        (await s.ScalarAsync<string>("SELECT string_agg(action, ',' ORDER BY at, id) FROM audit_event WHERE entity = 'room_feature_definition'"))
            .Should().Be("create,update");
    }
}
