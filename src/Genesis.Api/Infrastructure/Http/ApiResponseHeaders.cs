namespace Genesis.Api.Infrastructure.Http;

public static class ApiResponseHeaders
{
    private const string ApiPrefix = "/api/v1";

    /// <summary>Marks every <c>/api/v1</c> response as non-cacheable and non-sniffable, error responses included.</summary>
    public static IApplicationBuilder UseApiResponseHeaders(this IApplicationBuilder app) =>
        app.Use((context, next) =>
        {
            if (context.Request.Path.StartsWithSegments(ApiPrefix, StringComparison.OrdinalIgnoreCase))
            {
                context.Response.OnStarting(static state =>
                {
                    var response = (HttpResponse)state;
                    response.Headers.XContentTypeOptions = "nosniff";
                    response.Headers.CacheControl = "no-store";
                    return Task.CompletedTask;
                }, context.Response);
            }

            return next(context);
        });
}
