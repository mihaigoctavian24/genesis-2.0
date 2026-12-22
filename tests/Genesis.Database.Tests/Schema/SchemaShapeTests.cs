using Genesis.Database.Tests.Infrastructure;
using Npgsql;

namespace Genesis.Database.Tests.Schema;

public sealed class SchemaShapeTests(PostgresFixture fixture) : IAsyncLifetime
{
    private TestDatabase _db = null!;

    public async ValueTask InitializeAsync() => _db = await fixture.CloneAsync(nameof(SchemaShapeTests));

    public async ValueTask DisposeAsync() => await _db.DisposeAsync();

    public static TheoryData<string> SpacesAndInstitutionTables() =>
        ["institution", "faculty", "building", "room_feature_definition"];

    public static TheoryData<string> CalendarTables() =>
        ["academic_year", "semester", "teaching_week", "delivery_period", "calendar_exception", "planning_phase", "time_grid"];

    public static TheoryData<string> AcademicStructureTables() =>
        ["department", "program", "student_group", "course", "course_offering", "offering_audience",
         "offering_component", "component_section", "section_group", "section_teacher"];

    public static TheoryData<string> TeacherIdentityAndProfileTables() =>
        ["teacher", "teacher_faculty_assignment", "teacher_availability", "teacher_unavailability",
         "app_user", "role_assignment", "student_membership", "engine_profile"];

    public static TheoryData<string> RoomsTimetablesAndBookingTables() =>
        ["room", "room_composition", "timetable", "generation_run", "timetable_version", "generation_snapshot",
         "job_outbox", "reconciliation_item", "meeting_series", "placement", "session_occurrence", "booking"];

    public static TheoryData<string> ConflictRuleAndCommitmentTables() =>
        ["conflict_thread", "conflict_proposal", "conflict_item", "conflict_participant", "conflict_message",
         "conflict_proposal_vote", "conflict_thread_watcher", "constraint_override", "override_approval",
         "scheduling_rule", "commitment"];

    public static TheoryData<string> IdentityNotificationAuditAndExchangeTables() =>
        ["user_invitation", "notification", "notification_preference", "email_outbox", "action_token",
         "audit_event", "ics_feed", "push_subscription", "exchange_job", "idempotency_request"];

    private async Task<T> ScalarAsync<T>(string sql)
    {
        await using var connection = await _db.OpenAsync(DatabaseRoles.Admin);
        await using var command = new NpgsqlCommand(sql, connection);
        return (T)(await command.ExecuteScalarAsync())!;
    }

    private async Task AssertTableExistsAsync(string table) =>
        Assert.True(
            await ScalarAsync<bool>($"SELECT to_regclass('genesis.{table}') IS NOT NULL"),
            $"genesis.{table} is missing");

    [Theory]
    [MemberData(nameof(SpacesAndInstitutionTables))]
    public Task InstitutionAndSpacesTableExists(string table) => AssertTableExistsAsync(table);

    [Theory]
    [MemberData(nameof(CalendarTables))]
    public Task CalendarTableExists(string table) => AssertTableExistsAsync(table);

    [Theory]
    [MemberData(nameof(AcademicStructureTables))]
    public Task AcademicStructureTableExists(string table) => AssertTableExistsAsync(table);

    [Theory]
    [MemberData(nameof(TeacherIdentityAndProfileTables))]
    public Task TeacherIdentityAndProfileTableExists(string table) => AssertTableExistsAsync(table);

    [Theory]
    [MemberData(nameof(RoomsTimetablesAndBookingTables))]
    public Task RoomsTimetablesAndBookingTableExists(string table) => AssertTableExistsAsync(table);

    [Theory]
    [MemberData(nameof(ConflictRuleAndCommitmentTables))]
    public Task ConflictRuleAndCommitmentTableExists(string table) => AssertTableExistsAsync(table);

    [Theory]
    [MemberData(nameof(IdentityNotificationAuditAndExchangeTables))]
    public Task IdentityNotificationAuditAndExchangeTableExists(string table) => AssertTableExistsAsync(table);

    [Fact]
    public async Task InvitedByIsNullable() =>
        Assert.Equal("YES", await ScalarAsync<string>(
            "SELECT is_nullable FROM information_schema.columns WHERE table_schema = 'genesis' AND table_name = 'user_invitation' AND column_name = 'invited_by'"));

    [Theory]
    [InlineData("timetable_published_version_fk", true)]
    [InlineData("generation_run_base_version_fk", false)]
    [InlineData("generation_run_result_version_fk", true)]
    [InlineData("conflict_thread_accepted_fk", true)]
    [InlineData("booking_thread_fk", false)]
    [InlineData("app_user_invitation_fk", false)]
    [InlineData("conflict_item_commitment_fk", false)]
    [InlineData("reconciliation_item_series_fk", false)]
    public async Task CycleConstraintExists(string name, bool deferred) =>
        Assert.True(await ScalarAsync<bool>(
            $"SELECT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = '{name}' AND contype = 'f' AND condeferrable = {deferred} AND condeferred = {deferred})"));

