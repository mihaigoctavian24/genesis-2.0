using Microsoft.OpenApi;

namespace Genesis.Api.Infrastructure.OpenApi;

public static class OpenApiSetup
{
    public const string DocumentName = "v1";

    /// <summary>Registers the OpenAPI 3.1 document that is also generated at build time into <c>contracts/openapi.json</c>.</summary>
    public static IServiceCollection AddGenesisOpenApi(this IServiceCollection services)
    {
        services.AddOpenApi(DocumentName, options =>
        {
            options.OpenApiVersion = OpenApiSpecVersion.OpenApi3_1;
            options.AddDocumentTransformer((document, _, _) =>
            {
                document.Info.Title = "GENESIS 2.0 API";
                document.Info.Version = "v1";
                return Task.CompletedTask;
            });
            options.AddDocumentTransformer<BearerSecuritySchemeTransformer>();
            options.AddOperationTransformer<ProblemSchemaTransformer>();
            options.AddOperationTransformer<AnonymousOperationTransformer>();
            options.AddOperationTransformer<IdempotencyKeyOperationTransformer>();
        });

        return services;
    }
}
