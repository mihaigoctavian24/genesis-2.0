using System.Globalization;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace Genesis.Database.Tests.Authorization;

/// <summary>What the API answers to one caller on one endpoint.</summary>
public enum MatrixOutcome
{
    /// <summary>The request is served with the endpoint's success status.</summary>
    Allow,

    /// <summary>403 for a caller whose roles do not include the action.</summary>
    Deny,

    /// <summary>404, as if the resource did not exist, for a caller outside its scope.</summary>
    Hidden,

    /// <summary>403 <c>auth.mfa_required</c>: the role would count in a second-factor session.</summary>
    Mfa,

    /// <summary>401.</summary>
    Unauthenticated,
}

/// <summary>One expanded row of the matrix: an endpoint, a caller and what must happen.</summary>
/// <param name="OperationId">The endpoint's operation id.</param>
/// <param name="Role">The caller's role, or <c>anonymous</c>.</param>
/// <param name="Aal">The assurance level of the caller's session.</param>
/// <param name="Relation">How the target relates to the caller's faculty.</param>
/// <param name="Expected">What the API must answer.</param>
/// <param name="ExpectedCode">The problem code a refusal must carry when it is not the outcome's usual one (written <c>deny:code</c>).</param>
public sealed record MatrixCase(string OperationId, string Role, string Aal, string Relation, MatrixOutcome Expected, string? ExpectedCode = null)
{
    /// <summary>The display name of the test.</summary>
    public string Name => $"TC_73_{OperationId}_{Role}_{Aal}_{Relation}";
}

/// <summary>An endpoint of the matrix with the request that exercises it.</summary>
public sealed record MatrixEndpoint(
    string Id,
    string Method,
    string Route,
    string? Query,
    string? Body,
    IReadOnlyDictionary<string, string> Headers,
    IReadOnlyList<string> Writes,
    int SuccessStatus,
    string DefaultRelation,
    IReadOnlyList<MatrixCase> Cases)
{
    /// <summary>Whether the endpoint changes data, so a refusal has to leave its tables as they were.</summary>
    public bool Mutates => Method is "POST" or "PUT" or "PATCH" or "DELETE";
}

/// <summary>A row of the matrix file that cannot be used; the message names the row.</summary>
public sealed class MatrixFormatException(string message) : Exception(message);

/// <summary>Reader of <c>authorization-matrix.yaml</c>, the machine-readable access contract (D-23, TC-73).</summary>
public static class AuthorizationMatrix
{
    public const string FileName = "authorization-matrix.yaml";

    public static readonly IReadOnlyList<string> Roles =
        ["admin", "general_secretariat", "faculty_secretariat", "dean_office", "teacher", "student", "anonymous"];

    public static readonly IReadOnlyList<string> Relations = ["own", "other_faculty", "unrelated"];

    private static readonly string[] Elevated = ["admin", "general_secretariat"];

