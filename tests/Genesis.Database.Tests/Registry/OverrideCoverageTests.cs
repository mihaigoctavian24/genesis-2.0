using Genesis.Database.Tests.Infrastructure;

namespace Genesis.Database.Tests.Registry;

public enum OverrideVariant
{
    ApprovedExactPair,
    ApprovedForOtherWeek,
    RequestedNotApproved,
    ExamBookingOverlapsCoveredPair,
}

/// <summary>Stages a force-majeure situation; the caller decides what the COMMIT must do.</summary>
public static class OverrideCoverageScenarios
{
    private const int Week = 3;

    public static async Task<Session> StageAsync(ScenarioFixture fixture, OverrideVariant variant)
    {
        var sc = fixture.Data;
        var s = await fixture.BeginAsync(DatabaseRoles.Migrator);
        await s.LockAsync(sc.OpenSemester);
        var group = await sc.NewLeafGroupAsync(s);
        var seriesA = await sc.NewSeriesAsync(s);
        var seriesB = await sc.NewSeriesAsync(s);
        var occurrenceA = await sc.NewOccurrenceAsync(s, seriesA, Week, SqlHelpers.At(10, 10, 0), SqlHelpers.At(10, 11, 20), sc.Room1);
        var occurrenceB = await sc.NewOccurrenceAsync(s, seriesB, Week, SqlHelpers.At(10, 10, 30), SqlHelpers.At(10, 11, 50), sc.Room2);
        var mask = variant == OverrideVariant.ApprovedForOtherWeek ? 1L << 5 : 1L << (Week - 1);
        var status = variant == OverrideVariant.RequestedNotApproved ? "requested" : "approved";
        var overrideId = await sc.NewGroupOverrideAsync(s, seriesA, seriesB, mask, group, status);

        await sc.InsertCommitmentAsync(s, "group", group, SqlHelpers.At(10, 10, 0), SqlHelpers.At(10, 11, 20), occurrence: occurrenceA);
        await sc.InsertCommitmentAsync(s, "group", group, SqlHelpers.At(10, 10, 30), SqlHelpers.At(10, 11, 50), occurrence: occurrenceB, overrideId: overrideId);
        if (variant == OverrideVariant.ExamBookingOverlapsCoveredPair)
        {
            // Overlaps only the overridden row, so the exclusion constraint cannot refuse it: the deferred trigger must.
            await sc.InsertCommitmentAsync(
                s, "group", group, SqlHelpers.At(10, 11, 30), SqlHelpers.At(10, 12, 30), booking: sc.ExamBooking, bookingSource: "exam");
        }

        return s;
    }
}

public sealed class OverrideCoverageTests(ScenarioFixture fixture) : IClassFixture<ScenarioFixture>
{
    [Fact]
    public async Task TC45a_approved_override_covering_exactly_the_pair_commits()
    {
        await using var s = await OverrideCoverageScenarios.StageAsync(fixture, OverrideVariant.ApprovedExactPair);
        await s.CommitAsync();
    }

    [Fact]
    public async Task TC45b_override_not_covering_the_overlap_is_refused_at_commit()
    {
        await using var s = await OverrideCoverageScenarios.StageAsync(fixture, OverrideVariant.ApprovedForOtherWeek);
        await SqlHelpers.ExpectSqlStateAsync(() => s.CommitAsync(), "23P01", "commitment_override_coverage");
    }

    [Fact]
    public async Task TC45c_requested_override_is_refused_at_commit()
    {
        await using var s = await OverrideCoverageScenarios.StageAsync(fixture, OverrideVariant.RequestedNotApproved);
        await SqlHelpers.ExpectSqlStateAsync(() => s.CommitAsync(), "23P01", "commitment_override_coverage");
    }

    [Fact]
    public async Task TC45d_group_commitment_from_an_exam_booking_over_the_covered_pair_is_refused_at_commit()
    {
        await using var s = await OverrideCoverageScenarios.StageAsync(fixture, OverrideVariant.ExamBookingOverlapsCoveredPair);
        await SqlHelpers.ExpectSqlStateAsync(() => s.CommitAsync(), "23P01", "commitment_override_coverage");
    }

    [Theory]
    [InlineData("another_series")]
    [InlineData("to_a_proposal")]
    public async Task Repointing_a_covered_commitments_source_outside_the_approved_pair_is_refused_at_commit(string move)
    {
        // A-WR-03: the coverage check depends on the source, so a change of the source columns alone must run it again.
        var sc = fixture.Data;
        Guid covered;
        Guid occurrenceC;
        Guid proposal;
        await using (var setup = await fixture.BeginAsync(DatabaseRoles.Migrator))
        {
            await setup.LockAsync(sc.OpenSemester);
            var group = await sc.NewLeafGroupAsync(setup);
            var seriesA = await sc.NewSeriesAsync(setup);
            var seriesB = await sc.NewSeriesAsync(setup);
            var seriesC = await sc.NewSeriesAsync(setup);
            var occurrenceA = await sc.NewOccurrenceAsync(setup, seriesA, 3, SqlHelpers.At(11, 10, 0), SqlHelpers.At(11, 11, 20), sc.Room1);
            var occurrenceB = await sc.NewOccurrenceAsync(setup, seriesB, 3, SqlHelpers.At(11, 10, 30), SqlHelpers.At(11, 11, 50), sc.Room2);
            occurrenceC = await sc.NewOccurrenceAsync(setup, seriesC, 3, SqlHelpers.At(11, 10, 30), SqlHelpers.At(11, 11, 50), sc.Room2);
            proposal = await sc.NewProposalAsync(setup, await sc.NewThreadAsync(setup));
            var overrideId = await sc.NewGroupOverrideAsync(setup, seriesA, seriesB, 1L << 2, group, "approved");
            await sc.InsertCommitmentAsync(setup, "group", group, SqlHelpers.At(11, 10, 0), SqlHelpers.At(11, 11, 20), occurrence: occurrenceA);
            covered = await sc.InsertCommitmentAsync(
                setup, "group", group, SqlHelpers.At(11, 10, 30), SqlHelpers.At(11, 11, 50), status: "held", occurrence: occurrenceB, overrideId: overrideId);
            await setup.CommitAsync();
        }

        await using var s = await fixture.BeginAsync(DatabaseRoles.Migrator);
        await s.LockAsync(sc.OpenSemester);
        var update = move == "another_series"
            ? s.ExecAsync("UPDATE commitment SET occurrence_id = $2 WHERE id = $1", covered, occurrenceC)
            : s.ExecAsync("UPDATE commitment SET source_kind = 'proposal', occurrence_id = NULL, proposal_id = $2 WHERE id = $1", covered, proposal);
        (await update).Should().Be(1);
        await SqlHelpers.ExpectSqlStateAsync(() => s.CommitAsync(), "23P01", "commitment_override_coverage");
    }
}
