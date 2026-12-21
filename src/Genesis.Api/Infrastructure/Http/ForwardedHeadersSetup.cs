using Microsoft.AspNetCore.HttpOverrides;

namespace Genesis.Api.Infrastructure.Http;

public static class ForwardedHeadersSetup
{
    public const string SectionName = "ForwardedHeaders";

    /// <summary>
    /// Takes the client address and scheme from <c>X-Forwarded-For</c>/<c>X-Forwarded-Proto</c> only when the immediate peer
    /// lies in one of the CIDR ranges of <c>ForwardedHeaders:KnownNetworks</c>; with none configured the headers are ignored,
    /// so a client cannot choose the address it is rate-limited under.
    /// </summary>
    public static WebApplicationBuilder AddGenesisForwardedHeaders(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Services.AddOptions<ForwardedHeadersOptions>().Configure<IConfiguration>((options, configuration) =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.KnownIPNetworks.Clear();
            options.KnownProxies.Clear();
            foreach (var network in configuration.GetSection($"{SectionName}:KnownNetworks").Get<string[]>() ?? [])
            {
                options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
            }
        });

        return builder;
    }
}
