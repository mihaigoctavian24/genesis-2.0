using Genesis.Contracts.Errors;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Genesis.Api.Infrastructure.OpenApi;

/// <summary>Documents every 4xx and 5xx response as <c>application/problem+json</c> carrying <see cref="GenesisProblem"/>.</summary>
internal sealed class ProblemSchemaTransformer : IOpenApiOperationTransformer
{
    private const string ProblemMediaType = "application/problem+json";

    public async Task TransformAsync(OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken cancellationToken)
    {
        if (operation.Responses is null)
        {
            return;
        }

        foreach (var (status, response) in operation.Responses)
        {
            if (!IsError(status) || response is not OpenApiResponse concrete)
            {
                continue;
            }

            // Registers GenesisProblem under components/schemas; responses point at it by reference.
            await context.GetOrCreateSchemaAsync(typeof(GenesisProblem), cancellationToken: cancellationToken);
            var schema = new OpenApiSchemaReference(nameof(GenesisProblem), context.Document);
            concrete.Content = new Dictionary<string, IOpenApiMediaType>
            {
                [ProblemMediaType] = new OpenApiMediaType { Schema = schema },
            };
        }
    }

    private static bool IsError(string status) => status.Length > 0 && status[0] is '4' or '5';
}
