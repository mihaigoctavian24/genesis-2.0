namespace Genesis.Api.Infrastructure.Http;

public static class ApiResponseHeaders
{
    private const string ApiPrefix = "/api/v1";

    /// <summary>
    /// Marks every <c>/api/v1</c> response as non-sniffable and, unless the endpoint chose its caching (a read with an entity tag
    /// answers <c>private, no-cache</c>, see <see cref="ConcurrencyHeaders.SetETag"/>), as non-cacheable, error responses included.
    /// </summary>
    public static IApplicationBuilder UseApiResponseHeaders(this IApplicationBuilder app) =>
        app.Use((context, next) =>
        {
            if (context.Request.Path.StartsWithSegments(ApiPrefix, StringComparison.OrdinalIgnoreCase))
            {
                context.Response.OnStarting(static state =>
                {
                    var response = (HttpResponse)state;
                    response.Headers.XContentTypeOptions = "nosniff";
                    if (response.StatusCode >= StatusCodes.Status400BadRequest
                        || response.Headers.CacheControl.ToString() != ConcurrencyHeaders.RevalidateCacheControl)
                    {
                        response.Headers.CacheControl = "no-store";
                    }
                    return Task.CompletedTask;
                }, context.Response);
            }

            return next(context);
        });
}
