using System.Globalization;
using Genesis.Database.Tests.Infrastructure;
using Genesis.Migrator;

namespace Genesis.Database.Tests.Schema;

/// <summary>
/// The RegistryAcademic migration (D-54): <c>offering_component.parity</c> defaults to <c>free</c> and accepts only
/// <c>free</c>, <c>odd</c> and <c>even</c>; <c>time_grid.session_minutes</c> defaults to 80 and is a positive multiple of 5
/// up to 720.
/// </summary>
public sealed class RegistryAcademicMigrationTests(PostgresFixture fixture)
{
    private const string CheckViolation = "23514";

    [Fact]
    public async Task SRS_ACA_06_parity_exists_defaults_to_free_and_existing_components_read_free()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(SRS_ACA_06_parity_exists_defaults_to_free_and_existing_components_read_free));
        await using var s = await Session.BeginAsync(clone.Database, DatabaseRoles.Migrator);

        (await s.ScalarAsync<long>(
            "SELECT count(*) FROM information_schema.columns WHERE table_schema = 'genesis' AND table_name = 'offering_component' " +
            "AND column_name = 'parity' AND is_nullable = 'NO' AND data_type = 'text' AND column_default LIKE '''free''%'")).Should().Be(1);
        (await s.ScalarAsync<long>("SELECT count(*) FROM offering_component WHERE parity <> 'free'")).Should().Be(0);
        (await s.ScalarAsync<long>("SELECT count(*) FROM offering_component")).Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task SRS_ACA_06_parity_accepts_odd_and_even_and_refuses_anything_else()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(SRS_ACA_06_parity_accepts_odd_and_even_and_refuses_anything_else));
        await using var s = await Session.BeginAsync(clone.Database, DatabaseRoles.Migrator);

        foreach (var parity in new[] { "odd", "even", "free" })
        {
            await s.ExecAsync("UPDATE offering_component SET parity = $2 WHERE id = $1", clone.Data.Component, parity);
            (await s.ScalarAsync<string>("SELECT parity FROM offering_component WHERE id = $1", clone.Data.Component)).Should().Be(parity);
        }

        foreach (var bad in new[] { "both", "ODD", "" })
        {
            await s.ExpectErrorAsync(CheckViolation, "offering_component_parity_ck", "UPDATE offering_component SET parity = $2 WHERE id = $1", clone.Data.Component, bad);
        }
    }

    [Fact]
    public async Task SRS_ACA_06_session_minutes_exists_defaults_to_80_and_existing_grids_read_80()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(SRS_ACA_06_session_minutes_exists_defaults_to_80_and_existing_grids_read_80));
        await using var s = await Session.BeginAsync(clone.Database, DatabaseRoles.Migrator);

        (await s.ScalarAsync<long>(
            "SELECT count(*) FROM information_schema.columns WHERE table_schema = 'genesis' AND table_name = 'time_grid' " +
            "AND column_name = 'session_minutes' AND is_nullable = 'NO' AND data_type = 'smallint' AND column_default = '80'")).Should().Be(1);
        (await s.ScalarAsync<long>("SELECT count(*) FROM time_grid WHERE session_minutes <> 80")).Should().Be(0);
        (await s.ScalarAsync<long>("SELECT count(*) FROM time_grid")).Should().BeGreaterThan(0);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(82)]
    [InlineData(-5)]
    [InlineData(725)]
    public async Task SRS_ACA_06_session_minutes_refuses_zero_negative_non_multiples_of_five_and_more_than_720(int minutes)
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(SRS_ACA_06_session_minutes_refuses_zero_negative_non_multiples_of_five_and_more_than_720) + minutes.ToString(CultureInfo.InvariantCulture));
        await using var s = await Session.BeginAsync(clone.Database, DatabaseRoles.Migrator);

        await s.ExpectErrorAsync(CheckViolation, "time_grid_session_minutes_ck", "UPDATE time_grid SET session_minutes = $1", (short)minutes);
    }

    [Theory]
    [InlineData(5)]
    [InlineData(80)]
    [InlineData(240)]
    [InlineData(720)]
    public async Task SRS_ACA_06_session_minutes_accepts_multiples_of_five_up_to_720(int minutes)
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(SRS_ACA_06_session_minutes_accepts_multiples_of_five_up_to_720) + minutes.ToString(CultureInfo.InvariantCulture));
        await using var s = await Session.BeginAsync(clone.Database, DatabaseRoles.Migrator);

        await s.ExecAsync("UPDATE time_grid SET session_minutes = $1", (short)minutes);
        (await s.ScalarAsync<long>("SELECT count(*) FROM time_grid WHERE session_minutes <> $1", (short)minutes)).Should().Be(0);
    }

    [Fact]
    public async Task SRS_ACA_06_the_migration_is_recorded_and_a_second_run_is_a_no_op()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(SRS_ACA_06_the_migration_is_recorded_and_a_second_run_is_a_no_op));
        var log = new StringWriter(CultureInfo.InvariantCulture);
        var exit = await MigratorApp.RunAsync(
            ["migrate", "--connection", clone.Database.ConnectionString(DatabaseRoles.Migrator)], environment: null, log, TestContext.Current.CancellationToken);

        exit.Should().Be(0, because: log.ToString());
        log.ToString().Should().Contain("No pending migrations.");
        await using var s = await Session.BeginAsync(clone.Database, DatabaseRoles.Migrator);
        (await s.ScalarAsync<long>(
            "SELECT count(*) FROM genesis_meta.\"__EFMigrationsHistory\" WHERE \"MigrationId\" = '20261229090000_RegistryAcademic'")).Should().Be(1);
    }
}
