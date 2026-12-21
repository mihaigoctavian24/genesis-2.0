using Genesis.Database.Tests.Infrastructure;

namespace Genesis.Database.Tests.Registry;

/// <summary>
/// Group commitments stay on leaf groups (N-04): a group with active commitments cannot become a parent, and a split
/// that races a commitment write is serialised on the group row.
/// </summary>
public sealed class LeafGroupTests(ScenarioFixture fixture) : IClassFixture<ScenarioFixture>
{
    private Scenario Sc => fixture.Data;

    private const string InsertChild =
        "INSERT INTO student_group (id, program_id, academic_year_id, parent_id, kind, study_year, code, label) " +
        "SELECT $1, program_id, academic_year_id, $2, 'subgroup', 1, $3, $3 FROM student_group WHERE id = $2";

    private static string Code(Guid id) => "S" + id.ToString("N")[^10..];

    private async Task<(Guid Group, Guid Commitment)> CommittedLeafAsync(int day)
    {
        await using var s = await fixture.BeginAsync(DatabaseRoles.Migrator);
        await s.LockAsync(Sc.OpenSemester);
        var group = await Sc.NewLeafGroupAsync(s);
        var commitment = await Sc.InsertCommitmentAsync(s, "group", group, SqlHelpers.At(day, 8, 0), SqlHelpers.At(day, 9, 20));
        await s.CommitAsync();
        return (group, commitment);
    }

    [Fact]
    public async Task A_group_with_active_commitments_cannot_receive_subgroups()
    {
        var (group, commitment) = await CommittedLeafAsync(15);

        await using var s = await fixture.BeginAsync(DatabaseRoles.Migrator);
        var child = Guid.CreateVersion7();
        await s.ExpectErrorAsync("23514", "student_group_parent_uncommitted", InsertChild, child, group, Code(child));

        var other = await Sc.NewLeafGroupAsync(s);
        await s.ExpectErrorAsync("23514", "student_group_parent_uncommitted", "UPDATE student_group SET parent_id = $2 WHERE id = $1", other, group);

        // Once the parent's commitments are cancelled (re-materialised on the leaves), the split goes through.
        await s.LockAsync(Sc.OpenSemester);
        await s.ExecAsync("UPDATE commitment SET status = 'cancelled', cancelled_at = now() WHERE id = $1", commitment);
        (await s.ExecAsync(InsertChild, child, group, Code(child))).Should().Be(1);
    }

    [Fact]
    public async Task A_split_and_a_commitment_write_on_the_same_group_are_serialised()
    {
        Guid group;
        await using (var setup = await fixture.BeginAsync(DatabaseRoles.Migrator))
        {
            group = await Sc.NewLeafGroupAsync(setup);
            await setup.CommitAsync();
        }

        await using var split = await fixture.BeginAsync(DatabaseRoles.Migrator);
        var child = Guid.CreateVersion7();
        (await split.ExecAsync(InsertChild, child, group, Code(child))).Should().Be(1);

        await using var writer = await fixture.BeginAsync(DatabaseRoles.Migrator);
        await writer.LockAsync(Sc.OpenSemester);
        var write = Sc.InsertCommitmentAsync(writer, "group", group, SqlHelpers.At(16, 8, 0), SqlHelpers.At(16, 9, 20));

        await Task.Delay(500, TestContext.Current.CancellationToken);
        write.IsCompleted.Should().BeFalse("the commitment write waits for the split on the group row");

        await split.CommitAsync();
        await SqlHelpers.ExpectSqlStateAsync(() => write, "23514", "commitment_leaf_group");
    }
}
