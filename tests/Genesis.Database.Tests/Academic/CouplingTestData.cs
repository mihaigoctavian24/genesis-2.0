using System.Net;
using Genesis.Contracts.Academic;
using Genesis.Database.Tests.Infrastructure;

namespace Genesis.Database.Tests.Academic;

/// <summary>What the audience and coupling tests add to the offering data set: a group of another faculty and the audience, decision and list endpoints.</summary>
public sealed class CouplingTestData(OfferingTestData offerings)
{
    public OfferingTestData Offerings { get; } = offerings;

    public AcademicTestData Academic => Offerings.Academic;

    /// <summary>A year group of a new program of <paramref name="faculty"/>, in the academic year of the semester.</summary>
    public async Task<GroupDto> NewGroupOfAsync(Guid faculty)
    {
        var (program, _) = await Academic.CreateProgramAsync(faculty);
        return (await Academic.CreateGroupAsync(program.Id, "year", size: 30)).Group;
    }

    public static Task<HttpResponseMessage> GetAsync(HttpClient client, Guid offering, string? ifNoneMatch = null) =>
        AcademicTestData.SendAsync(client, HttpMethod.Get, $"/api/v1/offerings/{offering}/audience", ifNoneMatch: ifNoneMatch);

    public static Task<HttpResponseMessage> PutAsync(HttpClient client, Guid offering, IEnumerable<Guid> groups, string? ifMatch) =>
        AcademicTestData.SendAsync(client, HttpMethod.Put, $"/api/v1/offerings/{offering}/audience", groups.Select(g => new AudienceInput(g)), ifMatch);

    /// <summary>The audience and its tag, from a 200 answer to <see cref="GetAsync"/>.</summary>
    public static async Task<(AudienceDto[] Audience, string ETag)> ReadAsync(HttpClient client, Guid offering)
    {
        using var response = await GetAsync(client, offering);
        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return (await AcademicTestData.ReadAsync<AudienceDto[]>(response), AcademicTestData.TagOf(response));
    }

    /// <summary>Replaces the audience with the groups it has now plus <paramref name="added"/>, and returns the new audience and tag.</summary>
    public static async Task<(AudienceDto[] Audience, string ETag)> AddAsync(HttpClient client, Guid offering, params Guid[] added)
    {
        var (current, tag) = await ReadAsync(client, offering);
        using var response = await PutAsync(client, offering, current.Select(a => a.GroupId).Concat(added), tag);
        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return (await AcademicTestData.ReadAsync<AudienceDto[]>(response), AcademicTestData.TagOf(response));
    }

    /// <summary>Sends <c>accept</c>, <c>reject</c> or <c>comment</c> on a group of the audience.</summary>
    public static Task<HttpResponseMessage> DecideAsync(HttpClient client, Guid offering, Guid group, string verb, object? body = null, string? idempotencyKey = null)
    {
        var message = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/offerings/{offering}/audience/{group}/{verb}");
        if (body is not null)
        {
            message.Content = JsonContent.Create(body);
        }

        if (idempotencyKey is not null)
        {
            message.Headers.TryAddWithoutValidation("Idempotency-Key", idempotencyKey);
        }

        return client.SendAsync(message, TestContext.Current.CancellationToken);
    }

    public static Task<HttpResponseMessage> ListAsync(HttpClient client, string query = "", string? ifNoneMatch = null) =>
        AcademicTestData.SendAsync(client, HttpMethod.Get, "/api/v1/couplings" + query, ifNoneMatch: ifNoneMatch);

    public static async Task<(CouplingDto[] Couplings, string ETag)> ListedAsync(HttpClient client, string query = "")
    {
        using var response = await ListAsync(client, query);
        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return (await AcademicTestData.ReadAsync<CouplingDto[]>(response), AcademicTestData.TagOf(response));
    }

    /// <summary>The <c>diff</c> documents of the audit events of the offering's audience, oldest first.</summary>
    public async Task<List<string>> AuditDiffsAsync(Guid offering)
    {
        await using var s = await Session.BeginAsync(Academic.Data.Database, DatabaseRoles.Migrator);
        var rows = await s.RowsAsync("SELECT diff::text FROM audit_event WHERE entity = 'offering_audience' AND entity_id = $1 ORDER BY at, id", offering);
        return [.. rows.Select(r => (string)r[0]!)];
    }
}
