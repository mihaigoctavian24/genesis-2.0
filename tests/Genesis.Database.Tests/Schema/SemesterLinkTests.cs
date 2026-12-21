using Genesis.Database.Tests.Infrastructure;
using Npgsql;

namespace Genesis.Database.Tests.Schema;

/// <summary>
/// SRS-DAT-08: commitments, occurrences, versions, rules and force-majeure requests belong to a semester, directly or
/// through a documented parent, so a semester can be archived and later partitioned. Asserted on the catalog.
/// </summary>
public sealed class SemesterLinkTests(PostgresFixture fixture) : IAsyncLifetime
{
    private TestDatabase _db = null!;
    private HashSet<(string Child, string Column, string Parent)> _foreignKeys = [];

    public async ValueTask InitializeAsync()
    {
        _db = await fixture.CloneAsync(nameof(SemesterLinkTests));
        await using var connection = await _db.OpenAsync(DatabaseRoles.Migrator);
        await using var command = new NpgsqlCommand(
            """
            SELECT c.relname, a.attname, p.relname
            FROM pg_constraint k
            JOIN pg_class c ON c.oid = k.conrelid
            JOIN pg_class p ON p.oid = k.confrelid
            JOIN pg_namespace n ON n.oid = c.relnamespace
            CROSS JOIN LATERAL unnest(k.conkey) AS col(attnum)
            JOIN pg_attribute a ON a.attrelid = k.conrelid AND a.attnum = col.attnum
            WHERE k.contype = 'f' AND n.nspname = 'genesis'
            """,
            connection);
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            _foreignKeys.Add((reader.GetString(0), reader.GetString(1), reader.GetString(2)));
        }
    }

    public async ValueTask DisposeAsync() => await _db.DisposeAsync();

    public static TheoryData<string> DirectTables() =>
        ["timetable", "session_occurrence", "booking", "conflict_thread", "constraint_override", "scheduling_rule", "commitment", "course_offering"];

    /// <summary>Tables that reach the semester through a parent: (table, parent it references).</summary>
    public static TheoryData<string, string> ThroughParent() => new()
    {
        { "generation_run", "timetable" },
        { "timetable_version", "timetable" },
        { "placement", "timetable_version" },
        { "generation_snapshot", "generation_run" },
        { "reconciliation_item", "timetable_version" },
        { "meeting_series", "component_section" },
        { "component_section", "offering_component" },
        { "offering_component", "course_offering" },
        { "conflict_proposal", "conflict_thread" },
        { "conflict_item", "conflict_thread" },
        { "conflict_participant", "conflict_thread" },
        { "conflict_message", "conflict_thread" },
        { "conflict_proposal_vote", "conflict_proposal" },
        { "conflict_thread_watcher", "conflict_thread" },
        { "override_approval", "constraint_override" },
    };

    [Theory]
    [MemberData(nameof(DirectTables))]
    public void The_table_carries_a_semester_id_that_references_the_semester_or_a_row_bound_to_it(string table) =>
        _foreignKeys.Any(fk => fk.Child == table && fk.Column == "semester_id" && (fk.Parent == "semester" || Reaches(fk.Parent)))
            .Should().BeTrue(because: $"{table}.semester_id must reference the semester (an occurrence references the teaching week of its semester)");

    [Theory]
    [MemberData(nameof(ThroughParent))]
    public void The_table_reaches_the_semester_through_its_documented_parent(string table, string parent)
    {
        _foreignKeys.Should().Contain(fk => fk.Child == table && fk.Parent == parent, because: $"{table} must reference {parent}");
        Reaches(parent).Should().BeTrue(because: $"{parent} must reach genesis.semester");
    }

    [Fact]
    public void The_optional_links_of_the_audit_log_and_exchange_jobs_reference_the_semester() =>
        _foreignKeys.Should().Contain(("audit_event", "semester_id", "semester")).And.Contain(("exchange_job", "semester_id", "semester"));

    private bool Reaches(string table, HashSet<string>? seen = null)
    {
        seen ??= [];
        if (!seen.Add(table))
        {
            return false;
        }

        return _foreignKeys.Any(fk => fk.Child == table && (fk.Parent == "semester" || Reaches(fk.Parent, seen)));
    }
}
