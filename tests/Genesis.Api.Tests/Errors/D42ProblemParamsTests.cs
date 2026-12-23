using System.Text.Json;
using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Contracts.Errors;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.DependencyInjection;

namespace Genesis.Api.Tests.Errors;

/// <summary>
/// D-42: a problem may name the object it concerns in <c>params</c> (a room, a period, an interval), so the interface can
/// say "room A101 is taken". The member is optional and absent otherwise, which keeps every earlier response unchanged.
/// </summary>
public sealed class D42ProblemParamsTests
{
    private static async Task<JsonElement> BodyOfAsync(ProblemHttpResult result)
    {
        var services = new ServiceCollection().AddLogging().AddProblemDetails().BuildServiceProvider();
        var context = new DefaultHttpContext { RequestServices = services };
        context.Response.Body = new MemoryStream();

        await result.ExecuteAsync(context);

        context.Response.Body.Position = 0;
        return (await JsonDocument.ParseAsync(context.Response.Body)).RootElement.Clone();
    }

    [Fact]
    public async Task ParamsGivenByTheCallerAppearInTheBody()
    {
        var parameters = new Dictionary<string, string> { ["room"] = "A101", ["from"] = "2027-03-01T08:00" };

        var body = await BodyOfAsync(ProblemResults.Problem(409, ErrorCodes.BookingsBookingSlotTaken, "taken", parameters: parameters));

        body.GetProperty("code").GetString().Should().Be("bookings.booking.slot_taken");
        body.GetProperty("params").GetProperty("room").GetString().Should().Be("A101");
        body.GetProperty("params").GetProperty("from").GetString().Should().Be("2027-03-01T08:00");
    }

    [Fact]
    public async Task WithoutParamsTheMemberIsAbsent()
    {
        var body = await BodyOfAsync(ProblemResults.Problem(422, ErrorCodes.ValidationFailed, "invalid"));

        body.TryGetProperty("params", out _).Should().BeFalse();
    }

    [Fact]
    public async Task EmptyParamsAreOmitted()
    {
        var body = await BodyOfAsync(ProblemResults.Problem(422, ErrorCodes.ValidationFailed, parameters: new Dictionary<string, string>()));

        body.TryGetProperty("params", out _).Should().BeFalse();
    }

    [Fact]
    public async Task ErrorsAndParamsTravelTogether()
    {
        var errors = new Dictionary<string, string[]> { ["rows[3].room"] = ["unknown"] };

        var body = await BodyOfAsync(ProblemResults.Problem(
            422,
            ErrorCodes.ValidationFailed,
            errors: errors,
            parameters: new Dictionary<string, string> { ["row"] = "3" }));

        body.GetProperty("errors").GetProperty("rows[3].room")[0].GetString().Should().Be("unknown");
        body.GetProperty("params").GetProperty("row").GetString().Should().Be("3");
    }

    [Fact]
    public void TheContractTypeReadsParamsAndLeavesItNullWhenAbsent()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);

        var with = JsonSerializer.Deserialize<GenesisProblem>("""{"code":"x","traceId":"t","params":{"room":"A101"}}""", options)!;
        var without = JsonSerializer.Deserialize<GenesisProblem>("""{"code":"x","traceId":"t"}""", options)!;

        with.Params.Should().Equal(new Dictionary<string, string> { ["room"] = "A101" });
        without.Params.Should().BeNull();
        JsonSerializer.Serialize(without, options).Should().NotContain("params").And.Contain("\"code\"");
    }
}
