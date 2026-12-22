using System.Net;
using Genesis.Contracts.Academic;
using Genesis.Database.Tests.Infrastructure;

namespace Genesis.Database.Tests.Academic;

/// <summary>
/// TC-54 (D-23, D-24; SRS-ACA-13, SRS-ACA-14, SRS-INT-COM-05): faculty A proposes a group of faculty B, B rejects it with a reason,
/// A proposes it again, and B accepts; only B decides, only from <c>proposed</c>, and an acceptance retried with the same
/// <c>Idempotency-Key</c> replays.
/// </summary>
public sealed class TC54_CouplingAgreementTests(PostgresFixture fixture) : IAsyncLifetime
{
    private AcademicTestData _academic = null!;
    private OfferingTestData _offerings = null!;
    private CouplingTestData _couplings = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _academic = await AcademicTestData.CreateAsync(fixture, nameof(TC54_CouplingAgreementTests));
        _offerings = new OfferingTestData(_academic);
        _couplings = new CouplingTestData(_offerings);
        await _offerings.AddFullPeriodAsync();
    }

    public async ValueTask DisposeAsync() => await _academic.DisposeAsync();

    private HttpClient FacultyA => _academic.Sf(_academic.F1);

    private HttpClient FacultyB => _academic.Sf(_academic.F2);

    [Fact]
    public async Task TC54_proposed_then_rejected_then_proposed_again_then_accepted()
    {
        var offered = await _offerings.OfferLectureAsync("TC54", 2);
        var groupOfB = await _couplings.NewGroupOfAsync(_academic.F2);
        var third = (await _academic.CreateFacultyAsync()).Faculty.Id;
        var facultyC = _academic.Sf(third);

        // A proposes a group of B: it enters as proposed, with who asked.
        var (proposed, _) = await CouplingTestData.AddAsync(FacultyA, offered.Offering, groupOfB.Id);
        var row = proposed.Single(a => a.GroupId == groupOfB.Id);
        (row.Status, row.JointType, row.FacultyId).Should().Be(("proposed", "cross_faculty", _academic.F2));
        row.RequestedBy.Should().NotBeNull();
        row.DecidedAt.Should().BeNull();
        proposed.Where(a => a.GroupId != groupOfB.Id).Should().OnlyContain(a => a.Status == "accepted" && a.JointType == "none");

        // Only B decides: A, which proposed it, and a third faculty are refused for every verb, and nothing changes.
        foreach (var verb in new[] { "accept", "reject", "comment" })
        {
            object? body = verb switch { "reject" => new CouplingDecision("Not for us."), "comment" => new CouplingComment("Not for us."), _ => null };
            foreach (var other in new[] { FacultyA, facultyC })
            {
                using var refused = await CouplingTestData.DecideAsync(other, offered.Offering, groupOfB.Id, verb, body);
                refused.StatusCode.Should().Be(HttpStatusCode.Forbidden, because: verb);
            }
        }

        (await CouplingTestData.ReadAsync(FacultyA, offered.Offering)).Audience.Single(a => a.GroupId == groupOfB.Id).Status.Should().Be("proposed");

        // A refusal needs a reason.
        using (var blank = await CouplingTestData.DecideAsync(FacultyB, offered.Offering, groupOfB.Id, "reject", new CouplingDecision("   ")))
        {
            blank.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
            (await blank.Content.ReadAsStringAsync(Ct)).Should().Contain("academic.coupling.reason_required");
        }

        // B rejects with a reason.
        using (var rejected = await CouplingTestData.DecideAsync(FacultyB, offered.Offering, groupOfB.Id, "reject", new CouplingDecision("The group has no free slots.")))
        {
            var decided = await AcademicTestData.ReadAsync<AudienceDto>(rejected);
            (decided.Status, decided.Comment).Should().Be(("rejected", "The group has no free slots."));
            decided.DecidedAt.Should().NotBeNull();
        }

        // A rejected group cannot be decided on again.
        foreach (var verb in new[] { "accept", "comment" })
        {
            using var again = await CouplingTestData.DecideAsync(FacultyB, offered.Offering, groupOfB.Id, verb, verb == "comment" ? new CouplingComment("Reconsider.") : null);
            again.StatusCode.Should().Be(HttpStatusCode.Conflict, because: verb);
            (await again.Content.ReadAsStringAsync(Ct)).Should().Contain("academic.coupling.not_proposed");
        }

        // A names the group again: it is proposed anew and the old reason is gone from the row.
        var (renegotiated, _) = await CouplingTestData.AddAsync(FacultyA, offered.Offering);
        var again2 = renegotiated.Single(a => a.GroupId == groupOfB.Id);
        (again2.Status, again2.Comment, again2.DecidedAt, again2.AcceptedBy).Should().Be(("proposed", null, null, null));

        // The audit trail keeps the reason: the rejection carries it as the new comment, the return to proposed as the old one.
        var diffs = await _couplings.AuditDiffsAsync(offered.Offering);
        diffs.Should().Contain(d => d.Contains("The group has no free slots.", StringComparison.Ordinal) && d.Contains("\"rejected\"", StringComparison.Ordinal));
        diffs.Count(d => d.Contains("The group has no free slots.", StringComparison.Ordinal)).Should().BeGreaterThanOrEqualTo(2);

        // B accepts; the same Idempotency-Key replays the answer, another key finds nothing proposed.
        using var accepted = await CouplingTestData.DecideAsync(FacultyB, offered.Offering, groupOfB.Id, "accept", idempotencyKey: "tc54-accept-0001");
        var final = await AcademicTestData.ReadAsync<AudienceDto>(accepted);
        (final.Status, final.Comment).Should().Be(("accepted", null));
        final.AcceptedBy.Should().NotBeNull();
        final.DecidedAt.Should().NotBeNull();

        using var replay = await CouplingTestData.DecideAsync(FacultyB, offered.Offering, groupOfB.Id, "accept", idempotencyKey: "tc54-accept-0001");
        replay.StatusCode.Should().Be(HttpStatusCode.OK);
        replay.Headers.GetValues("Idempotent-Replayed").Should().Equal("true");
        (await AcademicTestData.ReadAsync<AudienceDto>(replay)).Should().BeEquivalentTo(final);

        using var second = await CouplingTestData.DecideAsync(FacultyB, offered.Offering, groupOfB.Id, "accept", idempotencyKey: "tc54-accept-0002");
        second.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await second.Content.ReadAsStringAsync(Ct)).Should().Contain("academic.coupling.not_proposed");

        (await CouplingTestData.ReadAsync(FacultyA, offered.Offering)).Audience.Single(a => a.GroupId == groupOfB.Id).Status.Should().Be("accepted");
    }
}
