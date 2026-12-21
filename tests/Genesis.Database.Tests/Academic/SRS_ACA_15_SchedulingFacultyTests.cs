using System.Net;
using Genesis.Database.Tests.Infrastructure;

namespace Genesis.Database.Tests.Academic;

/// <summary>
/// SRS-ACA-15 (D-16): the faculty that schedules a section is the initiating faculty unless the secretariat names another, and
/// the other must be present in the offering's audience. The teachers of a section are checked against the scheduling faculty.
/// </summary>
public sealed class SRS_ACA_15_SchedulingFacultyTests(PostgresFixture fixture) : IAsyncLifetime
{
    private AcademicTestData _academic = null!;
    private OfferingTestData _offerings = null!;
    private SectionTestData _sections = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _academic = await AcademicTestData.CreateAsync(fixture, nameof(SRS_ACA_15_SchedulingFacultyTests));
        _offerings = new OfferingTestData(_academic);
        _sections = new SectionTestData(_offerings);
        await _offerings.AddFullPeriodAsync();
    }

    public async ValueTask DisposeAsync() => await _academic.DisposeAsync();

    private HttpClient Sf1 => _academic.Sf(_academic.F1);

    [Fact]
    public async Task SRS_ACA_15_the_scheduling_faculty_defaults_to_the_initiating_faculty()
    {
        var offered = await _offerings.OfferLectureAsync("SCH1", 2);
        var (before, tag) = await SectionTestData.ReadAsync(Sf1, offered.Offering);
        before.Single().SchedulingFacultyId.Should().Be(_academic.F1);

        var (after, _) = await SectionTestData.ReplaceAsync(Sf1, offered.Offering, [SectionTestData.Input(before.Single(), null)], tag);

        after.Single().SchedulingFacultyId.Should().Be(_academic.F1);
    }

    [Fact]
    public async Task SRS_ACA_15_a_faculty_present_in_the_audience_may_schedule_the_section()
    {
        var offered = await _offerings.OfferLectureAsync("SCH2", 2);
        await _sections.AddAudienceOfFacultyAsync(offered.Offering, _academic.F2);
        var (before, tag) = await SectionTestData.ReadAsync(Sf1, offered.Offering);

        var (after, _) = await SectionTestData.ReplaceAsync(Sf1, offered.Offering, [SectionTestData.Input(before.Single(), _academic.F2)], tag);

        after.Single().SchedulingFacultyId.Should().Be(_academic.F2);
    }

    [Fact]
    public async Task SRS_ACA_15_a_faculty_absent_from_the_audience_is_422_and_so_is_one_whose_agreement_is_not_accepted()
    {
        var offered = await _offerings.OfferLectureAsync("SCH3", 2);
        var (before, tag) = await SectionTestData.ReadAsync(Sf1, offered.Offering);
        var body = new[] { SectionTestData.Input(before.Single(), _academic.F2) };

        using var absent = await SectionTestData.PutAsync(Sf1, offered.Offering, body, tag);
        absent.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await absent.Content.ReadAsStringAsync(Ct)).Should().Contain("academic.section.scheduling_faculty_invalid").And.Contain("sections[0].schedulingFacultyId");

        await _sections.AddAudienceOfFacultyAsync(offered.Offering, _academic.F2, "proposed");
        using var proposed = await SectionTestData.PutAsync(Sf1, offered.Offering, body, tag);
        proposed.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await proposed.Content.ReadAsStringAsync(Ct)).Should().Contain("academic.section.scheduling_faculty_invalid");

        (await SectionTestData.ReadAsync(Sf1, offered.Offering)).Sections.Single().SchedulingFacultyId.Should().Be(_academic.F1);
    }

    [Fact]
    public async Task SRS_ACA_15_the_teachers_are_checked_against_the_scheduling_faculty_not_the_initiating_one()
    {
        var offered = await _offerings.OfferLectureAsync("SCH4", 2);
        await _sections.AddAudienceOfFacultyAsync(offered.Offering, _academic.F2);
        var (before, tag) = await SectionTestData.ReadAsync(Sf1, offered.Offering);
        var teacherOfOne = await _sections.AddTeacherAsync(_academic.F1);
        var teacherOfTwo = await _sections.AddTeacherAsync(_academic.F2);

        using var wrong = await SectionTestData.PutAsync(
            Sf1,
            offered.Offering,
            [SectionTestData.Input(before.Single(), _academic.F2, SectionTestData.AsMain(teacherOfOne))],
            tag);
        wrong.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await wrong.Content.ReadAsStringAsync(Ct)).Should().Contain("availability.teacher.not_affiliated");

        var (after, _) = await SectionTestData.ReplaceAsync(
            Sf1,
            offered.Offering,
            [SectionTestData.Input(before.Single(), _academic.F2, SectionTestData.AsMain(teacherOfTwo))],
            tag);
        after.Single().SchedulingFacultyId.Should().Be(_academic.F2);
        after.Single().Teachers.Single().TeacherId.Should().Be(teacherOfTwo);
    }
}
