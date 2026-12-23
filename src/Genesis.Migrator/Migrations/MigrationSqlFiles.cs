namespace Genesis.Migrator.Migrations;

/// <summary>
/// Closed file lists of the migrations that run embedded SQL. A migration runs exactly the files listed for its
/// resource prefix, in the listed order. An embedded file under the prefix that is not listed, or a listed file that is
/// missing, stops the migration: adding a file to the directory of a published migration would otherwise change that
/// migration on fresh databases only, while databases that already recorded it never run the new file.
/// A published list is immutable like the SQL it names; later changes are new migrations with lists of their own.
/// </summary>
public static class MigrationSqlFiles
{
    /// <summary>Resource prefix of <c>Migrations/Sql/Initial</c> (migration <c>20261222090000_InitialSchema</c>).</summary>
    public const string InitialPrefix = "Genesis.Migrator.Migrations.Sql.Initial.";

    /// <summary>The files of <c>20261222090000_InitialSchema</c>, in execution order (ordinal name order, as published).</summary>
    public static IReadOnlyList<string> Initial { get; } =
    [
        "0010_context_functions.sql",
        "0100_institution_and_faculties.sql",
        "0110_spaces_reference.sql",
        "0120_calendar.sql",
        "0130_academic_structure.sql",
        "0140_teachers.sql",
        "0150_identity_core.sql",
        "0160_engine_profiles.sql",
        "0200_rooms.sql",
        "0210_timetables_and_runs.sql",
        "0220_series_and_placements.sql",
        "0230_occurrences.sql",
        "0240_bookings.sql",
        "0250_conflicts.sql",
        "0260_rules_and_overrides.sql",
        "0270_commitment.sql",
        "0280_identity_notifications_audit_exchange.sql",
        "0290_cycle_and_deferred_keys.sql",
        "0300_commitment_semester_lock.sql",
        "0310_audit_append_only.sql",
        "0320_semester_archive_guard.sql",
        "0400_context_table_functions.sql",
        "0410_enable_rls.sql",
        "0420_policies.sql",
        "0430_worker_policies.sql",
        "0440_grants.sql",
        "0500_reference_data.sql",
    ];

    /// <summary>Resource prefix of <c>Migrations/Sql/ReviewHardening</c> (migration <c>20261222100000_ReviewHardening</c>).</summary>
    public const string ReviewHardeningPrefix = "Genesis.Migrator.Migrations.Sql.ReviewHardening.";

    /// <summary>The files of <c>20261222100000_ReviewHardening</c>, in execution order.</summary>
    public static IReadOnlyList<string> ReviewHardening { get; } =
    [
        "0010_semester_lock_two_key.sql",
        "0020_commitment_source_consistency.sql",
        "0030_override_coverage_columns.sql",
        "0040_override_subject_frozen.sql",
        "0050_student_group_leaf_guard.sql",
        "0060_placement_version_fixed.sql",
        "0070_semester_archive_guard.sql",
        "0080_faculty_short_code.sql",
        "0090_audit_event_api_policies.sql",
    ];

    /// <summary>Resource prefix of <c>Migrations/Sql/CalendarGuards</c> (migration <c>20261223090000_CalendarGuards</c>).</summary>
    public const string CalendarGuardsPrefix = "Genesis.Migrator.Migrations.Sql.CalendarGuards.";

    /// <summary>The files of <c>20261223090000_CalendarGuards</c>, in execution order.</summary>
    public static IReadOnlyList<string> CalendarGuards { get; } =
    [
        "0010_semester_has_published_timetable.sql",
        "0020_delivery_period_in_use.sql",
    ];

    /// <summary>Resource prefix of <c>Migrations/Sql/CalendarReviewHardening</c> (migration <c>20261224090000_CalendarReviewHardening</c>).</summary>
    public const string CalendarReviewHardeningPrefix = "Genesis.Migrator.Migrations.Sql.CalendarReviewHardening.";

    /// <summary>The files of <c>20261224090000_CalendarReviewHardening</c>, in execution order.</summary>
    public static IReadOnlyList<string> CalendarReviewHardening { get; } =
    [
        "0010_delivery_period_in_use_guard.sql",
    ];

    /// <summary>Resource prefix of <c>Migrations/Sql/SemesterDatesGuard</c> (migration <c>20261225090000_SemesterDatesGuard</c>).</summary>
    public const string SemesterDatesGuardPrefix = "Genesis.Migrator.Migrations.Sql.SemesterDatesGuard.";

    /// <summary>The files of <c>20261225090000_SemesterDatesGuard</c>, in execution order.</summary>
    public static IReadOnlyList<string> SemesterDatesGuard { get; } =
    [
        "0010_semester_no_overlap.sql",
        "0020_semester_within_year.sql",
    ];

    /// <summary>Resource prefix of <c>Migrations/Sql/PendingStudentMembership</c> (migration <c>20261226090000_PendingStudentMembership</c>).</summary>
    public const string PendingStudentMembershipPrefix = "Genesis.Migrator.Migrations.Sql.PendingStudentMembership.";