    /// <summary>The endpoints of the file next to the test assembly.</summary>
    public static IReadOnlyList<MatrixEndpoint> LoadFile() => Parse(System.IO.File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Authorization", FileName)));

    /// <summary>The endpoints described by <paramref name="yaml"/>.</summary>
    public static IReadOnlyList<MatrixEndpoint> Parse(string yaml)
    {
        ArgumentNullException.ThrowIfNull(yaml);
        var deserializer = new DeserializerBuilder().WithNamingConvention(CamelCaseNamingConvention.Instance).Build();
        MatrixFile file;
        try
        {
            file = deserializer.Deserialize<MatrixFile>(yaml) ?? throw new MatrixFormatException("The matrix file is empty.");
        }
        catch (YamlDotNet.Core.YamlException exception)
        {
            throw new MatrixFormatException($"The matrix file cannot be read: {exception.Message} {exception.InnerException?.Message}");
        }

        if (file.Version != 1)
        {
            throw new MatrixFormatException($"Unsupported matrix version {file.Version}; expected 1.");
        }

        var ids = new HashSet<string>(StringComparer.Ordinal);
        var endpoints = new List<MatrixEndpoint>();
        foreach (var row in file.Endpoints ?? [])
        {
            var endpoint = ToEndpoint(row);
            if (!ids.Add(endpoint.Id))
            {
                throw new MatrixFormatException($"Row '{endpoint.Id}': the operation id appears twice.");
            }

            endpoints.Add(endpoint);
        }

        return endpoints;
    }

    /// <summary>Every case of every endpoint.</summary>
    public static IEnumerable<MatrixCase> Cases(IEnumerable<MatrixEndpoint> endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        return endpoints.SelectMany(e => e.Cases);
    }

    private static MatrixEndpoint ToEndpoint(Row row)
    {
        var id = row.Id ?? throw new MatrixFormatException("A row has no id.");
        var request = row.Request ?? throw new MatrixFormatException($"Row '{id}': missing request.");
        var routeLine = request.Route ?? throw new MatrixFormatException($"Row '{id}': request has no route.");
        var space = routeLine.IndexOf(' ', StringComparison.Ordinal);
        if (space <= 0)
        {
            throw new MatrixFormatException($"Row '{id}': the route must read 'METHOD /path'.");
        }

        var method = routeLine[..space];
        if (method is not ("GET" or "POST" or "PUT" or "PATCH" or "DELETE"))
        {
            throw new MatrixFormatException($"Row '{id}': unknown method '{method}'.");
        }

        var mutating = method != "GET";
        if (mutating && row.Writes is null)
        {
            throw new MatrixFormatException($"Row '{id}': a {method} row needs 'writes' (use [] when it writes nothing).");
        }

        var relation = row.Relation ?? "own";
        if (!Relations.Contains(relation))
        {
            throw new MatrixFormatException($"Row '{id}': unknown relation '{relation}'.");
        }

        var cases = new List<MatrixCase>();
        foreach (var (roleKey, spec) in row.Outcomes ?? throw new MatrixFormatException($"Row '{id}': missing outcomes."))
        {
            if (!Roles.Contains(roleKey))
            {
                throw new MatrixFormatException($"Row '{id}': unknown role '{roleKey}'.");
            }

            foreach (var (key, outcome, code) in Flatten(id, roleKey, spec))
            {
                var matrixCase = ToCase(id, roleKey, key, outcome, relation) with { ExpectedCode = code };

                // Two keys that name the same caller (aal2 and aal2.own when own is the default) would make two theory
                // rows with one name.
                if (cases.Any(c => c.Role == matrixCase.Role && c.Aal == matrixCase.Aal && c.Relation == matrixCase.Relation))
                {
                    throw new MatrixFormatException(
                        $"Row '{id}', role '{roleKey}': key '{key}' names the same caller ({matrixCase.Aal}, {matrixCase.Relation}) as another key.");
                }

                cases.Add(matrixCase);
            }
        }

        if (cases.Count == 0)
        {
            throw new MatrixFormatException($"Row '{id}': no outcomes.");
        }

        return new MatrixEndpoint(
            id,
            method,
            routeLine[(space + 1)..].Trim(),
            request.Query,
            request.Body,
            request.Headers ?? new Dictionary<string, string>(),
            row.Writes ?? [],
            row.Success ?? 200,
            relation,
            cases);
    }

    private static IEnumerable<(string Key, MatrixOutcome Outcome, string? Code)> Flatten(string id, string role, object? spec)
    {
        switch (spec)
        {
            case string word:
                var (outcome, code) = ParseOutcome(id, role, word);
                yield return ("*", outcome, code);
                break;
            case IDictionary<object, object> map:
                foreach (var (key, value) in map)
                {
                    var (mapped, mappedCode) = ParseOutcome(id, role, Convert.ToString(value, CultureInfo.InvariantCulture));
                    yield return (Convert.ToString(key, CultureInfo.InvariantCulture)!, mapped, mappedCode);
                }

                break;
            default:
                throw new MatrixFormatException($"Row '{id}', role '{role}': an outcome word or a map of them is expected.");
        }
    }

    // "deny" alone expects auth.forbidden; "deny:<code>" names the refusal another rule gives (for example
    // deny:identity.user.role_not_assignable for a change to one's own account).
    private static (MatrixOutcome Outcome, string? Code) ParseOutcome(string id, string role, string? word)
    {
        var colon = word?.IndexOf(':', StringComparison.Ordinal) ?? -1;
        var name = colon < 0 ? word : word![..colon];
        var code = colon < 0 ? null : word![(colon + 1)..];
        if (code is not null && (name != "deny" || code.Length == 0))
        {
            throw new MatrixFormatException($"Row '{id}', role '{role}': only deny may name a code, as deny:<code>.");
        }

        var outcome = name switch
        {
            "allow" => MatrixOutcome.Allow,
            "deny" => MatrixOutcome.Deny,
            "hidden" => MatrixOutcome.Hidden,
            "mfa" => MatrixOutcome.Mfa,
            "unauthenticated" => MatrixOutcome.Unauthenticated,
            _ => throw new MatrixFormatException($"Row '{id}', role '{role}': unknown outcome '{word}'."),
        };
        return (outcome, code);
    }

    // A key is "*" (the role's default caller), an assurance level ("aal1"), a relation ("own"), or both joined by a dot ("aal2.own").
    private static MatrixCase ToCase(string id, string role, string key, MatrixOutcome outcome, string defaultRelation)
    {
        var aal = Elevated.Contains(role, StringComparer.Ordinal) ? "aal2" : "aal1";
        var relation = defaultRelation;
        if (key != "*")
        {
            foreach (var part in key.Split('.'))
            {
                if (part is "aal1" or "aal2")
                {
                    aal = part;
                }
                else if (Relations.Contains(part))
                {
                    relation = part;
                }
                else
                {
                    throw new MatrixFormatException($"Row '{id}', role '{role}': unknown key '{key}'; use aal1, aal2, own, other_faculty or unrelated.");
                }
            }
        }

        return new MatrixCase(id, role, aal, relation, outcome);
    }

    private sealed class MatrixFile
    {
        public int Version { get; set; }

        public List<Row>? Endpoints { get; set; }
    }

    private sealed class Row
    {
        public string? Id { get; set; }

        public Request? Request { get; set; }

        public List<string>? Writes { get; set; }

        public int? Success { get; set; }

        public string? Relation { get; set; }

        public Dictionary<string, object?>? Outcomes { get; set; }
    }

    private sealed class Request
    {
        public string? Route { get; set; }

        public string? Query { get; set; }

        public string? Body { get; set; }

        public Dictionary<string, string>? Headers { get; set; }
    }
}
