using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;

namespace Genesis.Database.Tests.Identity.Infrastructure;

/// <summary>
/// A route that exists only in the test host: it loads one <c>timetable_version</c> row with a raw read and answers through
/// <see cref="IFacultyScopeAuthorizer"/>, the way a timetable module's detail endpoint will (D-22). It is never part of the
/// production app or of the OpenAPI contract.
/// </summary>
internal static class TestOnlyVersionEndpoint
{
    public const string Route = "/api/v1/__test/versions/{id:guid}";

    public static void Map(IEndpointRouteBuilder endpoints) =>
        endpoints.MapGet(
            Route,
            async (Guid id, ICallerContext caller, IRlsContextProvider rls, IUnitOfWork unitOfWork, IFacultyScopeAuthorizer authorizer, CancellationToken ct) =>
            {
                await caller.GetRlsContextAsync(ct);
                await using var scope = await unitOfWork.BeginAsync(rls.Current, ct);
                await using var command = new NpgsqlCommand(
                    "SELECT faculty_id, status FROM genesis.timetable_version WHERE id = $1",
                    scope.Connection,
                    scope.Transaction);
                command.Parameters.Add(new NpgsqlParameter { Value = id });
                await using var reader = await command.ExecuteReaderAsync(ct);
                if (!await reader.ReadAsync(ct))
                {
                    return UndisclosedResource.NotFound();
                }

                var faculty = reader.GetGuid(0);
                var published = reader.GetString(1) == "published";
                return await authorizer.CanReadDetailAsync(faculty, published, ct)
                    ? Results.Ok(new VersionView(id, faculty, reader.GetString(1)))
                    : UndisclosedResource.NotFound();
            }).RequireAuthorization();

    internal sealed record VersionView(Guid Id, Guid FacultyId, string Status);
}
