using System.Net;
using Genesis.Contracts.Calendar;
using Genesis.Database.Tests.Calendar;
using Genesis.Database.Tests.Calendar.Infrastructure;
using Genesis.Database.Tests.Identity.Infrastructure;
using Genesis.Database.Tests.Infrastructure;
using Genesis.Database.Tests.Registry.Infrastructure;
using StackExchange.Redis;

namespace Genesis.Database.Tests.Caching;

/// <summary>
/// SRS-NFR-PRF-13 (D-44, D-45, D-57c): the calendar reference reads are cached and tagged, a matching
/// <c>If-None-Match</c> gets a 304 without a body, a write is visible on the next read with a new tag, callers with
/// different visibility never share a collection tag, and neither a shared cache nor its absence changes an answer.
/// </summary>
public sealed class SRS_NFR_PRF_13_CacheEtagTests(PostgresFixture postgres, RedisFixture redis) : IAsyncLifetime
{
    private static readonly Guid Licence = Guid.Parse("019b3c00-0000-7000-8000-000000000201");

    private readonly List<IAsyncDisposable> _owned = [];
    private TestDatabase _database = null!;
    private Guid _actor;
    private Guid _semester;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _database = await postgres.CloneAsync(nameof(SRS_NFR_PRF_13_CacheEtagTests));
        _actor = await CalendarTestData.SeedActorAsync(_database);

