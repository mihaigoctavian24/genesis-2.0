using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Genesis.Api.Modules.Rules.Domain;
using Genesis.Api.Modules.Rules.Public;
using Genesis.Contracts.Rules;

namespace Genesis.Api.Modules.Rules.Application;

/// <summary>The catalog of rule types with the entity tag it is served under.</summary>
/// <param name="Types">The types in catalog order.</param>
/// <param name="ETag">The tag of the catalog.</param>
internal sealed record RuleTypesView(IReadOnlyList<RuleTypeDto> Types, string ETag);

/// <summary>
/// The rules behind the endpoints (D-31): every read and write opens a unit of work of its own and hands the rules to
/// <see cref="RuleService"/>, so the API and the import apply the same ones. The catalog is static data, built once.
/// </summary>
internal sealed class Rules(RulesWriter writer, RulesReadScope reader, RuleService service)
{
    private static readonly Lazy<RuleTypesView> Catalog = new(BuildCatalog);

    /// <summary>The 17 rule types with the schema of their parameters; the tag follows the content, so it changes when the catalog does.</summary>
    public static RuleTypesView Types => Catalog.Value;

    /// <summary>The rules the caller may see for the semester.</summary>
    public Task<RulesResult<RuleListInfo>> ListAsync(RuleQuery query, string queryString, CancellationToken ct) =>
        reader.ReadAsync(scope => service.ListAsync(scope, query, queryString, ct), ct);

    /// <summary>One rule, or 404.</summary>
    public Task<RulesResult<RuleInfo>> GetAsync(Guid id, CancellationToken ct) =>
        reader.ReadAsync(scope => service.GetAsync(scope, id, ct), ct);

    /// <summary>Adds a rule of the caller's faculty.</summary>
    public Task<RulesResult<RuleWriteInfo>> CreateAsync(RuleCreate? body, CancellationToken ct) =>
        writer.RunAsync(scope => service.CreateAsync(scope, body!, ct), ct);

    /// <summary>Changes a rule of the caller's faculty. Needs the rule's entity tag in <c>If-Match</c>.</summary>
    public Task<RulesResult<RuleWriteInfo>> PatchAsync(Guid id, RulePatch? patch, HttpRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        return writer.RunAsync(scope => service.UpdateAsync(scope, id, patch!, tag => RulesPreconditions.Check(request, tag), ct), ct);
    }

    /// <summary>Deletes a rule of the caller's faculty. Needs the rule's entity tag in <c>If-Match</c>.</summary>
    public Task<RulesResult<bool>> DeleteAsync(Guid id, HttpRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        return writer.RunAsync(scope => service.DeleteAsync(scope, id, tag => RulesPreconditions.Check(request, tag), ct), ct);
    }

    private static RuleTypesView BuildCatalog()
    {
        var types = RuleTypeCatalog.All
            .Select(t => new RuleTypeDto(t.Key, t.LabelRo, t.LabelEn, [.. t.Targets], t.FixedStrength, t.IsTemporal, RuleParameterSchema.For(t)))
            .ToList();
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(types)));
        return new RuleTypesView(types, $"\"{Convert.ToHexStringLower(hash)}\"");
    }
}
