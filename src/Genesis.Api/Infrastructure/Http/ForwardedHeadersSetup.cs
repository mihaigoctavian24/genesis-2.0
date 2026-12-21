using Microsoft.AspNetCore.HttpOverrides;

namespace Genesis.Api.Infrastructure.Http;

public static class ForwardedHeadersSetup
{
    public const string SectionName = "ForwardedHeaders";

    /// <summary>
    /// Takes the client address and scheme from <c>X-Forwarded-For</c>/<c>X-Forwarded-Proto</c> only when the immediate peer
    /// is one of the addresses of <c>ForwardedHeaders:KnownProxies</c> (preferred: the reverse proxy's own fixed address)
    /// or lies in one of the CIDR ranges of <c>ForwardedHeaders:KnownNetworks</c>; with none configured the headers are
    /// ignored, so a client cannot choose the address it is rate-limited under. An IPv4 proxy is also trusted in its
    /// IPv4-mapped IPv6 form, the way a dual-stack listener may report it.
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

            foreach (var proxy in configuration.GetSection($"{SectionName}:KnownProxies").Get<string[]>() ?? [])
            {
                var address = System.Net.IPAddress.Parse(proxy);
                options.KnownProxies.Add(address);
                if (address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
                {
                    options.KnownProxies.Add(address.MapToIPv6());
                }
            }
        });

        return builder;
    }
}
