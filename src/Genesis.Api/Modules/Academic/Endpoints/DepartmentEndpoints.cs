using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Modules.Academic.Application;
using Genesis.Contracts.Academic;
using Microsoft.AspNetCore.Mvc;

namespace Genesis.Api.Modules.Academic.Endpoints;

/// <summary>Routes of the departments. There is no delete: a department is deactivated.</summary>
internal static class DepartmentEndpoints
{
    public static RouteGroupBuilder MapDepartmentEndpoints(this RouteGroupBuilder v1)
    {
        v1.MapGet(
                "/departments",
                async (
                    [FromQuery] Guid? faculty,
                    [FromQuery] bool? active,
                    HttpRequest request,
                    HttpResponse response,
                    [FromServices] Departments departments,
                    CancellationToken ct) =>
                    (await departments.ListAsync(faculty, active, request.QueryString.Value ?? string.Empty, ct))
                        .ToHttpResult(view => ConditionalGet.Respond(request, response, view.ETag, view.Items)))
            .WithName("listDepartments")
            .WithTags(AcademicEndpoints.Tag)
            .WithSummary("Lists the departments by code, optionally those of one host faculty or those active or not; answers 304 to a matching If-None-Match.")
            .Produces<DepartmentDto[]>(StatusCodes.Status200OK)
            .ProducesNotModified()
            .ProducesProblems(StatusCodes.Status401Unauthorized);

        v1.MapPost(
                "/departments",
                async ([FromBody] DepartmentCreate body, HttpResponse response, [FromServices] Departments departments, CancellationToken ct) =>
                    (await departments.CreateAsync(body, ct)).ToHttpResult(info =>
                    {
                        ConcurrencyHeaders.SetETag(response, info.ETag);
                        return TypedResults.Created($"/api/v1/departments/{info.Department.Id}", info.Department);
                    }))
            .WithName("createDepartment")
            .WithTags(AcademicEndpoints.Tag)
            .WithSummary("Creates a department; a code already used is 409.")
            .RequireAuthorization(Policies.AcademicReference)
            .WithMetadata(new RequestSizeLimitAttribute(AcademicEndpoints.MaxBodyBytes))
            .Produces<DepartmentDto>(StatusCodes.Status201Created)
            .ProducesProblems(
                StatusCodes.Status400BadRequest,
                StatusCodes.Status401Unauthorized,
                StatusCodes.Status403Forbidden,
                StatusCodes.Status409Conflict,
                StatusCodes.Status422UnprocessableEntity);

        v1.MapPatch(
                "/departments/{id:guid}",
                async (Guid id, [FromBody] DepartmentPatch patch, HttpRequest request, HttpResponse response, [FromServices] Departments departments, CancellationToken ct) =>
                    (await departments.PatchAsync(id, patch, request, ct)).ToHttpResult(
                        info =>
                        {
                            ConcurrencyHeaders.SetETag(response, info.ETag);
                            return TypedResults.Ok(info.Department);
                        },
                        response))
            .WithName("patchDepartment")
            .WithTags(AcademicEndpoints.Tag)
            .WithSummary("Changes the name, host faculty or active flag of a department; needs If-Match. Deactivating is the way to retire a department.")
            .RequireAuthorization(Policies.AcademicReference)
            .WithMetadata(new RequestSizeLimitAttribute(AcademicEndpoints.MaxBodyBytes))
            .Produces<DepartmentDto>(StatusCodes.Status200OK)
            .ProducesProblems(
                StatusCodes.Status400BadRequest,
                StatusCodes.Status401Unauthorized,
                StatusCodes.Status403Forbidden,
                StatusCodes.Status404NotFound,
                StatusCodes.Status412PreconditionFailed,
                StatusCodes.Status422UnprocessableEntity,
                StatusCodes.Status428PreconditionRequired);

        return v1;
    }
}
