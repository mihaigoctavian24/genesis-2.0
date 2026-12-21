using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Genesis.Api.Infrastructure.OpenApi;

/// <summary>Declares the JWT bearer scheme, requires it on every <c>/api/v1</c> operation that does not allow anonymous callers and keeps non-API paths out of the contract.</summary>
internal sealed class BearerSecuritySchemeTransformer : IOpenApiDocumentTransformer
{
    private const string SchemeName = "Bearer";
    private const string ApiPrefix = "/api/v1";

    public Task TransformAsync(OpenApiDocument document, OpenApiDocumentTransformerContext context, CancellationToken cancellationToken)
    {
        document.Components ??= new OpenApiComponents();
        document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
        document.Components.SecuritySchemes[SchemeName] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT",
        };

        foreach (var path in document.Paths.Keys.Where(p => !p.StartsWith(ApiPrefix, StringComparison.Ordinal)).ToList())
        {
            document.Paths.Remove(path);
        }

        foreach (var operation in document.Paths.SelectMany(p => p.Value.Operations?.Values ?? Enumerable.Empty<OpenApiOperation>()))
        {
            // An operation that allows anonymous callers already carries an empty requirement list and keeps it.
            if (operation.Security is not null)
            {
                continue;
            }

            operation.Security = [];
            operation.Security.Add(new OpenApiSecurityRequirement
            {
                [new OpenApiSecuritySchemeReference(SchemeName, document)] = [],
            });
        }

        return Task.CompletedTask;
    }
}
