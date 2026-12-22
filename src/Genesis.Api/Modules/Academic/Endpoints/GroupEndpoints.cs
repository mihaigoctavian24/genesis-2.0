using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Academic.Application;
using Genesis.Contracts.Academic;
using Microsoft.AspNetCore.Mvc;

namespace Genesis.Api.Modules.Academic.Endpoints;

/// <summary>Routes of the student-group tree.</summary>
internal static class GroupEndpoints
{
    public static RouteGroupBuilder MapGroupEndpoints(this RouteGroupBuilder v1)
    {
        v1.MapGet(
                "/groups",
                async (
                    [FromQuery] Guid? program,
                    [FromQuery] Guid? academicYear,
                    [FromQuery] bool? tree,
                    [FromQuery] bool? leavesOnly,
                    HttpRequest request,
                    HttpResponse response,
                    [FromServices] Groups groups,
                    CancellationToken ct) =>
                {
                    if (tree == true)
                    {
                        if (program is not { } treeProgram || academicYear is not { } treeYear || leavesOnly == true)
                        {
                            return ProblemResults.Problem(
                                StatusCodes.Status400BadRequest,
                                ErrorCodes.MalformedRequest,
                                "A tree names its program and academic year and does not combine with leavesOnly.");
                        }

                        return (await groups.TreeAsync(treeProgram, treeYear, ct))
                            .ToHttpResult(view => ConditionalGet.Respond(request, response, view.ETag, view.Tree));
                    }

                    return (await groups.ListAsync(program, academicYear, leavesOnly == true, request.QueryString.Value ?? string.Empty, ct))
                        .ToHttpResult(view => ConditionalGet.Respond(request, response, view.ETag, view.Items));
                })
            .WithName("listGroups")
            .WithTags(AcademicEndpoints.Tag)
            .WithSummary("Lists the groups, optionally of one program and academic year or only the leaves; with tree=true, the tree year, series, group, subgroup with the effective sizes. Answers 304 to a matching If-None-Match.")
            .Produces<GroupDto[]>(StatusCodes.Status200OK)
            .Produces<GroupTreeDto>(StatusCodes.Status200OK)
            .ProducesNotModified()
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status401Unauthorized, StatusCodes.Status404NotFound);

        v1.MapPost(
                "/groups",
                async ([FromBody] GroupCreate body, HttpResponse response, [FromServices] Groups groups, CancellationToken ct) =>
                    (await groups.CreateAsync(body, ct)).ToHttpResult(info =>
                    {
                        ConcurrencyHeaders.SetETag(response, info.ETag);
                        return TypedResults.Created($"/api/v1/groups/{info.Group.Id}", info.Group);
                    }))
            .WithName("createGroup")
            .WithTags(AcademicEndpoints.Tag)
            .WithSummary("Adds a node to the group tree of a program the caller manages; a leaf needs a size, a child has the level right below its parent.")
            .RequireAuthorization(Policies.AcademicStructureWrite)
            .WithMetadata(new RequestSizeLimitAttribute(AcademicEndpoints.MaxBodyBytes))
            .Produces<GroupDto>(StatusCodes.Status201Created)
            .ProducesProblems(
                StatusCodes.Status400BadRequest,
                StatusCodes.Status401Unauthorized,
                StatusCodes.Status403Forbidden,
                StatusCodes.Status409Conflict,
                StatusCodes.Status422UnprocessableEntity);

        v1.MapPatch(
                "/groups/{id:guid}",
                async (Guid id, [FromBody] GroupPatch patch, HttpRequest request, HttpResponse response, [FromServices] Groups groups, CancellationToken ct) =>
                    (await groups.PatchAsync(id, patch, request, ct)).ToHttpResult(
                        info =>
                        {
                            ConcurrencyHeaders.SetETag(response, info.ETag);
                            return TypedResults.Ok(info.Group);
                        },
                        response))
            .WithName("patchGroup")
            .WithTags(AcademicEndpoints.Tag)
            .WithSummary("Changes the code, label or size of a node of a program the caller manages; needs If-Match.")
            .RequireAuthorization(Policies.AcademicStructureWrite)
            .WithMetadata(new RequestSizeLimitAttribute(AcademicEndpoints.MaxBodyBytes))
            .Produces<GroupDto>(StatusCodes.Status200OK)
            .ProducesProblems(
                StatusCodes.Status400BadRequest,
                StatusCodes.Status401Unauthorized,
                StatusCodes.Status403Forbidden,
                StatusCodes.Status404NotFound,
                StatusCodes.Status409Conflict,
                StatusCodes.Status412PreconditionFailed,
                StatusCodes.Status422UnprocessableEntity,
                StatusCodes.Status428PreconditionRequired);

        v1.MapDelete(
                "/groups/{id:guid}",
                async (Guid id, HttpRequest request, HttpResponse response, [FromServices] Groups groups, CancellationToken ct) =>
                    (await groups.DeleteAsync(id, request, ct)).ToHttpResult(_ => TypedResults.NoContent(), response))
            .WithName("deleteGroup")
            .WithTags(AcademicEndpoints.Tag)
            .WithSummary("Deletes a node of a program the caller manages; needs If-Match. A node with children is 409 academic.group.has_children, one that bookings, sections, audiences or students refer to is 409 academic.group.has_commitments.")
            .RequireAuthorization(Policies.AcademicStructureWrite)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblems(
                StatusCodes.Status400BadRequest,
                StatusCodes.Status401Unauthorized,
                StatusCodes.Status403Forbidden,
                StatusCodes.Status404NotFound,
                StatusCodes.Status409Conflict,
                StatusCodes.Status412PreconditionFailed,
                StatusCodes.Status428PreconditionRequired);

        return v1;
    }
}