    [Fact]
    public async Task CommitmentHasTheExclusionConstraint() =>
        Assert.True(await ScalarAsync<bool>(
            "SELECT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'commitment_no_overlap' AND contype = 'x' AND conrelid = 'genesis.commitment'::regclass)"));

    [Fact]
    public async Task OverrideCoverageTriggerIsDeferrableAndInitiallyDeferred() =>
        Assert.True(await ScalarAsync<bool>(
            "SELECT tgdeferrable AND tginitdeferred FROM pg_trigger WHERE tgname = 'commitment_override_coverage' AND tgrelid = 'genesis.commitment'::regclass"));

    [Fact]
    public async Task GenesisSchemaHasExactlyTheExpectedTables()
    {
        Assert.Equal(63L, await ScalarAsync<long>(
            """
            SELECT count(*) FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE n.nspname = 'genesis' AND c.relkind IN ('r', 'p')
            """));
    }

    [Theory]
    [InlineData("section_teacher_teacher_fk")]
    [InlineData("teacher_user_fk")]
    [InlineData("faculty_home_building_fk")]
    [InlineData("offering_audience_requested_by_fk")]
    public async Task DeferredForeignKeyExists(string name) =>
        Assert.True(await ScalarAsync<bool>(
            $"SELECT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = '{name}' AND contype = 'f')"));

    [Fact]
    public async Task NoApplicationRelationInPublicSchema()
    {
        var count = await ScalarAsync<long>(
            """
            SELECT count(*) FROM pg_class c
            JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE n.nspname = 'public' AND c.relkind IN ('r', 'p')
              AND NOT EXISTS (SELECT 1 FROM pg_depend d WHERE d.objid = c.oid AND d.deptype = 'e')
            """);
        Assert.Equal(0, count);
    }

    [Fact]
    public async Task ContextFunctionsExistAndTolerateMissingContext()
    {
        Assert.Equal(13L, await ScalarAsync<long>(
            "SELECT count(*) FROM pg_proc p JOIN pg_namespace n ON n.oid = p.pronamespace WHERE n.nspname = 'genesis' AND p.proname LIKE 'ctx\\_%'"));
        Assert.True(await ScalarAsync<bool>("SELECT genesis.ctx_user_id() IS NULL"));
        Assert.Equal("{}", await ScalarAsync<string>("SELECT genesis.ctx_faculty_ids()::text"));
        Assert.Equal("user", await ScalarAsync<string>("SELECT genesis.ctx_kind()"));
    }