        using var setup = Client(Host(null), "general_secretariat");
        (await setup.PostAsJsonAsync("/api/v1/academic-years", SRS_CAL_02_SemesterCreationTests.Year202627(), Ct)).EnsureSuccessStatusCode();
        var semesters = (await setup.GetFromJsonAsync<SemesterDto[]>("/api/v1/semesters", Ct))!;
        _semester = semesters[0].Id;
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var owned in _owned)
        {
            await owned.DisposeAsync();
        }

        await _database.DisposeAsync();
    }

    private RegistryApiFactory Host(string? redisConnection)
    {
        var factory = new RegistryApiFactory(_database, redisConnection);
        _owned.Add(factory);
        return factory;
    }

    private HttpClient Client(RegistryApiFactory host, string? roles)
    {
        var client = host.CreateClient();
        client.DefaultRequestHeaders.Add(TestAuthHandler.UserHeader, _actor.ToString());
        if (roles is not null)
        {
            client.DefaultRequestHeaders.Add(HeaderSnapshotReader.RolesHeader, roles);
        }

        return client;
    }

    private static async Task<HttpResponseMessage> GetAsync(HttpClient client, string url, string? ifNoneMatch = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (ifNoneMatch is not null)
        {
            request.Headers.TryAddWithoutValidation("If-None-Match", ifNoneMatch);
        }

        return await client.SendAsync(request, Ct);
    }

    private string[] ConditionalUrls() =>
    [
        "/api/v1/time-grids",
        $"/api/v1/time-grids/{Licence}",
        "/api/v1/academic-years",
        "/api/v1/semesters",
        $"/api/v1/semesters/{_semester}/weeks",
        $"/api/v1/semesters/{_semester}/delivery-periods",
        $"/api/v1/semesters/{_semester}/phases",
        $"/api/v1/semesters/{_semester}/exceptions",
    ];

    [Fact]
    public async Task SRS_NFR_PRF_13_a_matching_If_None_Match_gets_a_304_without_a_body_on_every_conditional_read()
    {
        using var sg = Client(Host(null), "general_secretariat");

        foreach (var url in ConditionalUrls())
        {
            using var first = await GetAsync(sg, url);
            first.StatusCode.Should().Be(HttpStatusCode.OK, url);
            var tag = first.Headers.ETag!.Tag;
            (first.Headers.CacheControl!.Private, first.Headers.CacheControl.NoCache, first.Headers.CacheControl.NoStore).Should().Be((true, true, false), url);
            first.Headers.Vary.Should().Contain("Authorization", url);

            using var second = await GetAsync(sg, url, tag);
            second.StatusCode.Should().Be(HttpStatusCode.NotModified, url);
            second.Headers.ETag!.Tag.Should().Be(tag, url);
            (second.Headers.CacheControl!.Private, second.Headers.CacheControl.NoCache, second.Headers.CacheControl.NoStore)
                .Should().Be((true, true, false), "the 304 carries the caching headers of the 200 it stands for");
            (await second.Content.ReadAsByteArrayAsync(Ct)).Should().BeEmpty(url);

            using var weak = await GetAsync(sg, url, "W/" + tag);
            weak.StatusCode.Should().Be(HttpStatusCode.NotModified, url);

            using var other = await GetAsync(sg, url, "\"another\"");
            other.StatusCode.Should().Be(HttpStatusCode.OK, url);
        }
    }

    [Fact]
    public async Task SRS_NFR_PRF_13_after_a_write_the_old_tag_gets_a_200_with_a_new_tag_and_the_new_value()
    {
        using var sg = Client(Host(null), "general_secretariat");
        using var before = await GetAsync(sg, $"/api/v1/time-grids/{Licence}");
        var oldTag = before.Headers.ETag!.Tag;
        using var listBefore = await GetAsync(sg, "/api/v1/time-grids");
        var oldListTag = listBefore.Headers.ETag!.Tag;

        var patch = await CalendarApiCalls.PatchTimeGridAsync(sg, Licence, new { name = "Licență (cache)" }, oldTag, Ct);
        patch.StatusCode.Should().Be(HttpStatusCode.OK);

        using var grid = await GetAsync(sg, $"/api/v1/time-grids/{Licence}", oldTag);
        grid.StatusCode.Should().Be(HttpStatusCode.OK);
        grid.Headers.ETag!.Tag.Should().NotBe(oldTag);
        (await grid.Content.ReadFromJsonAsync<TimeGridDto>(Ct))!.Name.Should().Be("Licență (cache)");

        using var list = await GetAsync(sg, "/api/v1/time-grids", oldListTag);
        list.StatusCode.Should().Be(HttpStatusCode.OK);
        list.Headers.ETag!.Tag.Should().NotBe(oldListTag);
        (await list.Content.ReadFromJsonAsync<TimeGridDto[]>(Ct))!.Single(g => g.Id == Licence).Name.Should().Be("Licență (cache)");
    }

    [Fact]
    public async Task SRS_NFR_PRF_13_a_semester_write_changes_the_tags_of_the_weeks_and_of_the_semester_list()
    {
        using var sg = Client(Host(null), "general_secretariat");
        using var weeks = await GetAsync(sg, $"/api/v1/semesters/{_semester}/weeks");
        var weeksTag = weeks.Headers.ETag!.Tag;
        var listTag = (await GetAsync(sg, "/api/v1/semesters")).Headers.ETag!.Tag;
        var yearsTag = (await GetAsync(sg, "/api/v1/academic-years")).Headers.ETag!.Tag;
        var semesterTag = await CalendarApiCalls.SemesterETagAsync(sg, _semester, Ct);

        using var open = new HttpRequestMessage(HttpMethod.Patch, $"/api/v1/semesters/{_semester}") { Content = JsonContent.Create(new { status = "planning" }) };
        open.Headers.TryAddWithoutValidation("If-Match", semesterTag);
        (await sg.SendAsync(open, Ct)).StatusCode.Should().Be(HttpStatusCode.OK);

        (await GetAsync(sg, "/api/v1/semesters", listTag)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await GetAsync(sg, "/api/v1/academic-years", yearsTag)).Should().NotBeNull();
        var reopened = await sg.GetFromJsonAsync<SemesterDto>($"/api/v1/semesters/{_semester}", Ct);
        reopened!.Status.Should().Be("planning");
        (await GetAsync(sg, $"/api/v1/semesters/{_semester}/weeks", weeksTag)).StatusCode.Should().Be(HttpStatusCode.NotModified, "the weeks did not change");
    }

    [Fact]
    public async Task SRS_NFR_PRF_13_callers_with_different_visibility_never_share_a_collection_tag_or_a_setup_semester()
    {
        var host = Host(null);
        using var sg = Client(host, "general_secretariat");
        using var plain = Client(host, null);

        using var forSg = await GetAsync(sg, "/api/v1/semesters");
        var sgSemesters = (await forSg.Content.ReadFromJsonAsync<SemesterDto[]>(Ct))!;
        using var forPlain = await GetAsync(plain, "/api/v1/semesters");
        var plainSemesters = (await forPlain.Content.ReadFromJsonAsync<SemesterDto[]>(Ct))!;

        sgSemesters.Should().HaveCount(2);
        plainSemesters.Should().BeEmpty("both semesters are still in setup");
        forPlain.Headers.ETag!.Tag.Should().NotBe(forSg.Headers.ETag!.Tag);

        // The tag of the general secretariat does not make the plain caller's answer a 304, nor does the setup semester leak.
        (await GetAsync(plain, "/api/v1/semesters", forSg.Headers.ETag.Tag)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await GetAsync(plain, $"/api/v1/semesters/{_semester}/weeks")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await plain.GetFromJsonAsync<AcademicYearDto[]>("/api/v1/academic-years", Ct))!.Should().BeEmpty();
        (await sg.GetFromJsonAsync<AcademicYearDto[]>("/api/v1/academic-years", Ct))!.Should().HaveCount(1);
    }

    [Fact]
    public async Task SRS_NFR_PRF_13_with_redis_a_second_host_reads_what_the_first_cached_and_a_write_reaches_it()
    {
        var first = Host(redis.ConnectionString);
        var second = Host(redis.ConnectionString);
        using var one = Client(first, "general_secretariat");
        using var two = Client(second, "general_secretariat");

        var bodies = new Dictionary<string, string>();
        foreach (var url in ConditionalUrls())
        {
            bodies[url] = await (await GetAsync(one, url)).Content.ReadAsStringAsync(Ct);
        }

        await using (var multiplexer = await ConnectionMultiplexer.ConnectAsync(redis.ConnectionString))
        {
            var keys = multiplexer.GetServer(multiplexer.GetEndPoints()[0]).Keys(pattern: "genesis:ref:*").ToArray();
            keys.Should().NotBeEmpty("the shared level stores the entries under the genesis:ref: prefix");
        }

        foreach (var url in ConditionalUrls())
        {
            (await (await GetAsync(two, url)).Content.ReadAsStringAsync(Ct)).Should().Be(bodies[url], "the second host reads the value the first cached: {0}", url);
        }

        using var current = await GetAsync(one, $"/api/v1/time-grids/{Licence}");
        var patch = await CalendarApiCalls.PatchTimeGridAsync(one, Licence, new { name = "Licență (redis)" }, current.Headers.ETag!.Tag, Ct);
        patch.StatusCode.Should().Be(HttpStatusCode.OK);

        var seen = await (await GetAsync(one, $"/api/v1/time-grids/{Licence}")).Content.ReadFromJsonAsync<TimeGridDto>(Ct);
        seen!.Name.Should().Be("Licență (redis)");
        using var viaSecondHostList = await GetAsync(Client(Host(redis.ConnectionString), "general_secretariat"), "/api/v1/time-grids");
        (await viaSecondHostList.Content.ReadFromJsonAsync<TimeGridDto[]>(Ct))!.Single(g => g.Id == Licence).Name.Should().Be("Licență (redis)");
    }

    [Fact]
    public async Task SRS_NFR_PRF_13_with_redis_down_the_reads_still_answer_200_from_the_database()
    {
        var container = await RedisFixture.StartContainerAsync();
        _owned.Add(container);
        var host = Host(RedisFixture.ConnectionStringOf(container));
        using var sg = Client(host, "general_secretariat");

        (await GetAsync(sg, "/api/v1/time-grids")).StatusCode.Should().Be(HttpStatusCode.OK);

        await container.StopAsync(Ct);

        foreach (var url in ConditionalUrls())
        {
            using var response = await GetAsync(sg, url);
            response.StatusCode.Should().Be(HttpStatusCode.OK, "{0} is served from the database while the shared cache is unreachable", url);
        }

        using var current = await GetAsync(sg, $"/api/v1/time-grids/{Licence}");
        (await CalendarApiCalls.PatchTimeGridAsync(sg, Licence, new { name = "Licență (fără redis)" }, current.Headers.ETag!.Tag, Ct)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await sg.GetFromJsonAsync<TimeGridDto>($"/api/v1/time-grids/{Licence}", Ct))!.Name.Should().Be("Licență (fără redis)");
    }

    [Fact]
    public async Task SRS_NFR_PRF_13_a_rolled_back_write_invalidates_nothing()
    {
        var host = Host(null);
        using var sg = Client(host, "general_secretariat");
        using var before = await GetAsync(sg, $"/api/v1/time-grids/{Licence}");
        var tag = before.Headers.ETag!.Tag;

        // A refused write (stale If-Match) rolls its scope back: the cached entry stays valid.
        var refused = await CalendarApiCalls.PatchTimeGridAsync(sg, Licence, new { name = "nu" }, "\"stale\"", Ct);
        refused.StatusCode.Should().Be(HttpStatusCode.PreconditionFailed);

        (await GetAsync(sg, $"/api/v1/time-grids/{Licence}", tag)).StatusCode.Should().Be(HttpStatusCode.NotModified);
    }
}
