using System.Net;
using Genesis.Contracts.Calendar;
using Genesis.Contracts.Errors;

namespace Genesis.Database.Tests.Calendar.Infrastructure;

/// <summary>Request helpers shared by the Calendar HTTP tests.</summary>
internal static class CalendarApiCalls
{
    public static async Task<AcademicYearDto> CreateYearAsync(
        HttpClient client,
        string label,
        DateOnly start,
        DateOnly end,
        IReadOnlyList<SemesterCreateItem>? semesters = null,
        CancellationToken ct = default)
    {
        var response = await client.PostAsJsonAsync("/api/v1/academic-years", new AcademicYearCreate(label, start, end, null, semesters), ct);
        response.StatusCode.Should().Be(HttpStatusCode.Created, because: await response.Content.ReadAsStringAsync(ct));
        return (await response.Content.ReadFromJsonAsync<AcademicYearDto>(ct))!;
    }

    public static async Task<SemesterDto> CreateSemesterAsync(HttpClient client, SemesterCreate request, CancellationToken ct = default)
    {
        var response = await client.PostAsJsonAsync("/api/v1/semesters", request, ct);
        response.StatusCode.Should().Be(HttpStatusCode.Created, because: await response.Content.ReadAsStringAsync(ct));
        return (await response.Content.ReadFromJsonAsync<SemesterDto>(ct))!;
    }

    /// <summary>The current entity tag of a semester.</summary>
    public static async Task<string> SemesterETagAsync(HttpClient client, Guid semesterId, CancellationToken ct)
    {
        using var response = await client.GetAsync($"/api/v1/semesters/{semesterId}", ct);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return response.Headers.ETag!.Tag;
    }

    /// <summary>The current collection entity tag of the weeks of a semester.</summary>
    public static async Task<string> WeeksETagAsync(HttpClient client, Guid semesterId, CancellationToken ct)
    {
        using var response = await client.GetAsync($"/api/v1/semesters/{semesterId}/weeks", ct);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return response.Headers.ETag!.Tag;
    }

    /// <summary><c>PATCH /semesters/{id}</c> with an optional <c>If-Match</c>.</summary>
    public static Task<HttpResponseMessage> PatchSemesterAsync(HttpClient client, Guid semesterId, object body, string? ifMatch, CancellationToken ct) =>
        SendAsync(client, HttpMethod.Patch, $"/api/v1/semesters/{semesterId}", body, ifMatch, ct);

    /// <summary><c>PUT /semesters/{id}/weeks</c> with the Mondays in order and an optional <c>If-Match</c>.</summary>
    public static Task<HttpResponseMessage> PutWeeksAsync(HttpClient client, Guid semesterId, IEnumerable<DateOnly> mondays, string? ifMatch, CancellationToken ct) =>
        SendAsync(client, HttpMethod.Put, $"/api/v1/semesters/{semesterId}/weeks", mondays.Select(m => new TeachingWeekUpdate(m)).ToArray(), ifMatch, ct);

    /// <summary>The current collection entity tag of the delivery periods of a semester.</summary>
    public static async Task<string> PeriodsETagAsync(HttpClient client, Guid semesterId, CancellationToken ct)
    {
        using var response = await client.GetAsync($"/api/v1/semesters/{semesterId}/delivery-periods", ct);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return response.Headers.ETag!.Tag;
    }

    /// <summary><c>PUT /semesters/{id}/delivery-periods</c> with an optional <c>If-Match</c>.</summary>
    public static Task<HttpResponseMessage> PutPeriodsAsync(HttpClient client, Guid semesterId, IEnumerable<DeliveryPeriodInput> periods, string? ifMatch, CancellationToken ct) =>
        SendAsync(client, HttpMethod.Put, $"/api/v1/semesters/{semesterId}/delivery-periods", periods.ToArray(), ifMatch, ct);

    /// <summary>The current collection entity tag of the planning phases of a semester.</summary>
    public static async Task<string> PhasesETagAsync(HttpClient client, Guid semesterId, CancellationToken ct)
    {
        using var response = await client.GetAsync($"/api/v1/semesters/{semesterId}/phases", ct);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return response.Headers.ETag!.Tag;
    }

    /// <summary><c>PUT /semesters/{id}/phases</c> with an optional <c>If-Match</c>.</summary>
    public static Task<HttpResponseMessage> PutPhasesAsync(HttpClient client, Guid semesterId, IEnumerable<PlanningPhaseInput> phases, string? ifMatch, CancellationToken ct) =>
        SendAsync(client, HttpMethod.Put, $"/api/v1/semesters/{semesterId}/phases", phases.ToArray(), ifMatch, ct);

    /// <summary>The entity tag of one time grid.</summary>
    public static async Task<string> TimeGridETagAsync(HttpClient client, Guid id, CancellationToken ct)
    {
        using var response = await client.GetAsync($"/api/v1/time-grids/{id}", ct);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return response.Headers.ETag!.Tag;
    }

    /// <summary><c>PATCH /time-grids/{id}</c> with an optional <c>If-Match</c>.</summary>
    public static Task<HttpResponseMessage> PatchTimeGridAsync(HttpClient client, Guid id, object body, string? ifMatch, CancellationToken ct) =>
        SendAsync(client, HttpMethod.Patch, $"/api/v1/time-grids/{id}", body, ifMatch, ct);

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string uri, object body, string? ifMatch, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, uri) { Content = JsonContent.Create(body, body.GetType()) };
        if (ifMatch is not null)
        {
            request.Headers.TryAddWithoutValidation("If-Match", ifMatch);
        }

        return await client.SendAsync(request, ct);
    }

    /// <summary>Asserts an <c>application/problem+json</c> response with the status and code, and returns the problem.</summary>
    public static async Task<GenesisProblem> ExpectProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code, CancellationToken ct)
    {
        response.StatusCode.Should().Be(status, because: await response.Content.ReadAsStringAsync(ct));
        response.Content.Headers.ContentType?.MediaType.Should().Be("application/problem+json");
        var problem = await response.Content.ReadFromJsonAsync<GenesisProblem>(ct);
        problem!.Code.Should().Be(code);
        return problem;
    }
}
