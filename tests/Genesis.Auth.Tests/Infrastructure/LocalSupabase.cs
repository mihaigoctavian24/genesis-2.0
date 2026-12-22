using System.Diagnostics;
using System.Net;
using System.Net.Sockets;

namespace Genesis.Auth.Tests.Infrastructure;

/// <summary>
/// Whether the local Supabase stack and the fixed API port are usable, and where they are. The suite runs only on request
/// (<c>GENESIS_SUPABASE_LOCAL=1</c>) with the stack started and nothing else listening on the API port; otherwise every
/// stack test is reported skipped.
/// </summary>
public static class LocalSupabase
{
    public const string EnableVariable = "GENESIS_SUPABASE_LOCAL";
    public const string PublishableKeyVariable = "SUPABASE_LOCAL_PUBLISHABLE_KEY";

    public const string ApiUrl = "http://127.0.0.1:54321";
    public const string AuthUrl = ApiUrl + "/auth/v1";
    public const string MailpitUrl = "http://127.0.0.1:54324";

    /// <summary>The port the stack's hook calls (<c>host.docker.internal:5080</c>); the test API binds it.</summary>
    public const int ApiPort = 5080;

    public static readonly Uri ApiBase = new($"http://127.0.0.1:{ApiPort}");

    private static readonly Lazy<(bool Available, string Reason)> Probe = new(CheckAvailability);

    private static readonly Lazy<string> Key = new(ReadPublishableKey);

    public static bool Available => Probe.Value.Available;

    public static string SkipReason => Probe.Value.Reason;

    /// <summary>The stack's publishable key (public by design), from the environment or from <c>supabase status</c>.</summary>
    public static string PublishableKey => Key.Value;

    /// <summary>The value of <c>GENESIS_AUTH_HOOK_SECRET</c> in <c>supabase/.env</c>, which the test API verifies hook calls with.</summary>
    public static string HookSecret()
    {
        var file = Path.Combine(RepositoryRoot(), "supabase", ".env");
        if (!File.Exists(file))
        {
            throw new InvalidOperationException("supabase/.env is missing: run scripts/local/setup-auth-secrets.sh and restart the stack.");
        }

        const string prefix = "GENESIS_AUTH_HOOK_SECRET=";
        var line = File.ReadLines(file).FirstOrDefault(l => l.StartsWith(prefix, StringComparison.Ordinal));
        if (string.IsNullOrWhiteSpace(line) || line.Length == prefix.Length)
        {
            throw new InvalidOperationException("GENESIS_AUTH_HOOK_SECRET is empty in supabase/.env: run scripts/local/setup-auth-secrets.sh.");
        }

        // As the Supabase CLI reads it: surrounding quotes are not part of the value.
        var value = line[prefix.Length..].Trim();
        return value.Length >= 2 && (value[0] == '"' || value[0] == '\'') && value[^1] == value[0] ? value[1..^1] : value;
    }

    public static string RepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "genesis.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("genesis.slnx was not found above the test output directory.");
    }

    private static (bool Available, string Reason) CheckAvailability()
    {
        if (Environment.GetEnvironmentVariable(EnableVariable) != "1")
        {
            return (false, $"Set {EnableVariable}=1 with `supabase start` running to run the local Auth suite.");
        }

        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
        try
        {
            using var response = http.GetAsync($"{AuthUrl}/health").GetAwaiter().GetResult();
            if (response.StatusCode is not (HttpStatusCode.OK or HttpStatusCode.Unauthorized))
            {
                return (false, $"The local Supabase Auth health check answered {(int)response.StatusCode}.");
            }
        }
        catch (HttpRequestException)
        {
            return (false, "The local Supabase stack is not reachable on 127.0.0.1:54321 (supabase start).");
        }
        catch (TaskCanceledException)
        {
            return (false, "The local Supabase stack did not answer in time (supabase start).");
        }

        // With an API already running (a container the smoke script started, which holds the hook port), the port is meant to be taken.
        return PortIsFree() || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable(AuthStackFixture.ContainerApiVariable))
            ? (true, string.Empty)
            : (false, $"Port {ApiPort} is in use: stop Aspire's api resource before running the local Auth suite.");
    }

    private static bool PortIsFree()
    {
        try
        {
            using var listener = new TcpListener(IPAddress.Loopback, ApiPort);
            listener.Start();
            listener.Stop();
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
    }

    private static string ReadPublishableKey()
    {
        if (Environment.GetEnvironmentVariable(PublishableKeyVariable) is { Length: > 0 } fromEnvironment)
        {
            return fromEnvironment;
        }

        var start = new ProcessStartInfo("supabase", "status -o env")
        {
            WorkingDirectory = RepositoryRoot(),
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        using var process = Process.Start(start) ?? throw new InvalidOperationException("supabase status could not start.");
        var output = process.StandardOutput.ReadToEnd();
        process.StandardError.ReadToEnd();
        process.WaitForExit();
        const string prefix = "PUBLISHABLE_KEY=\"";
        var line = output.Split('\n').FirstOrDefault(l => l.StartsWith(prefix, StringComparison.Ordinal))
            ?? throw new InvalidOperationException($"supabase status printed no PUBLISHABLE_KEY; set {PublishableKeyVariable}.");
        return line[prefix.Length..].TrimEnd('"', '\r');
    }
}
