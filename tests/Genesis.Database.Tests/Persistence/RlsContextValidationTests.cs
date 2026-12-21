using Genesis.Api.Infrastructure.Persistence;
using Npgsql;

namespace Genesis.Database.Tests.Persistence;

/// <summary>A unit of work refuses an actor that no audit event could record, before it opens a connection.</summary>
public sealed class RlsContextValidationTests
{
    // Never opened: the context is refused first.
    private static readonly NpgsqlDataSource Unreachable = NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Database=none;Username=none;Pooling=false");

    public static TheoryData<RlsContext> Refused => new()
    {
        new RlsContext(null, [], [], "system_job"),
        RlsContext.Empty with { ActorKind = "user" },
        new RlsContext(Guid.CreateVersion7(), [], [], "api", ActorKind: "robot"),
    };

    [Theory]
    [MemberData(nameof(Refused))]
    public async Task A_user_actor_without_a_user_or_an_unknown_actor_kind_is_refused(RlsContext context)
    {
        await Assert.ThrowsAsync<ArgumentException>(() => new UnitOfWork(Unreachable, []).BeginAsync(context, ct: TestContext.Current.CancellationToken));
    }

    [Fact]
    public void The_empty_context_has_no_user_actor()
    {
        RlsContext.Empty.ActorKind.Should().Be("system");
        RlsContext.Empty.UserId.Should().BeNull();
    }
}
