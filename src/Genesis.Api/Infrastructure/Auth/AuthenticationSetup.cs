using System.Diagnostics;
using System.Security.Claims;
using Genesis.Api.Infrastructure.ProblemDetails;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Tokens;
using MvcProblemDetails = Microsoft.AspNetCore.Mvc.ProblemDetails;

namespace Genesis.Api.Infrastructure.Auth;

public static class AuthenticationSetup
{
    /// <summary>Registers JWT bearer validation against the configured issuer's JWKS.</summary>
    public static WebApplicationBuilder AddGenesisAuthentication(this WebApplicationBuilder builder)
    {
        var options = builder.Services.AddOptions<AuthOptions>().BindConfiguration(AuthOptions.SectionName);
        if (!ServiceDefaultsExtensions.IsOpenApiDocumentGeneration)
        {
            // The build-time OpenAPI generation starts the host without the installation's settings.
            options.ValidateDataAnnotations().ValidateOnStart();
        }


        builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        builder.Services.AddSingleton<IPostConfigureOptions<JwtBearerOptions>, ConfigureJwtBearer>();
        builder.Services.AddAuthorization();

        return builder;
    }

    private sealed class ConfigureJwtBearer(IOptions<AuthOptions> authOptions, IHostEnvironment environment)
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

            var backchannel = options.Backchannel ?? new HttpClient(options.BackchannelHttpHandler ?? new HttpClientHandler());
            options.ConfigurationManager = new JwksConfigurationManager(
                auth.JwksUrl,
                new JwksOnlyRetriever(auth.Issuer),
                new HttpDocumentRetriever(backchannel) { RequireHttps = !environment.IsDevelopment() },
                automaticRefreshInterval: TimeSpan.FromHours(12),
                unknownKidRefreshInterval: TimeSpan.FromMinutes(1), // an unknown kid reloads the key set at most once a minute
                TimeProvider.System);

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
                OnMessageReceived = RefreshKeysForUnknownKid,
                OnTokenValidated = ValidateTokenShape,
                OnChallenge = WriteUnauthenticatedProblem,
            };
        }

        // A token signed with a rotated key must be accepted on its first request, so unknown kids are
        // resolved here (a rate-limited, awaited reload) instead of by the bearer handler's deferred refresh.
        private static async Task RefreshKeysForUnknownKid(MessageReceivedContext context)
        {
            var header = context.Request.Headers.Authorization.ToString();
            if (context.Options.ConfigurationManager is not JwksConfigurationManager manager
                || !header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            var handler = new JsonWebTokenHandler();
            var raw = header["Bearer ".Length..].Trim();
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

            return Task.CompletedTask;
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
