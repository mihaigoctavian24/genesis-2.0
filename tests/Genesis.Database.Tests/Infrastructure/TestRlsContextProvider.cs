using Genesis.Api.Infrastructure.Persistence;

namespace Genesis.Database.Tests.Infrastructure;

/// <summary>Builds the <see cref="RlsContext"/> values the persistence tests run under.</summary>
public static class TestRlsContextProvider
{
    /// <summary>A regular API actor limited to the given faculties.</summary>
    public static RlsContext ForFaculties(Guid userId, params Guid[] facultyIds) =>
        new(userId, facultyIds, ["dean_office"], "api");

    /// <summary>An actor with an administrative role and no faculty restriction in the context.</summary>
    public static RlsContext Admin(Guid userId) =>
        new(userId, [], ["admin"], "api");

    /// <summary>System work with no actor, as scheduled jobs run.</summary>
    public static RlsContext System { get; } = RlsContext.Empty with { Kind = "system_job", Channel = "system", ActorKind = "system" };
}
