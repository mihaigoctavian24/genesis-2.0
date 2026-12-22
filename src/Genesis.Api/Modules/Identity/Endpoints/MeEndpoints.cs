using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Modules.Identity.Application;
using Genesis.Contracts.Errors;
using Genesis.Contracts.Identity;
using Microsoft.AspNetCore.Mvc;

namespace Genesis.Api.Modules.Identity.Endpoints;

public static class MeEndpoints
{
    internal const string Tag = "Identity";

    public static RouteGroupBuilder MapIdentityEndpoints(this RouteGroupBuilder v1)
    {
        v1.MapGet("/me", async ([FromServices] MeService me, CancellationToken ct) =>
                (await me.GetAsync(ct)).ToHttpResult(dto => TypedResults.Ok(dto)))
            .WithName("getMe")
            .Produces<MeDto>(StatusCodes.Status200OK)
            .Produces<GenesisProblem>(StatusCodes.Status401Unauthorized, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status403Forbidden, "application/problem+json")
            .WithTags(Tag)
            .WithSummary("Returns the authenticated caller, creating the account on the first sign-in when the institution's rules allow it.");

        v1.MapPatch("/me", async ([FromBody] MeUpdate request, [FromServices] MeService me, CancellationToken ct) =>
                (await me.UpdateAsync(request, ct)).ToHttpResult(dto => TypedResults.Ok(dto)))
            .WithName("updateMe")
            .Produces<MeDto>(StatusCodes.Status200OK)
            .Produces<GenesisProblem>(StatusCodes.Status400BadRequest, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status401Unauthorized, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status403Forbidden, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")
            .WithTags(Tag)
            .WithSummary("Changes the caller's language or display name.");

        v1.MapPost("/me/privacy-notice", async ([FromBody] PrivacyNoticeConfirmation request, [FromServices] MeService me, CancellationToken ct) =>
                (await me.ConfirmPrivacyNoticeAsync(request, ct)).ToHttpResult(dto => TypedResults.Ok(dto)))
            .WithName("confirmPrivacyNotice")
            .RequireAuthorization(Policies.PrivacyNoticeConfirm)
            .Produces<MeDto>(StatusCodes.Status200OK)
            .Produces<GenesisProblem>(StatusCodes.Status401Unauthorized, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status403Forbidden, "application/problem+json")
            .Produces<GenesisProblem>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")
            .WithTags(Tag)
            .WithSummary("Confirms the current version of the privacy notice for the caller; confirming it again changes nothing.");

        return v1.MapInstitutionEndpoints().MapInvitationEndpoints().MapUserEndpoints().MapGroupStudentEndpoints();
    }
}
