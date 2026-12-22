namespace Genesis.Api.Infrastructure.Http;

/// <summary>The conditional <c>GET</c> of a resource that carries an entity tag.</summary>
internal static class ConditionalGet
{
    /// <summary>
    /// <c>200</c> with <paramref name="body"/> and the <c>ETag</c>, or <c>304</c> without a body when the request's
    /// <c>If-None-Match</c> names <paramref name="tag"/>.
    /// </summary>
    public static IResult Respond<T>(HttpRequest request, HttpResponse response, string tag, T body)
    {
        if (ConcurrencyHeaders.NotModified(request, tag))
        {
            return ConcurrencyHeaders.NotModifiedResult(response, tag);
        }

        ConcurrencyHeaders.SetETag(response, tag);
        return TypedResults.Ok(body);
    }

    /// <summary>Documents the <c>304</c> a conditional <c>GET</c> can answer.</summary>
    public static RouteHandlerBuilder ProducesNotModified(this RouteHandlerBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder.Produces(StatusCodes.Status304NotModified);
    }
}
