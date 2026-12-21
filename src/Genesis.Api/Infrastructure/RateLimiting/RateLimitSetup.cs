using System.Globalization;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Infrastructure.ProblemDetails;
using Microsoft.Extensions.Options;

namespace Genesis.Api.Infrastructure.RateLimiting;

/// <summary>Requests allowed per minute for each partition, bound from <c>RateLimiting</c>.</summary>
public sealed class RateLimitSettings
{
    public const string SectionName = "RateLimiting";

    /// <summary>Every call under <c>/api/v1</c>, per signed-in user.</summary>
    public int DefaultPerMinute { get; set; } = 600;

    /// <summary>The routes that change who may do what, per signed-in user.</summary>
    public int AuthSensitivePerMinute { get; set; } = 30;

    /// <summary>The routes anyone may call, per client address.</summary>
    public int AnonPerMinute { get; set; } = 120;

    /// <summary>The identity provider's sign-up hook, per client address.</summary>
    public int HookPerMinute { get; set; } = 600;

    /// <summary>The import routes, per signed-in user and per hour.</summary>
    public int ImportsPerHour { get; set; } = 10;
}

public static class RateLimitSetup
{
    public const string Default = "default";
    public const string AuthSensitive = "auth-sensitive";
    public const string Anon = "anon";
    public const string Hook = "hook";
    public const string Imports = "imports";

    private static readonly TimeSpan Window = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan ImportsWindow = TimeSpan.FromHours(1);

    /// <summary>
    /// Adds the limiter policies. Signed-in callers are partitioned by their validated <c>sub</c> claim and everyone else by the
    /// connection address (already corrected by the trusted forwarded headers); no partition key comes from request text.
    /// The limits are read per request, so configuration added after the builder is created is honoured.
    /// </summary>
    public static WebApplicationBuilder AddGenesisRateLimiting(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Services.AddOptions<RateLimitSettings>().BindConfiguration(RateLimitSettings.SectionName);
        builder.Services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = async (context, ct) =>
            {
                var response = context.HttpContext.Response;
                var seconds = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter)
                    ? Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds))
                    : (int)Window.TotalSeconds;
                response.Headers.RetryAfter = seconds.ToString(CultureInfo.InvariantCulture);
                await ProblemResults.Problem(StatusCodes.Status429TooManyRequests, ErrorCodes.RateLimitExceeded)
                    .ExecuteAsync(context.HttpContext);
            };

            options.AddPolicy(Default, http => BySubject(http, s => s.DefaultPerMinute));
            options.AddPolicy(AuthSensitive, http => BySubject(http, s => s.AuthSensitivePerMinute));
            options.AddPolicy(Imports, http => BySubject(http, s => s.ImportsPerHour, ImportsWindow));
            options.AddPolicy(Anon, http => ByAddress(http, "anon", s => s.AnonPerMinute));
            options.AddPolicy(Hook, http => ByAddress(http, "hook", s => s.HookPerMinute));
        });

        return builder;
    }

    private static RateLimitPartition<string> BySubject(HttpContext http, Func<RateLimitSettings, int> limit, TimeSpan? window = null)
    {
        var subject = http.User.Identity?.IsAuthenticated == true ? http.User.FindFirstValue("sub") : null;
        return subject is null
            ? ByAddress(http, "anon-default", limit, window)
            : Sliding($"sub:{subject}", limit(Settings(http)), window);
    }

    private static RateLimitPartition<string> ByAddress(HttpContext http, string policy, Func<RateLimitSettings, int> limit, TimeSpan? window = null) =>
        Sliding($"{policy}:{http.Connection.RemoteIpAddress}", limit(Settings(http)), window);

    private static RateLimitSettings Settings(HttpContext http) => http.RequestServices.GetRequiredService<IOptions<RateLimitSettings>>().Value;

    private static RateLimitPartition<string> Sliding(string key, int limit, TimeSpan? window = null) =>
        RateLimitPartition.GetSlidingWindowLimiter(key, _ => new SlidingWindowRateLimiterOptions
        {
            PermitLimit = Math.Max(1, limit),
            Window = window ?? Window,
            SegmentsPerWindow = 6,
            QueueLimit = 0,
            AutoReplenishment = true,
        });
}
