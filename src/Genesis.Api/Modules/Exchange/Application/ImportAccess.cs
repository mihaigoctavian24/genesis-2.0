using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Modules.Exchange.Templates;

namespace Genesis.Api.Modules.Exchange.Application;

/// <summary>Who may import one kind of file (P09 table P09.23).</summary>
/// <param name="Roles">The roles that may upload and download the template of the kind.</param>
/// <param name="FacultyScoped">True when the upload names a faculty and the caller must hold the role in that faculty.</param>
/// <param name="SemesterRequired">True when the upload names the semester whose academic year the rows belong to.</param>
internal sealed record ImportAccessRule(IReadOnlyList<string> Roles, bool FacultyScoped, bool SemesterRequired = false);

/// <summary>The rights table of the import kinds: rooms and users belong to the university, the others to a faculty.</summary>
internal static class ImportAccess
{
    private static readonly ImportAccessRule University = new([AppRoles.Admin, AppRoles.GeneralSecretariat], FacultyScoped: false);

    private static readonly ImportAccessRule Faculty = new([AppRoles.FacultySecretariat], FacultyScoped: true);

    private static readonly ImportAccessRule FacultyYear = new([AppRoles.FacultySecretariat], FacultyScoped: true, SemesterRequired: true);

    public static ImportAccessRule For(string kind) => kind switch
    {
        ImportKinds.Rooms or ImportKinds.Users => University,
        ImportKinds.Groups => FacultyYear,
        _ => Faculty,
    };
}

/// <summary>The row handlers of the kinds that can be imported, by kind.</summary>
internal sealed class ImportHandlers(IEnumerable<IRowHandler> handlers)
{
    private readonly Dictionary<string, IRowHandler> _byKind = handlers.ToDictionary(h => h.Kind, StringComparer.Ordinal);

    /// <summary>The handler of <paramref name="kind"/>, or null when that kind cannot be imported.</summary>
    public IRowHandler? Find(string kind) => _byKind.GetValueOrDefault(kind);
}
