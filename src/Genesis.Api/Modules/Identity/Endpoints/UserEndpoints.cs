using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Infrastructure.RateLimiting;
using Genesis.Api.Modules.Identity.Application;
using Genesis.Contracts;
using Genesis.Contracts.Errors;
using Genesis.Contracts.Identity;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Genesis.Api.Modules.Identity.Endpoints;

/// <summary>Routes of account administration.</summary>
internal static class UserEndpoints
{
    private const long MaxBodyBytes = 16 * 1024;

    public static RouteGroupBuilder MapUserEndpoints(this RouteGroupBuilder v1)
    {
        v1.MapGet(
                "/users",
                async (
                    [FromQuery] string? status,
                    [FromQuery] string? role,
                    [FromQuery] Guid? faculty,
                    [FromQuery] string? q,
                    [FromQuery] string? cursor,
                    [FromQuery] int? limit,
                    [FromServices] UserService users,
                    CancellationToken ct) =>
                    (await users.ListAsync(new UserQuery(status, role, faculty, q, cursor, limit), ct)).ToHttpResult(page => TypedResults.Ok(page)))
            .WithName("listUsers")
            .WithTags(MeEndpoints.Tag)
            .WithSummary("Lists accounts with their roles, newest first, filtered by status, role, faculty or text.")
            .RequireAuthorization(Policies.UsersManage)
            .Produces<Page<UserDto>>(StatusCodes.Status200OK)
            .ProducesAdminProblems()
            .Produces<GenesisProblem>(StatusCodes.Status422UnprocessableEntity, "application/problem+json");

        v1.MapGet("/users/{id:guid}", async (Guid id, HttpResponse response, [FromServices] UserService users, CancellationToken ct) =>
                (await users.GetAsync(id, ct)).ToHttpResult(view => Ok(response, view)))
            .WithName("getUser")
            .WithTags(MeEndpoints.Tag)
            .WithSummary("Returns one account with its roles and its entity tag.")
            .RequireAuthorization(Policies.UsersManage)
            .Produces<UserDto>(StatusCodes.Status200OK)
            .ProducesAdminProblems()
            .Produces<GenesisProblem>(StatusCodes.Status404NotFound, "application/problem+json");

        v1.MapPut(
                "/users/{id:guid}/roles",
                async (Guid id, [FromBody] UserRolesUpdate request, HttpRequest http, HttpResponse response, [FromServices] UserService users, CancellationToken ct) =>
                    (await users.ReplaceRolesAsync(id, request, http, ct)).ToHttpResult(view => Ok(response, view), response))
            .WithName("replaceUserRoles")
            .WithTags(MeEndpoints.Tag)
            .WithSummary("Replaces the whole set of roles of an account; needs If-Match and takes effect on the account's next request.")
            .RequireAuthorization(Policies.UsersManage)
            .RequireRateLimiting(RateLimitSetup.AuthSensitive)
            .WithMetadata(new RequestSizeLimitAttribute(MaxBodyBytes))
            .Produces<UserDto>(StatusCodes.Status200OK)
            .ProducesAdminProblems()
            .Produces<GenesisProblem>(StatusCodes.Status404NotFound, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status409Conflict, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status412PreconditionFailed, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status428PreconditionRequired, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status429TooManyRequests, "application/problem+json");

        v1.MapPost(
                "/users/{id:guid}/suspend",
                async (Guid id, HttpResponse response, [FromServices] UserService users, CancellationToken ct, [FromBody] UserStatusChange? request = null) =>
                    (await users.SuspendAsync(id, request, ct)).ToHttpResult(view => Ok(response, view)))
            .WithName("suspendUser")
            .WithTags(MeEndpoints.Tag)
            .WithSummary("Suspends an active account; its roles are kept and its next request is refused.")
            .RequireAuthorization(Policies.UsersManage)
            .WithMetadata(new RequestSizeLimitAttribute(MaxBodyBytes))
            .Produces<UserDto>(StatusCodes.Status200OK)
            .ProducesStatusChangeProblems();

        v1.MapPost(
                "/users/{id:guid}/reactivate",
                async (Guid id, HttpResponse response, [FromServices] UserService users, CancellationToken ct) =>
                    (await users.ReactivateAsync(id, null, ct)).ToHttpResult(view => Ok(response, view)))
            .WithName("reactivateUser")
            .WithTags(MeEndpoints.Tag)
            .WithSummary("Makes a suspended account active again; a deactivated account cannot be reactivated.")
            .RequireAuthorization(Policies.UsersManage)
            .Produces<UserDto>(StatusCodes.Status200OK)
            .ProducesStatusChangeProblems();

        v1.MapPost(
                "/users/{id:guid}/deactivate",
                async (Guid id, [FromServices] UserService users, CancellationToken ct, [FromBody] UserStatusChange? request = null) =>
                    (await users.DeactivateAsync(id, request, ct)).ToHttpResult(_ => TypedResults.NoContent()))
            .WithName("deactivateUser")
            .WithTags(MeEndpoints.Tag)
            .WithSummary("Deactivates an account for good: the roles and the audit history stay, every request of the account is refused.")
            .RequireAuthorization(Policies.UsersManage)
            .WithMetadata(new RequestSizeLimitAttribute(MaxBodyBytes))
            .Produces(StatusCodes.Status204NoContent)
            .ProducesStatusChangeProblems();

        return v1;
    }

    private static Ok<UserDto> Ok(HttpResponse response, UserService.View view)
    {
        ConcurrencyHeaders.SetETag(response, view.ETag);
        return TypedResults.Ok(view.User);
    }

    private static RouteHandlerBuilder ProducesAdminProblems(this RouteHandlerBuilder builder) =>
        builder
            .Produces<GenesisProblem>(StatusCodes.Status400BadRequest, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status401Unauthorized, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status403Forbidden, "application/problem+json");

    private static RouteHandlerBuilder ProducesStatusChangeProblems(this RouteHandlerBuilder builder) =>
        builder
            .ProducesAdminProblems()
            .Produces<GenesisProblem>(StatusCodes.Status404NotFound, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status409Conflict, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status422UnprocessableEntity, "application/problem+json");
}
