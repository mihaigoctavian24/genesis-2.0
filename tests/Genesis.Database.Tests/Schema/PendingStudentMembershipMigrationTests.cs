using Genesis.Database.Tests.Infrastructure;

namespace Genesis.Database.Tests.Schema;

/// <summary>
/// The PendingStudentMembership migration (SRS-IAM-03, ADR-0017 §4): the e-mail is stored lower-case, a group that is
/// deleted drops its pending links, a pair is recorded once, and only the API role can use the table.
/// </summary>
public sealed class PendingStudentMembershipMigrationTests(PostgresFixture fixture)
{
    private const string Insert = "INSERT INTO pending_student_membership (email, student_group_id, created_by) VALUES ($1, $2, $3)";

    [Fact]
    public async Task SRS_IAM_03_the_api_can_record_read_and_delete_a_pending_link()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(SRS_IAM_03_the_api_can_record_read_and_delete_a_pending_link));
        await using var api = await Session.BeginAsync(clone.Database, DatabaseRoles.Api);

        await api.ExecAsync(Insert, "ana.test@stud.ura.example", clone.Data.LeafGroup, clone.Data.User1);

        (await api.ScalarAsync<long>("SELECT count(*) FROM pending_student_membership WHERE email = $1", "ana.test@stud.ura.example")).Should().Be(1);
        (await api.ExecAsync("DELETE FROM pending_student_membership WHERE email = $1", "ana.test@stud.ura.example")).Should().Be(1);
    }

    [Fact]
    public async Task SRS_IAM_03_an_upper_case_or_malformed_email_is_refused()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(SRS_IAM_03_an_upper_case_or_malformed_email_is_refused));
        await using var api = await Session.BeginAsync(clone.Database, DatabaseRoles.Api);

        await api.ExpectErrorAsync("23514", "pending_student_membership_email_ck", Insert, "Ana.Test@stud.ura.example", clone.Data.LeafGroup, clone.Data.User1);
        await api.ExpectErrorAsync("23514", "pending_student_membership_email_ck", Insert, "no-at-sign", clone.Data.LeafGroup, clone.Data.User1);
    }

    [Fact]
    public async Task SRS_IAM_03_a_missing_group_is_refused()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(SRS_IAM_03_a_missing_group_is_refused));
        await using var api = await Session.BeginAsync(clone.Database, DatabaseRoles.Api);

        await api.ExpectErrorAsync("23503", "pending_student_membership_group_fk", Insert, "ana.test@stud.ura.example", Guid.CreateVersion7(), clone.Data.User1);
    }

    [Fact]
    public async Task SRS_IAM_03_a_pair_is_recorded_once()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(SRS_IAM_03_a_pair_is_recorded_once));
        await using var api = await Session.BeginAsync(clone.Database, DatabaseRoles.Api);

        await api.ExecAsync(Insert, "ana.test@stud.ura.example", clone.Data.LeafGroup, clone.Data.User1);
        await api.ExpectErrorAsync("23505", "pending_student_membership_pk", Insert, "ana.test@stud.ura.example", clone.Data.LeafGroup, clone.Data.User1);
    }

    [Fact]
    public async Task SRS_IAM_03_only_the_api_role_has_privileges_and_row_level_security_is_on_but_not_forced()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(SRS_IAM_03_only_the_api_role_has_privileges_and_row_level_security_is_on_but_not_forced));
        await using var s = await Session.BeginAsync(clone.Database, DatabaseRoles.Migrator);

        foreach (var role in new[] { "anon", "authenticated", "service_role", "genesis_worker" })
        {
            (await s.ScalarAsync<bool>(
                "SELECT has_table_privilege($1, 'genesis.pending_student_membership', 'SELECT,INSERT,UPDATE,DELETE')", role))
                .Should().BeFalse(because: role);
        }

        (await s.ScalarAsync<bool>(
            "SELECT has_table_privilege('genesis_api', 'genesis.pending_student_membership', 'SELECT,INSERT,UPDATE,DELETE')")).Should().BeTrue();
        (await s.ScalarAsync<bool>(
            "SELECT relrowsecurity AND NOT relforcerowsecurity FROM pg_class WHERE oid = 'genesis.pending_student_membership'::regclass")).Should().BeTrue();
    }
}
