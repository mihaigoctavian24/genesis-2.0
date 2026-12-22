namespace Genesis.Api.Infrastructure.Idempotency;

/// <summary>Marks an endpoint that honours <c>Idempotency-Key</c>; read by the buffering middleware and the OpenAPI transformer.</summary>
internal sealed class IdempotentEndpointMetadata
{
    public static IdempotentEndpointMetadata Instance { get; } = new();

    private IdempotentEndpointMetadata()
    {
    }
}

public static class IdempotencySetup
{
    /// <summary>Registers the store that keeps the responses of idempotent operations; call where the persistence is registered.</summary>
    public static IServiceCollection AddGenesisIdempotency(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddScoped<IIdempotencyStore, IdempotencyStore>();
        return services;
    }

    /// <summary>
    /// Buffers the request body of the endpoints marked with <see cref="WithIdempotency"/> when the caller sends an
    /// <c>Idempotency-Key</c>, so the filter can fingerprint the raw JSON after the framework has bound it. Place it after routing.
    /// </summary>
    public static IApplicationBuilder UseGenesisIdempotency(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        return app.Use((context, next) =>
        {
            if (context.GetEndpoint()?.Metadata.GetMetadata<IdempotentEndpointMetadata>() is not null
                && context.Request.Headers.ContainsKey(IdempotencyFilter.HeaderName)
                && !IdempotencyFilter.IsMultipart(context.Request))
            {
                context.Request.EnableBuffering();
            }

            return next(context);
        });
    }

    /// <summary>Makes the endpoint honour <c>Idempotency-Key</c> (see <see cref="IdempotencyFilter"/>) and documents the header in the contract.</summary>
    public static RouteHandlerBuilder WithIdempotency(this RouteHandlerBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder.WithMetadata(IdempotentEndpointMetadata.Instance).AddEndpointFilter<IdempotencyFilter>();
    }
}
