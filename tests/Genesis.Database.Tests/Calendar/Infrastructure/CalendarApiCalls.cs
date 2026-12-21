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
