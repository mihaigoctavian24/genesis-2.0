using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Modules.Rules.Public;
using Genesis.Contracts.Errors;
using Genesis.Contracts.Rules;
using Microsoft.AspNetCore.Mvc;

namespace Genesis.Api.Modules.Rules.Endpoints;

/// <summary>Routes of the Rules module under <c>/api/v1</c>.</summary>
public static class RuleEndpoints
{
    internal const string Tag = "Rules";

    /// <summary>Largest body a Rules write accepts: 64 KB.</summary>
    internal const long MaxBodyBytes = 64 * 1024;

    /// <summary>Maps the Rules routes onto the version group.</summary>
    public static RouteGroupBuilder MapRuleEndpoints(this RouteGroupBuilder v1)
    {
        v1.MapGet(
                "/rule-types",
                (HttpRequest request, HttpResponse response) =>
                    ConditionalGet.Respond(request, response, Application.Rules.Types.ETag, Application.Rules.Types.Types))
            .WithName("listRuleTypes")
            .WithTags(Tag)
            .WithSummary("Lists the types of scheduling rules with the target kinds they accept, the strength they fix and the JSON schema of their parameters. Answers 304 to a matching If-None-Match.")
            .Produces<RuleTypeDto[]>(StatusCodes.Status200OK)
            .ProducesNotModified()
            .ProducesProblems(StatusCodes.Status401Unauthorized);

        v1.MapGet(
                "/rules",
                async (
                    [FromQuery] Guid? semester,
                    [FromQuery] string? targetKind,
                    [FromQuery] Guid? targetId,
                    [FromQuery] Guid? faculty,
                    [FromQuery] string? strength,
                    HttpRequest request,
                    HttpResponse response,
                    [FromServices] Application.Rules rules,
                    CancellationToken ct) =>
                    (await rules.ListAsync(new RuleQuery(semester, targetKind, targetId, faculty, strength), request.QueryString.Value ?? string.Empty, ct))
                        .ToHttpResult(info => ConditionalGet.Respond(request, response, info.ETag, info.List)))
            .WithName("listRules")
            .WithTags(Tag)
            .WithSummary("Lists the rules of a semester the caller may see: the general secretariat all, a faculty secretariat those of its faculty and those on teachers affiliated with it, a teacher those on themselves. Each rule carries the contradictions it is part of; for one teacher the answer also carries the combined constraints. Answers 304 to a matching If-None-Match.")
            .RequireAuthorization(Policies.RulesRead)
            .Produces<RuleListDto>(StatusCodes.Status200OK)
            .ProducesNotModified()
            .ProducesProblems(
                StatusCodes.Status400BadRequest,
                StatusCodes.Status401Unauthorized,
                StatusCodes.Status403Forbidden,
                StatusCodes.Status404NotFound);

        v1.MapGet(
                "/rules/{id:guid}",
                async (Guid id, HttpRequest request, HttpResponse response, [FromServices] Application.Rules rules, CancellationToken ct) =>
                    (await rules.GetAsync(id, ct)).ToHttpResult(info => ConditionalGet.Respond(request, response, info.ETag, info.Rule)))
            .WithName("getRule")
            .WithTags(Tag)
            .WithSummary("Returns one rule with its contradictions and the entity tag a change needs in If-Match; a rule the caller may not see is 404. Answers 304 to a matching If-None-Match.")
            .RequireAuthorization(Policies.RulesRead)
            .Produces<RuleDto>(StatusCodes.Status200OK)
            .ProducesNotModified()
            .ProducesProblems(
                StatusCodes.Status401Unauthorized,
                StatusCodes.Status403Forbidden,
                StatusCodes.Status404NotFound);

        v1.MapPost(
                "/rules",
                async ([FromBody] RuleCreate body, HttpResponse response, [FromServices] Application.Rules rules, CancellationToken ct) =>
                    (await rules.CreateAsync(body, ct)).ToHttpResult(info =>
                    {
                        ConcurrencyHeaders.SetETag(response, info.ETag);
                        return TypedResults.Created($"/api/v1/rules/{info.Result.Rule.Id}", info.Result);
                    }))
            .WithName("createRule")
            .WithTags(Tag)
            .WithSummary("Adds a rule of the caller's faculty. The answer carries the estimated impact of a temporal rule and the warnings: a contradiction with another hard rule of the same target, and the notice that a teacher's rule holds for every faculty the teacher belongs to. The rule is saved either way.")
            .RequireAuthorization(Policies.RulesWrite)
            .WithMetadata(new RequestSizeLimitAttribute(MaxBodyBytes))
            .Produces<RuleWriteResultDto>(StatusCodes.Status201Created)
            .ProducesProblems(
                StatusCodes.Status400BadRequest,
                StatusCodes.Status401Unauthorized,
                StatusCodes.Status403Forbidden,
                StatusCodes.Status404NotFound,
                StatusCodes.Status409Conflict,
                StatusCodes.Status422UnprocessableEntity);

        v1.MapPatch(
                "/rules/{id:guid}",
                async (Guid id, [FromBody] RulePatch patch, HttpRequest request, HttpResponse response, [FromServices] Application.Rules rules, CancellationToken ct) =>
                    (await rules.PatchAsync(id, patch, request, ct)).ToHttpResult(
                        info =>
                        {
                            ConcurrencyHeaders.SetETag(response, info.ETag);
                            return TypedResults.Ok(info.Result);
                        },
                        response))
            .WithName("patchRule")
            .WithTags(Tag)
            .WithSummary("Changes the parameters, strength, weight, activity or note of a rule of the caller's faculty; needs If-Match. The answer carries the same warnings and impact as the create.")
            .RequireAuthorization(Policies.RulesWrite)
            .WithMetadata(new RequestSizeLimitAttribute(MaxBodyBytes))
            .Produces<RuleWriteResultDto>(StatusCodes.Status200OK)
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
                "/rules/{id:guid}",
                async (Guid id, HttpRequest request, HttpResponse response, [FromServices] Application.Rules rules, CancellationToken ct) =>
                    (await rules.DeleteAsync(id, request, ct)).ToHttpResult(_ => TypedResults.NoContent(), response))
            .WithName("deleteRule")
            .WithTags(Tag)
            .WithSummary("Deletes a rule of the caller's faculty; needs If-Match.")
            .RequireAuthorization(Policies.RulesWrite)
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

    /// <summary>Documents the problem responses a Rules route can answer with.</summary>
    internal static RouteHandlerBuilder ProducesProblems(this RouteHandlerBuilder builder, params int[] statuses)
    {
        ArgumentNullException.ThrowIfNull(builder);
        foreach (var status in statuses)
        {
            builder.Produces<GenesisProblem>(status, "application/problem+json");
        }

        return builder;
    }
}
