using Genesis.Database.Tests.Infrastructure;

namespace Genesis.Database.Tests.Schema;

/// <summary>
/// The PendingStudentMembership migrations (SRS-IAM-03, ADR-0017 §4): the e-mail is stored lower-case, a group that is
/// deleted drops its pending links, a pair is recorded once, only the API role can use the table, and since the
/// PendingMembershipScope migration the rows are visible and writable only in the faculty of the group (phase 4 review).
/// </summary>
public sealed class PendingStudentMembershipMigrationTests(PostgresFixture fixture)
{
    private const string Insert = "INSERT INTO pending_student_membership (email, student_group_id, created_by) VALUES ($1, $2, $3)";
    private const string Address = "ana.test@stud.ura.example";

    [Fact]
    public async Task SRS_IAM_03_the_api_can_record_read_and_delete_a_pending_link_in_the_faculty_of_the_group()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(SRS_IAM_03_the_api_can_record_read_and_delete_a_pending_link_in_the_faculty_of_the_group));
        await using var api = await Session.BeginAsync(clone.Database, DatabaseRoles.Api);
        await api.SetContextAsync(clone.Data.User1, [clone.Data.F1], ["faculty_secretariat"], "api");

        await api.ExecAsync(Insert, Address, clone.Data.LeafGroup, clone.Data.User1);

        (await api.ScalarAsync<long>("SELECT count(*) FROM pending_student_membership WHERE email = $1", Address)).Should().Be(1);
        (await api.ExecAsync("DELETE FROM pending_student_membership WHERE email = $1", Address)).Should().Be(1);
    }

    [Fact]
    public async Task SRS_IAM_03_another_faculty_neither_sees_nor_writes_nor_deletes_the_links_of_a_group()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(SRS_IAM_03_another_faculty_neither_sees_nor_writes_nor_deletes_the_links_of_a_group));
        await using (var owner = await Session.BeginAsync(clone.Database, DatabaseRoles.Api))
        {
            await owner.SetContextAsync(clone.Data.User1, [clone.Data.F1], ["faculty_secretariat"], "api");
            await owner.ExecAsync(Insert, Address, clone.Data.LeafGroup, clone.Data.User1);
            await owner.CommitAsync();
        }

        await using var other = await Session.BeginAsync(clone.Database, DatabaseRoles.Api);
        await other.SetContextAsync(clone.Data.User1, [clone.Data.F2], ["faculty_secretariat"], "api");

        (await other.ScalarAsync<long>("SELECT count(*) FROM pending_student_membership")).Should().Be(0);
        (await other.ExecAsync("DELETE FROM pending_student_membership WHERE email = $1", Address)).Should().Be(0);
        await other.ExpectErrorAsync("42501", null, Insert, "other@stud.ura.example", clone.Data.LeafGroup, clone.Data.User1);
    }

    [Fact]
    public async Task SRS_IAM_03_the_general_secretariat_reads_every_group_but_writes_none_and_the_administrator_writes()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(SRS_IAM_03_the_general_secretariat_reads_every_group_but_writes_none_and_the_administrator_writes));
        await using (var admin = await Session.BeginAsync(clone.Database, DatabaseRoles.Api))
        {
            await admin.SetContextAsync(clone.Data.User1, roles: ["admin"], context: "api");
            await admin.ExecAsync(Insert, Address, clone.Data.LeafGroup, clone.Data.User1);
            await admin.CommitAsync();
        }

        await using var general = await Session.BeginAsync(clone.Database, DatabaseRoles.Api);
        await general.SetContextAsync(clone.Data.User1, roles: ["general_secretariat"], context: "api");

        (await general.ScalarAsync<long>("SELECT count(*) FROM pending_student_membership WHERE email = $1", Address)).Should().Be(1);
        (await general.ExecAsync("DELETE FROM pending_student_membership WHERE email = $1", Address)).Should().Be(0);
        await general.ExpectErrorAsync("42501", null, Insert, "other@stud.ura.example", clone.Data.LeafGroup, clone.Data.User1);
    }

    [Fact]
    public async Task SRS_IAM_03_the_first_sign_in_reads_and_consumes_the_links_in_a_system_context_and_no_context_sees_nothing()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(SRS_IAM_03_the_first_sign_in_reads_and_consumes_the_links_in_a_system_context_and_no_context_sees_nothing));
        await using (var owner = await Session.BeginAsync(clone.Database, DatabaseRoles.Api))
        {
            await owner.SetContextAsync(clone.Data.User1, [clone.Data.F1], ["faculty_secretariat"], "api");
            await owner.ExecAsync(Insert, Address, clone.Data.LeafGroup, clone.Data.User1);
            await owner.CommitAsync();
        }

        await using (var nobody = await Session.BeginAsync(clone.Database, DatabaseRoles.Api))
        {
            (await nobody.ScalarAsync<long>("SELECT count(*) FROM pending_student_membership")).Should().Be(0);
        }

        await using var system = await Session.BeginAsync(clone.Database, DatabaseRoles.Api);
        await system.SetContextAsync(context: "system_job");
        (await system.ScalarAsync<long>("SELECT count(*) FROM pending_student_membership WHERE email = $1", Address)).Should().Be(1);
        (await system.ExecAsync("DELETE FROM pending_student_membership WHERE email = $1", Address)).Should().Be(1);
    }

    [Fact]
    public async Task SRS_IAM_03_an_upper_case_or_malformed_email_is_refused()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(SRS_IAM_03_an_upper_case_or_malformed_email_is_refused));
        await using var api = await Session.BeginAsync(clone.Database, DatabaseRoles.Api);
        await api.SetContextAsync(context: "system_job");

        await api.ExpectErrorAsync("23514", "pending_student_membership_email_ck", Insert, "Ana.Test@stud.ura.example", clone.Data.LeafGroup, clone.Data.User1);
        await api.ExpectErrorAsync("23514", "pending_student_membership_email_ck", Insert, "no-at-sign", clone.Data.LeafGroup, clone.Data.User1);
    }

    [Fact]
    public async Task SRS_IAM_03_a_missing_group_is_refused()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(SRS_IAM_03_a_missing_group_is_refused));
        await using var api = await Session.BeginAsync(clone.Database, DatabaseRoles.Api);
        await api.SetContextAsync(context: "system_job");

        await api.ExpectErrorAsync("23503", "pending_student_membership_group_fk", Insert, Address, Guid.CreateVersion7(), clone.Data.User1);
    }

    [Fact]
    public async Task SRS_IAM_03_a_pair_is_recorded_once()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(SRS_IAM_03_a_pair_is_recorded_once));
        await using var api = await Session.BeginAsync(clone.Database, DatabaseRoles.Api);
        await api.SetContextAsync(context: "system_job");

        await api.ExecAsync(Insert, Address, clone.Data.LeafGroup, clone.Data.User1);
        await api.ExpectErrorAsync("23505", "pending_student_membership_pk", Insert, Address, clone.Data.LeafGroup, clone.Data.User1);
    }

    [Fact]
    public async Task SRS_IAM_03_a_deleted_group_drops_its_pending_links()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(SRS_IAM_03_a_deleted_group_drops_its_pending_links));
        await using var owner = await Session.BeginAsync(clone.Database, DatabaseRoles.Migrator);
        var group = await clone.Data.NewLeafGroupAsync(owner);
        await owner.ExecAsync(Insert, Address, group, clone.Data.User1);
        await owner.ExecAsync(Insert, "other@stud.ura.example", clone.Data.LeafGroup, clone.Data.User1);

        await owner.ExecAsync("DELETE FROM student_group WHERE id = $1", group);

        (await owner.ScalarAsync<long>("SELECT count(*) FROM pending_student_membership WHERE student_group_id = $1", group)).Should().Be(0);
        (await owner.ScalarAsync<long>("SELECT count(*) FROM pending_student_membership")).Should().Be(1);
    }

    [Fact]
    public async Task SRS_IAM_03_only_the_api_role_reads_inserts_and_deletes_and_nobody_updates()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(SRS_IAM_03_only_the_api_role_reads_inserts_and_deletes_and_nobody_updates));
        await using var s = await Session.BeginAsync(clone.Database, DatabaseRoles.Migrator);

        // has_table_privilege with a list is true when any one of them is held, so each privilege is asked on its own.
        foreach (var role in new[] { "anon", "authenticated", "service_role", "genesis_worker" })
        {
            foreach (var privilege in new[] { "SELECT", "INSERT", "UPDATE", "DELETE" })
            {
                (await s.ScalarAsync<bool>("SELECT has_table_privilege($1, 'genesis.pending_student_membership', $2)", role, privilege))
                    .Should().BeFalse(because: $"{role} {privilege}");
            }
        }

        foreach (var (privilege, held) in new[] { ("SELECT", true), ("INSERT", true), ("DELETE", true), ("UPDATE", false) })
        {
            (await s.ScalarAsync<bool>("SELECT has_table_privilege('genesis_api', 'genesis.pending_student_membership', $1)", privilege))
                .Should().Be(held, because: privilege);
        }

        (await s.ScalarAsync<bool>(
            "SELECT relrowsecurity AND NOT relforcerowsecurity FROM pg_class WHERE oid = 'genesis.pending_student_membership'::regclass")).Should().BeTrue();
        (await s.ScalarAsync<long>(
            "SELECT count(*) FROM pg_policies WHERE schemaname = 'genesis' AND tablename = 'pending_student_membership' AND policyname = 'api_all'")).Should().Be(0);
    }
}
