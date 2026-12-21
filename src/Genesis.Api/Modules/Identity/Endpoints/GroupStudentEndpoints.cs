using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Modules.Identity.Application;
using Genesis.Contracts.Errors;
using Genesis.Contracts.Identity;
using Microsoft.AspNetCore.Mvc;

namespace Genesis.Api.Modules.Identity.Endpoints;

/// <summary>Routes of the manual linking of students to student groups.</summary>
internal static class GroupStudentEndpoints
{
    private const long MaxBodyBytes = 4 * 1024;

    public static RouteGroupBuilder MapGroupStudentEndpoints(this RouteGroupBuilder v1)
    {
        v1.MapGet(
                "/groups/{groupId:guid}/students",
                async (Guid groupId, [FromServices] GroupStudentService students, CancellationToken ct) =>
                    (await students.ListAsync(groupId, ct)).ToHttpResult(dto => TypedResults.Ok(dto)))
            .WithName("listGroupStudents")
            .WithTags(MeEndpoints.Tag)
            .WithSummary("Lists the students of a group: members with an account and addresses waiting for a first sign-in.")
            .RequireAuthorization(Policies.GroupStudentsRead)
            .Produces<GroupStudentsDto>(StatusCodes.Status200OK)
            .ProducesGroupProblems();

        v1.MapPost(
                "/groups/{groupId:guid}/students",
                async (Guid groupId, [FromBody] GroupStudentAdd request, [FromServices] GroupStudentService students, CancellationToken ct) =>
                    (await students.AddAsync(groupId, request, ct)).ToHttpResult(dto => TypedResults.Ok(dto)))
            .WithName("addGroupStudent")
            .WithTags(MeEndpoints.Tag)
            .WithSummary("Adds a student to a group by e-mail address: linked at once when the student has an account, otherwise waiting for the first sign-in.")
            .RequireAuthorization(Policies.GroupStudentsWrite)
            .WithMetadata(new RequestSizeLimitAttribute(MaxBodyBytes))
            .Produces<GroupStudentAddResult>(StatusCodes.Status200OK)
            .ProducesGroupProblems()
            .Produces<GenesisProblem>(StatusCodes.Status422UnprocessableEntity, "application/problem+json");

        v1.MapDelete(
                "/groups/{groupId:guid}/students/{userId:guid}",
                async (Guid groupId, Guid userId, [FromServices] GroupStudentService students, CancellationToken ct) =>
                    (await students.RemoveMemberAsync(groupId, userId, ct)).ToHttpResult(_ => TypedResults.NoContent()))
            .WithName("removeGroupStudent")
            .WithTags(MeEndpoints.Tag)
            .WithSummary("Removes a student from a group; the student's next request sees the change.")
            .RequireAuthorization(Policies.GroupStudentsWrite)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesGroupProblems();

        // The address travels in the body, never in the URL, so it stays out of access logs, traces and browser history.
        v1.MapPost(
                "/groups/{groupId:guid}/students/pending/remove",
                async (Guid groupId, [FromBody] GroupStudentPendingRemove request, [FromServices] GroupStudentService students, CancellationToken ct) =>
                    (await students.RemovePendingAsync(groupId, request.Email, ct)).ToHttpResult(_ => TypedResults.NoContent()))
            .WithName("removePendingGroupStudent")
            .WithTags(MeEndpoints.Tag)
            .WithSummary("Removes an address that is waiting for a first sign-in from a group; the address is sent in the body.")
            .RequireAuthorization(Policies.GroupStudentsWrite)
            .WithMetadata(new RequestSizeLimitAttribute(MaxBodyBytes))
            .Produces(StatusCodes.Status204NoContent)
            .ProducesGroupProblems()
            .Produces<GenesisProblem>(StatusCodes.Status422UnprocessableEntity, "application/problem+json");

        return v1;
    }

    private static RouteHandlerBuilder ProducesGroupProblems(this RouteHandlerBuilder builder) =>
        builder
            .Produces<GenesisProblem>(StatusCodes.Status400BadRequest, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status401Unauthorized, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status403Forbidden, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status404NotFound, "application/problem+json");
}
