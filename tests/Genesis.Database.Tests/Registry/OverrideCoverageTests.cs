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
}
