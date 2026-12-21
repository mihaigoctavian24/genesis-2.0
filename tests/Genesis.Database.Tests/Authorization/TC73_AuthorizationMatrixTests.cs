using System.Net;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Contracts.Errors;
using Genesis.Database.Tests.Identity.Infrastructure;

namespace Genesis.Database.Tests.Authorization;

/// <summary>
/// TC-73 (D-23): every row of <c>authorization-matrix.yaml</c> is sent to the real API (bearer authentication against a
/// test JWKS, the real caller snapshot reader, PostgreSQL) as a caller of the row's role, assurance level and relation, and
/// the answer is the one the row declares. A refused request on an endpoint that writes also leaves the tables it could
/// write exactly as they were (T-04-46). SRS-IAM-06 (matrix by role and owning faculty), SRS-IAM-07 (other faculties see
/// nothing of what they may not read), SRS-IAM-10 (administrators and the general secretariat need a second factor).
/// </summary>
public sealed class TC73_AuthorizationMatrixTests(MatrixFixtures fixtures) : IClassFixture<MatrixFixtures>
{
    private static readonly IReadOnlyList<MatrixEndpoint> Endpoints = AuthorizationMatrix.LoadFile();

    public static TheoryData<string> Rows()
    {
        var data = new TheoryData<string>();
        foreach (var matrixCase in AuthorizationMatrix.Cases(Endpoints))
        {
            data.Add(matrixCase.Name);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Rows))]
    public async Task Every_row_of_the_matrix_holds(string name)
    {
        var matrixCase = AuthorizationMatrix.Cases(Endpoints).Single(c => c.Name == name);
        var endpoint = Endpoints.Single(e => e.Id == matrixCase.OperationId);
        var refusal = matrixCase.Expected != MatrixOutcome.Allow;

        var prepared = await fixtures.PrepareAsync(endpoint, matrixCase);
        using var client = prepared.Client;
        using var message = prepared.Message;
        var before = refusal && endpoint.Mutates ? await fixtures.FingerprintAsync(endpoint.Writes) : null;

        using var response = await client.SendAsync(message, TestContext.Current.CancellationToken);

        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        // The answer must come from the endpoint the row names: a route typo or a changed template would otherwise reach
        // the fallback, whose 401 and 404 look like the expected refusals.
        response.Headers.TryGetValues(IdentityApiFactory.EndpointHeader, out var served).Should().BeTrue(
            because: $"the request {message.Method} {message.RequestUri} matched no endpoint ({(int)response.StatusCode} {body})");
        served!.Single().Should().Be(matrixCase.OperationId);

        switch (matrixCase.Expected)
        {
            case MatrixOutcome.Allow:
                ((int)response.StatusCode).Should().Be(endpoint.SuccessStatus, because: body);
                break;
            case MatrixOutcome.Deny:
                // Refused for the role, not because the caller is unknown, suspended or anything else.
                response.StatusCode.Should().Be(HttpStatusCode.Forbidden, because: body);
                (await CodeAsync(response, body)).Should().Be(matrixCase.ExpectedCode ?? ErrorCodes.Forbidden, because: body);
                break;
            case MatrixOutcome.Mfa:
                response.StatusCode.Should().Be(HttpStatusCode.Forbidden, because: body);
                (await CodeAsync(response, body)).Should().Be(ErrorCodes.AuthMfaRequired);
                break;
            case MatrixOutcome.Hidden:
                response.StatusCode.Should().Be(HttpStatusCode.NotFound, because: body);
                response.Content.Headers.ContentType?.MediaType.Should().Be("application/problem+json");
                break;
            case MatrixOutcome.Unauthenticated:
                response.StatusCode.Should().Be(HttpStatusCode.Unauthorized, because: body);
                break;
            default:
                throw new InvalidOperationException($"Unhandled outcome {matrixCase.Expected}.");
        }

        if (before is not null)
        {
            (await fixtures.FingerprintAsync(endpoint.Writes)).Should().Equal(before, because: "a refused request writes nothing");
        }
    }

    private static Task<string?> CodeAsync(HttpResponseMessage response, string body)
    {
        response.Content.Headers.ContentType?.MediaType.Should().Be("application/problem+json", because: body);
        return Task.FromResult(System.Text.Json.JsonSerializer.Deserialize<GenesisProblem>(body, System.Text.Json.JsonSerializerOptions.Web)?.Code);
    }
}
