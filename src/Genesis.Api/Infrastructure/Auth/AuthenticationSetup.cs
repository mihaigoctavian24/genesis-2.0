using System.Diagnostics;
using System.Security.Claims;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Infrastructure.Realtime;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Tokens;
using MvcProblemDetails = Microsoft.AspNetCore.Mvc.ProblemDetails;

namespace Genesis.Api.Infrastructure.Auth;

public static class AuthenticationSetup
{
    /// <summary>The named <see cref="HttpClient"/> that fetches the issuer's JWKS.</summary>
    public const string JwksHttpClientName = "jwks";

    private static readonly TimeSpan JwksTimeout = TimeSpan.FromSeconds(10);
    private const long JwksMaxResponseBytes = 1024 * 1024;

    // A revoked or compromised provider key stops being trusted within this window.
    private static readonly TimeSpan JwksRefreshInterval = TimeSpan.FromMinutes(30);

    /// <summary>Registers JWT bearer validation against the configured issuer's JWKS.</summary>
    public static WebApplicationBuilder AddGenesisAuthentication(this WebApplicationBuilder builder)
    {
        var options = builder.Services.AddOptions<AuthOptions>().BindConfiguration(AuthOptions.SectionName);
        if (!ServiceDefaultsExtensions.IsOpenApiDocumentGeneration)
        {
            // The build-time OpenAPI generation starts the host without the installation's settings.
            options.ValidateDataAnnotations().ValidateOnStart();
            builder.Services.AddSingleton<IValidateOptions<AuthOptions>, AuthOptionsValidator>();
        }

        builder.Services.TryAddSingleton(TimeProvider.System);

        // The key-set backchannel: short timeout, small response cap, pooled connections recycled so DNS changes apply.
        builder.Services.AddHttpClient(JwksHttpClientName, client =>
            {
                client.Timeout = JwksTimeout;
                client.MaxResponseContentBufferSize = JwksMaxResponseBytes;
            })
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) });

        builder.Services.AddHealthChecks().AddCheck<JwksHealthCheck>(JwksHealthCheck.Name, tags: ["ready"]);

        builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        builder.Services.AddSingleton<IPostConfigureOptions<JwtBearerOptions>, ConfigureJwtBearer>();
        // Deny by default: an endpoint (or an unmatched path) without explicit metadata requires an authenticated
        // caller; the anonymous ones (health, development OpenAPI) opt out with AllowAnonymous.
        builder.Services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

        return builder;
    }

    private sealed class ConfigureJwtBearer(
        IOptions<AuthOptions> authOptions,
        IHostEnvironment environment,
        IHttpClientFactory httpClientFactory,
        TimeProvider timeProvider,
        ILoggerFactory loggerFactory)
        : IPostConfigureOptions<JwtBearerOptions>
    {
        private static readonly string[] AllowedAlgorithms = [SecurityAlgorithms.EcdsaSha256, SecurityAlgorithms.RsaSha256];

        public void PostConfigure(string? name, JwtBearerOptions options)
        {
            if (name != JwtBearerDefaults.AuthenticationScheme)
            {
                return;
            }

            var auth = authOptions.Value;

            // Claims keep their wire names ("sub"); roles are never read from the token. Authorization
            // data (roles, scopes) is looked up in the database once the identity module owns it.
            options.MapInboundClaims = false;
            options.RefreshOnIssuerKeyNotFound = false; // JwksConfigurationManager reloads unknown kids itself

            options.ConfigurationManager = new JwksConfigurationManager(
                auth.JwksUrl,
                new JwksOnlyRetriever(auth.Issuer),
                new HttpDocumentRetriever(Backchannel(options)) { RequireHttps = !environment.IsDevelopment() },
                automaticRefreshInterval: JwksRefreshInterval,
                unknownKidRefreshInterval: TimeSpan.FromMinutes(1), // an unknown kid reloads the key set at most once a minute
                timeProvider,
                loggerFactory.CreateLogger<JwksConfigurationManager>());

            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = auth.Issuer,
                ValidateAudience = true,
                ValidAudience = auth.Audience,
                ValidAlgorithms = AllowedAlgorithms,
                ValidateLifetime = true,
                RequireExpirationTime = true,
                ClockSkew = TimeSpan.FromSeconds(30),
                RequireSignedTokens = true,
                ValidateIssuerSigningKey = true,
                TryAllIssuerSigningKeys = false,
            };

            options.Events = new JwtBearerEvents
            {
                OnMessageReceived = ReadHubTokenAndRefreshKeys,
                OnTokenValidated = ValidateTokenShape,
                OnChallenge = WriteUnauthenticatedProblem,
            };
        }

        // A browser cannot set a header on a WebSocket, so the hub (and only the hub) takes the token from the query string.
        // The token read here, from either place, is the one whose key id is resolved before validation: a token signed with
        // a rotated key must be accepted on its first request, so unknown kids are resolved by a rate-limited, awaited
        // reload instead of by the bearer handler's deferred refresh.
        private static async Task ReadHubTokenAndRefreshKeys(MessageReceivedContext context)
        {
            if (context.Request.Path.StartsWithSegments(RealtimeSetup.HubPath, StringComparison.OrdinalIgnoreCase))
            {
                var fromQuery = context.Request.Query["access_token"].ToString();
                if (!string.IsNullOrEmpty(fromQuery))
                {
                    context.Token = fromQuery;
                }
            }

            var header = context.Request.Headers.Authorization.ToString();
            var raw = context.Token
                ?? (header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? header["Bearer ".Length..].Trim() : null);
            if (context.Options.ConfigurationManager is not JwksConfigurationManager manager || string.IsNullOrEmpty(raw))
            {
                return;
            }

            var handler = new JsonWebTokenHandler();
            string? kid;
            try
            {
                kid = handler.CanReadToken(raw) ? handler.ReadJsonWebToken(raw).Kid : null;
            }
            catch (ArgumentException)
            {
                return;
            }

            if (!string.IsNullOrEmpty(kid))
            {
                await manager.EnsureKeyAsync(kid, context.HttpContext.RequestAborted);
            }
        }

        private static Task ValidateTokenShape(TokenValidatedContext context)
        {
            var token = context.SecurityToken as JsonWebToken;
            var subject = context.Principal?.FindFirstValue("sub");

            if (string.IsNullOrEmpty(token?.Kid) || !Guid.TryParse(subject, out _))
            {
                context.Fail("Token has no kid or its sub is not a UUID.");
            }
            else if (token.TryGetPayloadValue<bool>("is_anonymous", out var anonymous) && anonymous)
            {
                // Supabase anonymous sign-ins also get aud "authenticated"; they are not callers of the API.
                context.Fail("Anonymous sessions are not accepted.");
            }

            return Task.CompletedTask;
        }

        // Tests swap the primary handler through BackchannelHttpHandler; everywhere else the named client is used.
        private HttpClient Backchannel(JwtBearerOptions options)
        {
            if (options.BackchannelHttpHandler is null)
            {
                return httpClientFactory.CreateClient(JwksHttpClientName);
            }

            return new HttpClient(options.BackchannelHttpHandler, disposeHandler: false)
            {
                Timeout = JwksTimeout,
                MaxResponseContentBufferSize = JwksMaxResponseBytes,
            };
        }

        private static async Task WriteUnauthenticatedProblem(JwtBearerChallengeContext context)
        {
            context.HandleResponse();

            var http = context.HttpContext;
            http.Response.StatusCode = StatusCodes.Status401Unauthorized;
            http.Response.Headers.WWWAuthenticate = JwtBearerDefaults.AuthenticationScheme;

            // Generic on purpose: the validation failure reason is never echoed to the client.
            var problem = new MvcProblemDetails
            {
                Status = StatusCodes.Status401Unauthorized,
                Title = "Authentication required",
            };
            problem.Extensions["code"] = ErrorCodes.Unauthenticated;
            problem.Extensions["traceId"] = Activity.Current?.TraceId.ToHexString() ?? http.TraceIdentifier;

            await http.RequestServices.GetRequiredService<IProblemDetailsService>().WriteAsync(new ProblemDetailsContext
            {
                HttpContext = http,
                ProblemDetails = problem,
            });
        }
    }
}
