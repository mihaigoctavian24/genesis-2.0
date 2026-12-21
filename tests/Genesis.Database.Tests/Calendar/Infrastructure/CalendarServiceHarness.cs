using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Audit.Application;
using Genesis.Api.Modules.Calendar.Application;
using Genesis.Database.Tests.Infrastructure;
using Npgsql;

namespace Genesis.Database.Tests.Calendar.Infrastructure;

/// <summary>A caller with a fixed user and roles, for driving the Calendar services without HTTP.</summary>
internal sealed class FixedCaller(Guid userId, params string[] roles) : ICallerContext
{
    public Guid UserId => userId;

    public Task<RlsContext> GetRlsContextAsync(CancellationToken ct) => Task.FromResult(new RlsContext(userId, [], roles, "api"));

    public bool IsAal2 => true;

    public string? TokenEmail => null;

    public ValueTask<CallerSnapshot> GetSnapshotAsync(CancellationToken ct) =>
        ValueTask.FromResult(new CallerSnapshot(userId, CallerState.Active, null, roles.Select(role => new ScopedRole(role, null, null)).ToArray(), [], null));

    public Task<bool> IsInAnyRoleAsync(IReadOnlyCollection<string> wanted, CancellationToken ct) =>
        Task.FromResult(roles.Any(role => wanted.Contains(role, StringComparer.Ordinal)));

    public ValueTask<bool> HasRoleAsync(string role, Guid? facultyId, CancellationToken ct) => ValueTask.FromResult(roles.Contains(role, StringComparer.Ordinal));

    public ValueTask<IReadOnlyList<Guid>> FacultyIdsForAsync(string role, CancellationToken ct) => ValueTask.FromResult<IReadOnlyList<Guid>>([]);

    public ValueTask<bool> IsStudentWithoutGroupAsync(CancellationToken ct) => ValueTask.FromResult(false);

    public ValueTask<bool> HasRawRoleAsync(string role, CancellationToken ct) => HasRoleAsync(role, null, ct);
}

/// <summary>
/// The Calendar services on a database clone as <c>genesis_api</c>, with the audit interceptor, for tests that exercise
/// the application layer without the HTTP host. Dispose per test class.
/// </summary>
internal sealed class CalendarServiceHarness : IAsyncDisposable
{
    private static readonly AuditWriter Writer = new();

    private readonly NpgsqlDataSource _dataSource;

    private CalendarServiceHarness(TestDatabase database, Guid actor)
    {
        Database = database;
        Actor = actor;
        _dataSource = NpgsqlDataSource.Create(database.ConnectionString(DatabaseRoles.Api));
        UnitOfWork = new UnitOfWork(_dataSource, [new AuditInterceptorFactory(Writer)]);
        var caller = new FixedCaller(actor, "general_secretariat");
        Years = new AcademicYearService(UnitOfWork, caller, new CalendarAccess(caller));
        Queries = ForCaller(actor, "general_secretariat");
        Semesters = new SemesterService(UnitOfWork, new FixedCaller(actor, "general_secretariat"), Queries);
    }

    public TestDatabase Database { get; }

    public Guid Actor { get; }

    public UnitOfWork UnitOfWork { get; }

    public AcademicYearService Years { get; }

    public SemesterService Semesters { get; }

    public SemesterQueries Queries { get; }

    public static async Task<CalendarServiceHarness> CreateAsync(PostgresFixture fixture, string name)
    {
        var database = await CalendarTestData.NewDatabaseAsync(fixture, name);
        return new CalendarServiceHarness(database, await CalendarTestData.SeedActorAsync(database));
    }

    /// <summary>Read services for a caller with the given roles.</summary>
    public SemesterQueries ForCaller(Guid user, params string[] roles)
    {
        var caller = new FixedCaller(user, roles);
        return new SemesterQueries(UnitOfWork, caller, new CalendarAccess(caller));
    }

    public async ValueTask DisposeAsync()
    {
        await _dataSource.DisposeAsync();
        await Database.DisposeAsync();
    }
}