    /// <summary>The files of <c>20261226090000_PendingStudentMembership</c>, in execution order.</summary>
    public static IReadOnlyList<string> PendingStudentMembership { get; } =
    [
        "0010_table.sql",
    ];

    /// <summary>Resource prefix of <c>Migrations/Sql/PendingMembershipScope</c> (migration <c>20261227090000_PendingMembershipScope</c>).</summary>
    public const string PendingMembershipScopePrefix = "Genesis.Migrator.Migrations.Sql.PendingMembershipScope.";

    /// <summary>The files of <c>20261227090000_PendingMembershipScope</c>, in execution order.</summary>
    public static IReadOnlyList<string> PendingMembershipScope { get; } =
    [
        "0010_policies.sql",
    ];

    /// <summary>Resource prefix of <c>Migrations/Sql/RegistrySpaces</c> (migration <c>20261228090000_RegistrySpaces</c>).</summary>
    public const string RegistrySpacesPrefix = "Genesis.Migrator.Migrations.Sql.RegistrySpaces.";

    /// <summary>The files of <c>20261228090000_RegistrySpaces</c>, in execution order.</summary>
    public static IReadOnlyList<string> RegistrySpaces { get; } =
    [
        "0010_room_events_only.sql",
        "0020_room_has_published_occurrences.sql",
    ];

    /// <summary>Resource prefix of <c>Migrations/Sql/RegistryAcademic</c> (migration <c>20261229090000_RegistryAcademic</c>).</summary>
    public const string RegistryAcademicPrefix = "Genesis.Migrator.Migrations.Sql.RegistryAcademic.";

    /// <summary>The files of <c>20261229090000_RegistryAcademic</c>, in execution order.</summary>
    public static IReadOnlyList<string> RegistryAcademic { get; } =
    [
        "0010_offering_component_parity.sql",
        "0020_time_grid_session_minutes.sql",
    ];

    /// <summary>Resource prefix of <c>Migrations/Sql/RegistryRls</c> (migration <c>20261230090000_RegistryRls</c>).</summary>
    public const string RegistryRlsPrefix = "Genesis.Migrator.Migrations.Sql.RegistryRls.";

    /// <summary>The files of <c>20261230090000_RegistryRls</c>, in execution order.</summary>
    public static IReadOnlyList<string> RegistryRls { get; } =
    [
        "0010_faculty_write_helpers.sql",
        "0020_faculty_write_policies.sql",
    ];

    /// <summary>Resource prefix of <c>Migrations/Sql/AcademicReviewFixes</c> (migration <c>20261231180000_AcademicReviewFixes</c>).</summary>
    public const string AcademicReviewFixesPrefix = "Genesis.Migrator.Migrations.Sql.AcademicReviewFixes.";

    /// <summary>The files of <c>20261231180000_AcademicReviewFixes</c>, in execution order.</summary>
    public static IReadOnlyList<string> AcademicReviewFixes { get; } =
    [
        "0010_series_week_fit.sql",
        "0020_offering_children_policies.sql",
        "0030_offering_audience_roles.sql",
    ];

    /// <summary>Resource prefix of <c>Migrations/Sql/SpacesReviewFixes</c> (migration <c>20261231190000_SpacesReviewFixes</c>).</summary>
    public const string SpacesReviewFixesPrefix = "Genesis.Migrator.Migrations.Sql.SpacesReviewFixes.";

    /// <summary>The files of <c>20261231190000_SpacesReviewFixes</c>, in execution order.</summary>
    public static IReadOnlyList<string> SpacesReviewFixes { get; } =
    [
        "0010_room_composition_part_unique.sql",
        "0020_room_has_published_uses.sql",
    ];

    /// <summary>Resource prefix of <c>Migrations/Sql/InterfaceFields</c> (migration <c>20270102090000_InterfaceFields</c>).</summary>
    public const string InterfaceFieldsPrefix = "Genesis.Migrator.Migrations.Sql.InterfaceFields.";

    /// <summary>The files of <c>20270102090000_InterfaceFields</c>, in execution order.</summary>
    public static IReadOnlyList<string> InterfaceFields { get; } =
    [
        "0010_app_user_privacy_notice.sql",
        "0020_delivery_period_label_en.sql",
    ];

    /// <summary>The closed list for each resource prefix.</summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> ByPrefix { get; } =
        new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
        {
            [InitialPrefix] = Initial,
            [ReviewHardeningPrefix] = ReviewHardening,
            [CalendarGuardsPrefix] = CalendarGuards,
            [CalendarReviewHardeningPrefix] = CalendarReviewHardening,
            [SemesterDatesGuardPrefix] = SemesterDatesGuard,
            [PendingStudentMembershipPrefix] = PendingStudentMembership,
            [PendingMembershipScopePrefix] = PendingMembershipScope,
            [RegistrySpacesPrefix] = RegistrySpaces,
            [RegistryAcademicPrefix] = RegistryAcademic,
            [RegistryRlsPrefix] = RegistryRls,
            [AcademicReviewFixesPrefix] = AcademicReviewFixes,
            [SpacesReviewFixesPrefix] = SpacesReviewFixes,
            [InterfaceFieldsPrefix] = InterfaceFields,
        };
}
