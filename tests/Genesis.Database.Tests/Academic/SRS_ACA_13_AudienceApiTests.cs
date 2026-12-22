using System.Net;
using Genesis.Contracts.Academic;
using Genesis.Database.Tests.Infrastructure;

namespace Genesis.Database.Tests.Academic;

/// <summary>
/// SRS-ACA-13, SRS-ACA-14 and SRS-ACA-17 (D-23…D-26, D-45): the audience of an offering is read and replaced with the entity tag of
/// the collection, a group of the same faculty is accepted at once, a group of another faculty is proposed to it, the list of
/// couplings shows each faculty what it proposed and was proposed, and a section no room can hold is warned about on its groups.
/// </summary>
public sealed class SRS_ACA_13_AudienceApiTests(PostgresFixture fixture) : IAsyncLifetime
{
    private AcademicTestData _academic = null!;
    private OfferingTestData _offerings = null!;
    private CouplingTestData _couplings = null!;
    private SectionTestData _sections = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _academic = await AcademicTestData.CreateAsync(fixture, nameof(SRS_ACA_13_AudienceApiTests));
        _offerings = new OfferingTestData(_academic);
        _couplings = new CouplingTestData(_offerings);
        _sections = new SectionTestData(_offerings);
        await _offerings.AddFullPeriodAsync();
    }

    public async ValueTask DisposeAsync() => await _academic.DisposeAsync();

    private HttpClient FacultyA => _academic.Sf(_academic.F1);

    private HttpClient FacultyB => _academic.Sf(_academic.F2);

    [Fact]
    public async Task SRS_ACA_13_get_lists_the_groups_of_the_generation_as_accepted_primary_groups()
    {
        var offered = await _offerings.OfferLectureAsync("AUD1", 2);

        var (audience, tag) = await CouplingTestData.ReadAsync(FacultyA, offered.Offering);

        audience.Should().NotBeEmpty();
        audience.Should().OnlyContain(a => a.Status == "accepted" && a.JointType == "none" && a.FacultyId == _academic.F1 && a.Warnings.Count == 0);
        audience.Should().Contain(a => a.IsPrimary);
        tag.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task SRS_ACA_13_a_group_of_another_program_of_the_same_faculty_is_accepted_at_once()
    {
        var offered = await _offerings.OfferLectureAsync("AUD2", 2);
        var own = await _couplings.NewGroupOfAsync(_academic.F1);

        var (audience, _) = await CouplingTestData.AddAsync(FacultyA, offered.Offering, own.Id);

        var row = audience.Single(a => a.GroupId == own.Id);
        (row.Status, row.JointType, row.IsPrimary, row.RequestedBy).Should().Be(("accepted", "intra_faculty", false, null));
        (await CouplingTestData.ListedAsync(FacultyA)).Couplings.Should().BeEmpty("a group of the same faculty needs no agreement");
    }

    [Fact]
    public async Task SRS_ACA_13_a_group_of_another_faculty_is_proposed_and_the_secretariats_see_it_in_the_couplings_list()
    {
        var offered = await _offerings.OfferLectureAsync("AUD3", 2);
        var groupOfB = await _couplings.NewGroupOfAsync(_academic.F2);
        var third = (await _academic.CreateFacultyAsync()).Faculty.Id;
        await CouplingTestData.AddAsync(FacultyA, offered.Offering, groupOfB.Id);

        var (outgoing, _) = await CouplingTestData.ListedAsync(FacultyA, "?direction=outgoing");
        var (incoming, _) = await CouplingTestData.ListedAsync(FacultyB, "?direction=incoming");
        var coupling = outgoing.Should().ContainSingle().Subject;
        incoming.Should().BeEquivalentTo(outgoing);
        (coupling.OfferingId, coupling.GroupId, coupling.Status, coupling.InitiatingFacultyId, coupling.ReceivingFacultyId)
            .Should().Be((offered.Offering, groupOfB.Id, "proposed", _academic.F1, _academic.F2));
        coupling.CourseCode.Should().Be("AUD3");

        (await CouplingTestData.ListedAsync(FacultyA, "?direction=incoming")).Couplings.Should().BeEmpty();
        (await CouplingTestData.ListedAsync(FacultyB, "?direction=outgoing")).Couplings.Should().BeEmpty();
        (await CouplingTestData.ListedAsync(_academic.Sf(third))).Couplings.Should().BeEmpty("a third faculty sees neither the proposal nor its comments");
        (await CouplingTestData.ListedAsync(_academic.Data.AsSg())).Couplings.Should().ContainSingle(c => c.GroupId == groupOfB.Id);
        (await CouplingTestData.ListedAsync(FacultyB, "?status=proposed")).Couplings.Should().ContainSingle();
        (await CouplingTestData.ListedAsync(FacultyB, "?status=accepted")).Couplings.Should().BeEmpty();
        (await CouplingTestData.ListedAsync(FacultyB, $"?semester={_offerings.Semester}")).Couplings.Should().ContainSingle();
        (await CouplingTestData.ListedAsync(FacultyB, $"?semester={Guid.CreateVersion7()}")).Couplings.Should().BeEmpty();
    }

    [Fact]
    public async Task SRS_ACA_13_the_couplings_list_refuses_a_status_or_direction_it_does_not_know()
    {
        using var status = await CouplingTestData.ListAsync(FacultyA, "?status=pending");
        using var direction = await CouplingTestData.ListAsync(FacultyA, "?direction=sideways");

        status.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        direction.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task SRS_ACA_13_audience_answers_304_to_a_matching_tag_and_200_with_a_new_tag_after_a_decision()
    {
        var offered = await _offerings.OfferLectureAsync("AUD4", 2);
        var groupOfB = await _couplings.NewGroupOfAsync(_academic.F2);
        var (_, tag) = await CouplingTestData.AddAsync(FacultyA, offered.Offering, groupOfB.Id);

        using (var unchanged = await CouplingTestData.GetAsync(FacultyA, offered.Offering, tag))
        {
            unchanged.StatusCode.Should().Be(HttpStatusCode.NotModified);
            (await unchanged.Content.ReadAsStringAsync(Ct)).Should().BeEmpty();
        }

        using (var accepted = await CouplingTestData.DecideAsync(FacultyB, offered.Offering, groupOfB.Id, "accept"))
        {
            accepted.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        using var changed = await CouplingTestData.GetAsync(FacultyA, offered.Offering, tag);
        changed.StatusCode.Should().Be(HttpStatusCode.OK);
        AcademicTestData.TagOf(changed).Should().NotBe(tag);
        (await AcademicTestData.ReadAsync<AudienceDto[]>(changed)).Single(a => a.GroupId == groupOfB.Id).Status.Should().Be("accepted");
    }

    [Fact]
    public async Task SRS_ACA_13_couplings_answer_304_to_a_matching_tag_and_200_with_a_new_tag_after_a_decision()
    {
        var offered = await _offerings.OfferLectureAsync("AUD5", 2);
        var groupOfB = await _couplings.NewGroupOfAsync(_academic.F2);
        await CouplingTestData.AddAsync(FacultyA, offered.Offering, groupOfB.Id);
        var (_, tag) = await CouplingTestData.ListedAsync(FacultyB, "?direction=incoming");

        using (var unchanged = await CouplingTestData.ListAsync(FacultyB, "?direction=incoming", tag))
        {
            unchanged.StatusCode.Should().Be(HttpStatusCode.NotModified);
        }

        // The same tag is not shared with another faculty or another query.
        (await CouplingTestData.ListedAsync(FacultyA, "?direction=incoming")).ETag.Should().NotBe(tag);
        (await CouplingTestData.ListedAsync(FacultyB, "?direction=outgoing")).ETag.Should().NotBe(tag);

        using (var rejected = await CouplingTestData.DecideAsync(FacultyB, offered.Offering, groupOfB.Id, "reject", new CouplingDecision("Full.")))
        {
            rejected.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        using var changed = await CouplingTestData.ListAsync(FacultyB, "?direction=incoming", tag);
        changed.StatusCode.Should().Be(HttpStatusCode.OK);
        AcademicTestData.TagOf(changed).Should().NotBe(tag);
        (await AcademicTestData.ReadAsync<CouplingDto[]>(changed)).Single().Comment.Should().Be("Full.");
    }

    [Fact]
    public async Task SRS_ACA_14_a_comment_keeps_the_group_proposed_and_is_read_by_the_initiating_faculty()
    {
        var offered = await _offerings.OfferLectureAsync("AUD6", 2);
        var groupOfB = await _couplings.NewGroupOfAsync(_academic.F2);
        await CouplingTestData.AddAsync(FacultyA, offered.Offering, groupOfB.Id);

        using (var blank = await CouplingTestData.DecideAsync(FacultyB, offered.Offering, groupOfB.Id, "comment", new CouplingComment(" ")))
        {
            blank.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        }

        using (var tooLong = await CouplingTestData.DecideAsync(FacultyB, offered.Offering, groupOfB.Id, "comment", new CouplingComment(new string('x', 1001))))
        {
            tooLong.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        }

        using (var commented = await CouplingTestData.DecideAsync(FacultyB, offered.Offering, groupOfB.Id, "comment", new CouplingComment("Move it to the afternoon.")))
        {
            var row = await AcademicTestData.ReadAsync<AudienceDto>(commented);
            (row.Status, row.Comment, row.DecidedAt).Should().Be(("proposed", "Move it to the afternoon.", null));
        }

        (await CouplingTestData.ReadAsync(FacultyA, offered.Offering)).Audience.Single(a => a.GroupId == groupOfB.Id).Comment.Should().Be("Move it to the afternoon.");

        // The proposal is still open: the receiving faculty can decide afterwards.
        using var accepted = await CouplingTestData.DecideAsync(FacultyB, offered.Offering, groupOfB.Id, "accept");
        (await AcademicTestData.ReadAsync<AudienceDto>(accepted)).Status.Should().Be("accepted");
    }

    [Fact]
    public async Task SRS_ACA_14_a_decision_on_a_group_or_offering_that_does_not_exist_is_404()
    {
        var offered = await _offerings.OfferLectureAsync("AUD7", 2);

        using var noGroup = await CouplingTestData.DecideAsync(FacultyB, offered.Offering, Guid.CreateVersion7(), "accept");
        using var noOffering = await CouplingTestData.DecideAsync(FacultyB, Guid.CreateVersion7(), Guid.CreateVersion7(), "accept");

        noGroup.StatusCode.Should().Be(HttpStatusCode.NotFound);
        noOffering.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task SRS_ACA_13_replacing_the_audience_needs_the_tag_and_the_initiating_faculty()
    {
        var offered = await _offerings.OfferLectureAsync("AUD8", 2);
        var groupOfB = await _couplings.NewGroupOfAsync(_academic.F2);
        var (current, tag) = await CouplingTestData.ReadAsync(FacultyA, offered.Offering);
        var groups = current.Select(a => a.GroupId).Append(groupOfB.Id).ToList();

        using (var missing = await CouplingTestData.PutAsync(FacultyA, offered.Offering, groups, null))
        {
            missing.StatusCode.Should().Be(HttpStatusCode.PreconditionRequired);
        }

        using (var stale = await CouplingTestData.PutAsync(FacultyA, offered.Offering, groups, "\"stale\""))
        {
            stale.StatusCode.Should().Be(HttpStatusCode.PreconditionFailed);
        }

        // The receiving faculty does not write the audience, and nothing changed.
        using (var other = await CouplingTestData.PutAsync(FacultyB, offered.Offering, groups, tag))
        {
            other.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }

        (await CouplingTestData.ReadAsync(FacultyA, offered.Offering)).ETag.Should().Be(tag);
    }

    [Fact]
    public async Task SRS_ACA_13_a_replacement_that_is_not_valid_is_422_and_changes_nothing()
    {
        var offered = await _offerings.OfferLectureAsync("AUD9", 2);
        var (current, tag) = await CouplingTestData.ReadAsync(FacultyA, offered.Offering);
        var existing = current.Select(a => a.GroupId).ToList();

        // A group that does not exist, a group named twice, no group at all, and a primary group left out.
        foreach (var groups in new[]
        {
            existing.Append(Guid.CreateVersion7()).ToList(),
            existing.Append(existing[0]).ToList(),
            [],
            existing.Skip(1).ToList(),
        })
        {
            using var response = await CouplingTestData.PutAsync(FacultyA, offered.Offering, groups, tag);
            response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity, because: string.Join(',', groups));
        }

        (await CouplingTestData.ReadAsync(FacultyA, offered.Offering)).ETag.Should().Be(tag);
    }

    [Fact]
    public async Task SRS_ACA_13_a_group_of_another_academic_year_is_refused()
    {
        var offered = await _offerings.OfferLectureAsync("AUD10", 2);
        var (current, tag) = await CouplingTestData.ReadAsync(FacultyA, offered.Offering);
        var oldGroup = Guid.CreateVersion7();
        var program = (await _academic.CreateProgramAsync(_academic.F2)).Program;
        await using (var s = await Session.BeginAsync(_academic.Data.Database, DatabaseRoles.Migrator))
        {
            var year = Guid.CreateVersion7();
            await s.ExecAsync("INSERT INTO academic_year (id, label, start_date, end_date) VALUES ($1, '2998-2999', DATE '2998-10-01', DATE '2999-09-30')", year);
            await s.ExecAsync(
                "INSERT INTO student_group (id, program_id, academic_year_id, parent_id, kind, study_year, code, label, size) VALUES ($1, $2, $3, NULL, 'year', 1, 'OLD', 'OLD', 10)",
                oldGroup,
                program.Id,
                year);
            await s.CommitAsync();
        }

        using var response = await CouplingTestData.PutAsync(FacultyA, offered.Offering, current.Select(a => a.GroupId).Append(oldGroup), tag);

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await response.Content.ReadAsStringAsync(Ct)).Should().Contain("academic year");
    }

    [Fact]
    public async Task SRS_ACA_13_the_initiating_faculty_removes_a_decided_group_unless_a_section_depends_on_its_faculty()
    {
        var offered = await _offerings.OfferLectureAsync("AUD11", 2);
        var groupOfB = await _couplings.NewGroupOfAsync(_academic.F2);
        await CouplingTestData.AddAsync(FacultyA, offered.Offering, groupOfB.Id);
        using (var accepted = await CouplingTestData.DecideAsync(FacultyB, offered.Offering, groupOfB.Id, "accept"))
        {
            accepted.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        // B's faculty now schedules the section.
        var (sections, sectionsTag) = await SectionTestData.ReadAsync(FacultyA, offered.Offering);
        await SectionTestData.ReplaceAsync(FacultyA, offered.Offering, [SectionTestData.Input(sections.Single(), _academic.F2)], sectionsTag);

        var (current, tag) = await CouplingTestData.ReadAsync(FacultyA, offered.Offering);
        var withoutB = current.Where(a => a.GroupId != groupOfB.Id).Select(a => a.GroupId).ToList();
        using (var refused = await CouplingTestData.PutAsync(FacultyA, offered.Offering, withoutB, tag))
        {
            refused.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
            (await refused.Content.ReadAsStringAsync(Ct)).Should().Contain("academic.section.scheduling_faculty_invalid");
        }

        // With the section back on the initiating faculty, the group can leave.
        var (back, backTag) = await SectionTestData.ReadAsync(FacultyA, offered.Offering);
        await SectionTestData.ReplaceAsync(FacultyA, offered.Offering, [SectionTestData.Input(back.Single(), _academic.F1)], backTag);
        using var removed = await CouplingTestData.PutAsync(FacultyA, offered.Offering, withoutB, (await CouplingTestData.ReadAsync(FacultyA, offered.Offering)).ETag);
        removed.StatusCode.Should().Be(HttpStatusCode.OK);
        (await AcademicTestData.ReadAsync<AudienceDto[]>(removed)).Should().NotContain(a => a.GroupId == groupOfB.Id);
    }

    [Fact]
    public async Task SRS_ACA_17_a_section_no_room_can_hold_is_warned_about_on_its_groups_of_the_audience()
    {
        var offered = await _offerings.OfferLectureAsync("AUD12", 2);
        var (sections, tag) = await SectionTestData.ReadAsync(FacultyA, offered.Offering);
        var (audienceBefore, _) = await CouplingTestData.ReadAsync(FacultyA, offered.Offering);
        audienceBefore.Should().OnlyContain(a => a.Warnings.Count == 0);

        // The scenario's largest lecture room holds 100.
        await SectionTestData.ReplaceAsync(FacultyA, offered.Offering, [SectionTestData.Input(sections.Single()) with { ExpectedSize = 212 }], tag);

        var (audience, _) = await CouplingTestData.ReadAsync(FacultyA, offered.Offering);

        // The lecture is one section on the series below the year the audience names, so the year carries its warning.
        audience.Should().NotBeEmpty();
        audience.Should().OnlyContain(a => a.Warnings.Count == 1);
        var warning = audience[0].Warnings.Single();
        warning.Code.Should().Be("academic.section.capacity_exceeded");
        warning.Data.GetProperty("expectedSize").GetInt32().Should().Be(212);
        warning.Data.GetProperty("largestRoom").GetInt32().Should().Be(100);
        warning.Data.GetProperty("suggestions").EnumerateArray().Select(e => e.GetString()).Should().Equal("split_section", "virtual_room");
    }

    [Fact]
    public async Task SRS_ACA_13_a_group_in_a_section_cannot_leave_the_audience_until_it_leaves_the_section()
    {
        var offered = await _offerings.OfferLectureAsync("AUD13", 2);
        var groupOfB = await _sections.AddAudienceOfFacultyAsync(offered.Offering, _academic.F2);
        var (sections, sectionsTag) = await SectionTestData.ReadAsync(FacultyA, offered.Offering);
        var section = sections.Single();
        var (inSection, _) = await SectionTestData.ReplaceAsync(
            FacultyA, offered.Offering, [SectionTestData.Input(section) with { GroupIds = [.. section.GroupIds, groupOfB] }], sectionsTag);

        var (current, tag) = await CouplingTestData.ReadAsync(FacultyA, offered.Offering);
        var withoutB = current.Where(a => a.GroupId != groupOfB).Select(a => a.GroupId).ToList();
        var problem = await Genesis.Database.Tests.Calendar.Infrastructure.CalendarApiCalls.ExpectProblemAsync(
            await CouplingTestData.PutAsync(FacultyA, offered.Offering, withoutB, tag), HttpStatusCode.Conflict, "academic.audience.group_in_section", Ct);
        problem.Errors!["audience"].Should().ContainSingle().Which.Should().Contain(section.Label);
        (await CouplingTestData.ReadAsync(FacultyA, offered.Offering)).ETag.Should().Be(tag);

        var (_, outTag) = await SectionTestData.ReadAsync(FacultyA, offered.Offering);
        await SectionTestData.ReplaceAsync(FacultyA, offered.Offering, [SectionTestData.Input(inSection.Single()) with { GroupIds = section.GroupIds }], outTag);
        using var removed = await CouplingTestData.PutAsync(FacultyA, offered.Offering, withoutB, (await CouplingTestData.ReadAsync(FacultyA, offered.Offering)).ETag);
        removed.StatusCode.Should().Be(HttpStatusCode.OK, because: await removed.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task SRS_ACA_17_adding_a_group_warns_at_once_when_the_section_it_joins_no_longer_fits_a_room()
    {
        var offered = await _offerings.OfferLectureAsync("AUD14", 2);
        var program = (await _academic.CreateProgramAsync(_academic.F2)).Program;
        var big = (await _academic.CreateGroupAsync(program.Id, "year", size: 60)).Group;

        // The lecture is one section of 54; with the 60 students of the new group it would seat 114, and the largest lecture room holds 100.
        var (audience, _) = await CouplingTestData.AddAsync(FacultyA, offered.Offering, big.Id);

        var warning = audience.Single(a => a.GroupId == big.Id).Warnings.Should().ContainSingle().Subject;
        warning.Code.Should().Be("academic.section.capacity_exceeded");
        warning.Data.GetProperty("expectedSize").GetInt32().Should().Be(114);
        warning.Data.GetProperty("largestRoom").GetInt32().Should().Be(100);
        audience.Where(a => a.IsPrimary).Should().OnlyContain(a => a.Warnings.Count == 1, "the groups already in the section share it");
    }

    [Fact]
    public async Task SRS_ACA_13_two_replacements_of_the_audience_with_the_same_tag_do_not_both_write()
    {
        var offered = await _offerings.OfferLectureAsync("AUD15", 2);
        var first = await _couplings.NewGroupOfAsync(_academic.F1);
        var second = await _couplings.NewGroupOfAsync(_academic.F1);
        var (current, tag) = await CouplingTestData.ReadAsync(FacultyA, offered.Offering);
        var groups = current.Select(a => a.GroupId).ToList();

        var responses = await Task.WhenAll(
            CouplingTestData.PutAsync(FacultyA, offered.Offering, groups.Append(first.Id), tag),
            CouplingTestData.PutAsync(FacultyA, offered.Offering, groups.Append(second.Id), tag));

        responses.Select(r => r.StatusCode).Should().BeEquivalentTo([HttpStatusCode.OK, HttpStatusCode.PreconditionFailed]);
        (await CouplingTestData.ReadAsync(FacultyA, offered.Offering)).Audience.Should().HaveCount(groups.Count + 1);
        foreach (var response in responses)
        {
            response.Dispose();
        }
    }
}