    [Fact]
    public async Task InstitutionRejectsSecondRowAndInconsistentDomains()
    {
        await using var connection = await _db.OpenAsync(DatabaseRoles.Migrator);
        await using (var clear = new NpgsqlCommand("DELETE FROM genesis.institution", connection))
        {
            await clear.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }
        await Assert.ThrowsAsync<PostgresException>(async () =>
        {
            await using var command = new NpgsqlCommand(
                "INSERT INTO genesis.institution (id, name, short_name) VALUES (gen_random_uuid(), 'X', 'X')", connection);
            await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        });
        foreach (var values in new[]
        {
            "'{a.example}', '{b.example}'",
            "'{A.example}', '{}'",
            "'{x@a.example}', '{}'",
            "'{a.example, NULL}', '{}'",
        })
        {
            await Assert.ThrowsAsync<PostgresException>(async () =>
            {
                await using var command = new NpgsqlCommand(
                    $"INSERT INTO genesis.institution (id, name, short_name, allowed_email_domains, student_email_domains) VALUES ('00000000-0000-0000-0000-000000000001', 'X', 'X', {values})",
                    connection);
                await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
            });
        }
        await using var ok = new NpgsqlCommand(
            "INSERT INTO genesis.institution (id, name, short_name, allowed_email_domains, student_email_domains) VALUES ('00000000-0000-0000-0000-000000000001', 'X', 'X', '{a.example, s.a.example}', '{s.a.example}')",
            connection);
        Assert.Equal(1, await ok.ExecuteNonQueryAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("commitment", "commitment_lock_ins")]
    [InlineData("commitment", "commitment_lock_upd")]
    [InlineData("commitment", "commitment_lock_del")]
    [InlineData("commitment", "commitment_semester_immutable")]
    [InlineData("commitment", "commitment_no_truncate")]
    [InlineData("audit_event", "audit_event_append_only")]
    [InlineData("audit_event", "audit_event_no_truncate")]
    [InlineData("commitment", "commitment_semester_writable")]
    [InlineData("booking", "booking_semester_writable")]
    [InlineData("session_occurrence", "session_occurrence_semester_writable")]
    [InlineData("scheduling_rule", "scheduling_rule_semester_writable")]
    [InlineData("constraint_override", "constraint_override_semester_writable")]
    [InlineData("conflict_thread", "conflict_thread_semester_writable")]
    [InlineData("teacher_availability", "teacher_availability_semester_writable")]
    public async Task GuardTriggerExists(string table, string trigger) =>
        Assert.True(await ScalarAsync<bool>(
            $"SELECT EXISTS (SELECT 1 FROM pg_trigger WHERE tgname = '{trigger}' AND tgrelid = 'genesis.{table}'::regclass AND NOT tgisinternal)"));

    [Theory]
    [InlineData("institution", 1)]
    [InlineData("room_feature_definition", 6)]
    [InlineData("engine_profile", 3)]
    [InlineData("time_grid", 3)]
    public async Task ReferenceDataIsPresent(string table, long expected) =>
        Assert.Equal(expected, await ScalarAsync<long>($"SELECT count(*) FROM genesis.{table}"));

    [Fact]
    public async Task EveryTableHasRowLevelSecurityAndNoneIsForced()
    {
        Assert.Equal(63L, await ScalarAsync<long>(
            """
            SELECT count(*) FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE n.nspname = 'genesis' AND c.relkind IN ('r', 'p') AND c.relrowsecurity
            """));
        Assert.Equal(0L, await ScalarAsync<long>(
            """
            SELECT count(*) FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE n.nspname = 'genesis' AND c.relkind IN ('r', 'p') AND (NOT c.relrowsecurity OR c.relforcerowsecurity)
            """));
    }

    [Fact]
    public async Task PolicyCountsMatchTheDesign()
    {
        Assert.Equal(102L, await ScalarAsync<long>("SELECT count(*) FROM pg_policies WHERE schemaname = 'genesis'"));
        Assert.Equal(50L, await ScalarAsync<long>(
            "SELECT count(*) FROM pg_policies WHERE schemaname = 'genesis' AND policyname = 'api_all'"));
    }

    [Theory]
    [InlineData("genesis_api", "audit_event", "UPDATE", false)]
    [InlineData("genesis_api", "audit_event", "DELETE", false)]
    [InlineData("genesis_api", "audit_event", "INSERT", true)]
    [InlineData("genesis_api", "audit_event", "SELECT", true)]
    [InlineData("genesis_api", "generation_snapshot", "UPDATE", false)]
    [InlineData("genesis_api", "commitment", "INSERT", true)]
    [InlineData("genesis_worker", "commitment", "INSERT", false)]
    [InlineData("genesis_worker", "commitment", "UPDATE", false)]
    [InlineData("genesis_worker", "commitment", "DELETE", false)]
    [InlineData("genesis_worker", "audit_event", "INSERT", true)]
    [InlineData("genesis_worker", "audit_event", "UPDATE", false)]
    [InlineData("genesis_worker", "audit_event", "DELETE", false)]
    [InlineData("genesis_worker", "placement", "INSERT", true)]
    [InlineData("genesis_worker", "timetable_version", "INSERT", true)]
    [InlineData("genesis_worker", "generation_run", "SELECT", true)]
    [InlineData("genesis_worker", "generation_run", "INSERT", false)]
    public async Task TablePrivilegesFollowTheDesign(string role, string table, string privilege, bool expected) =>
        Assert.Equal(expected, await ScalarAsync<bool>($"SELECT has_table_privilege('{role}', 'genesis.{table}', '{privilege}')"));

    [Fact]
    public async Task WorkerCanUpdateOnlyTheRunStateColumns()
    {
        Assert.True(await ScalarAsync<bool>(
            "SELECT has_column_privilege('genesis_worker', 'genesis.generation_run', 'heartbeat_at', 'UPDATE')"));
        Assert.False(await ScalarAsync<bool>(
            "SELECT has_column_privilege('genesis_worker', 'genesis.generation_run', 'timetable_id', 'UPDATE')"));
    }

    [Theory]
    [InlineData("anon")]
    [InlineData("authenticated")]
    [InlineData("service_role")]
    public async Task SupabaseApiRolesHaveNoAccessToTheSchema(string role)
    {
        Assert.True(await ScalarAsync<bool>($"SELECT NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = '{role}')")
            || await ScalarAsync<bool>(
                $"""
                SELECT NOT has_schema_privilege('{role}', 'genesis', 'USAGE') AND NOT EXISTS (
                    SELECT 1 FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
                    WHERE n.nspname = 'genesis' AND c.relkind IN ('r', 'p')
                      AND has_table_privilege('{role}', c.oid, 'SELECT, INSERT, UPDATE, DELETE'))
                """));
    }
}
