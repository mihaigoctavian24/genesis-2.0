using System.Text.Json;
using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Infrastructure.ProblemDetails;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.DependencyInjection;

namespace Genesis.Api.Tests.Http;

public sealed class ProblemResultsTests
{
    private static async Task<(DefaultHttpContext Context, JsonElement Body)> ExecuteAsync(ProblemHttpResult result)
    {
        var services = new ServiceCollection().AddLogging().AddProblemDetails().BuildServiceProvider();
        var context = new DefaultHttpContext { RequestServices = services };
        context.Response.Body = new MemoryStream();

        await result.ExecuteAsync(context);

        context.Response.Body.Position = 0;
        var body = await JsonDocument.ParseAsync(context.Response.Body);
        return (context, body.RootElement.Clone());
    }

    [Fact]
    public async Task ProblemCarriesStatusCodeAndFieldErrors()
    {
        var errors = new Dictionary<string, string[]> { ["weeks[0]"] = ["out of range"] };

        var (context, body) = await ExecuteAsync(
            ProblemResults.Problem(422, ErrorCodes.ValidationFailed, "invalid", errors));

        context.Response.StatusCode.Should().Be(422);
        context.Response.ContentType.Should().StartWith("application/problem+json");
        body.GetProperty("code").GetString().Should().Be("validation.failed");
        body.GetProperty("detail").GetString().Should().Be("invalid");
        body.GetProperty("errors").GetProperty("weeks[0]")[0].GetString().Should().Be("out of range");
    }

    [Fact]
    public async Task ProblemWithoutErrorsOmitsTheMember()
    {
        var (_, body) = await ExecuteAsync(ProblemResults.Problem(412, ErrorCodes.PreconditionFailed));

        body.TryGetProperty("errors", out _).Should().BeFalse();
        body.GetProperty("code").GetString().Should().Be("concurrency.precondition_failed");
    }

    [Fact]
    public void NewErrorCodesHaveTheirDocumentedValues()
    {
        ErrorCodes.PreconditionRequired.Should().Be("concurrency.precondition_required");
        ErrorCodes.CalendarSemesterArchived.Should().Be("calendar.semester_archived");
        ErrorCodes.CalendarWeekOutsideSemester.Should().Be("calendar.week_outside_semester");
        ErrorCodes.CalendarSemesterHasPublishedTimetables.Should().Be("calendar.semester.has_published_timetables");
        ErrorCodes.CalendarSemesterTooManyWeeks.Should().Be("calendar.semester.too_many_weeks");
        ErrorCodes.CalendarDeliveryPeriodInUse.Should().Be("calendar.delivery_period.in_use");
        ErrorCodes.CalendarAcademicYearLabelTaken.Should().Be("calendar.academic_year.label_taken");
        ErrorCodes.CalendarSemesterInvalidTransition.Should().Be("calendar.semester.invalid_transition");
        ErrorCodes.CalendarTimeGridNameTaken.Should().Be("calendar.time_grid.name_taken");
        ErrorCodes.CalendarExceptionAlreadyExists.Should().Be("calendar.exception.already_exists");
        ErrorCodes.CalendarSemesterAlreadyExists.Should().Be("calendar.semester.already_exists");
        ErrorCodes.CalendarSemesterOverlaps.Should().Be("calendar.semester.overlaps");
        ErrorCodes.CalendarSemesterBusy.Should().Be("calendar.semester_busy");
    }
}
