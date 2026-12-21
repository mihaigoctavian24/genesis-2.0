using Genesis.Database.Tests.Infrastructure;

namespace Genesis.Database.Tests.Security;

/// <summary>
/// genesis_api reads and appends to audit_event, but cannot write rows that pass for the worker's or the retention
/// job's (SRS-AUD-02, A-IN-03); the worker keeps writing its own run rows.
/// </summary>
public sealed class AuditPolicyTests(ScenarioFixture fixture) : IClassFixture<ScenarioFixture>
{
    private Scenario Sc => fixture.Data;

    private const string Insert =
        "INSERT INTO audit_event (id, actor_id, actor_kind, context, context_ref, channel, entity, entity_id, action) " +
        "VALUES ($1, $2, $3, $4, $5, $6, 'room', $7, 'update')";

    [Theory]
    [InlineData("worker", "run")]
    [InlineData("system", "run")]
    [InlineData("worker", "system_job")]
    [InlineData("system", "retention")]
    public async Task The_api_cannot_write_worker_or_retention_rows(string actorKind, string context)
    {
        await using var s = await fixture.BeginAsync(DatabaseRoles.Api);
        await s.SetContextAsync(Sc.User1, [Sc.F1]);
        await s.ExpectErrorAsync("42501", null, Insert, Guid.CreateVersion7(), null, actorKind, context, Sc.Run1, "system", Sc.Room1);
    }

    [Theory]
    [InlineData("user", "user", "app")]
    [InlineData("system", "system_job", "system")]
    [InlineData("user", "override", "app")]
    public async Task The_api_reads_and_appends_its_own_rows(string actorKind, string context, string channel)
    {
        await using var s = await fixture.BeginAsync(DatabaseRoles.Api);
        await s.SetContextAsync(Sc.User1, [Sc.F1]);
        var id = Guid.CreateVersion7();
        (await s.ExecAsync(Insert, id, actorKind == "user" ? Sc.User1 : null, actorKind, context, null, channel, Sc.Room1)).Should().Be(1);
        (await s.ScalarAsync<long>("SELECT count(*) FROM audit_event WHERE id = $1", id)).Should().Be(1);
    }

    [Fact]
    public async Task The_worker_still_writes_the_rows_of_its_run()
    {
        await using var s = await fixture.BeginAsync(DatabaseRoles.Worker);
        await s.SetContextAsync(context: "run", runId: Sc.Run1);
        (await s.ExecAsync(Insert, Guid.CreateVersion7(), null, "worker", "run", Sc.Run1, "system", Sc.Room1)).Should().Be(1);
    }
}
