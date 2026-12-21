using Genesis.Contracts.Availability;
using Genesis.Database.Tests.Academic;

namespace Genesis.Database.Tests.Availability;

public sealed partial class AvailabilityTestData
{
    public async Task<(AvailabilityDto Availability, string ETag)> GetAvailabilityAsync(HttpClient client, Guid teacher, Guid? semester = null)
    {
        using var response = await AcademicTestData.SendAsync(client, HttpMethod.Get, $"/api/v1/teachers/{teacher}/availability?semester={semester ?? Semester}");
        return (await AcademicTestData.ReadAsync<AvailabilityDto>(response), AcademicTestData.TagOf(response));
    }

    /// <summary>Replaces the availability with the current tag and returns the response.</summary>
    public async Task<HttpResponseMessage> PutAvailabilityAsync(HttpClient client, Guid teacher, IReadOnlyList<AvailabilityIntervalDto> intervals, Guid? semester = null, string? ifMatch = null)
    {
        var tag = ifMatch ?? (await GetAvailabilityAsync(client, teacher, semester)).ETag;
        return await AcademicTestData.SendAsync(
            client,
            HttpMethod.Put,
            $"/api/v1/teachers/{teacher}/availability?semester={semester ?? Semester}",
            new AvailabilityUpdate(intervals),
            ifMatch: tag);
    }
}
