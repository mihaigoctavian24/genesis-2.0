using System.Net;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Academic.Public;
using Genesis.Contracts.Academic;
using Genesis.Database.Tests.Calendar.Infrastructure;
using Genesis.Database.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace Genesis.Database.Tests.Academic;

/// <summary>
/// SRS-ACA-03 through the API: the group tree of a program and academic year, year, series, group, subgroup; a leaf is sized
/// and an inner node counts the sum of its leaves unless it carries an override; a child has the level right below its parent;
/// a node that bookings or sections use cannot be deleted; only the secretariat of the program's faculty writes.
/// </summary>
public sealed class SRS_ACA_03_GroupTreeApiTests(PostgresFixture fixture) : IAsyncLifetime
{
    private AcademicTestData _academic = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _academic = await AcademicTestData.CreateAsync(fixture, nameof(SRS_ACA_03_GroupTreeApiTests));

    public async ValueTask DisposeAsync() => await _academic.DisposeAsync();

    private HttpClient Sf1 => _academic.Sf(_academic.F1);

    private static Task<HttpResponseMessage> Send(HttpClient client, HttpMethod method, string uri, object? body = null, string? ifMatch = null, string? ifNoneMatch = null) =>
        AcademicTestData.SendAsync(client, method, uri, body, ifMatch, ifNoneMatch);

    private async Task<GroupTreeDto> TreeAsync(Guid program)
    {
        using var response = await Send(_academic.Data.AsStudent(), HttpMethod.Get, $"/api/v1/groups?tree=true&program={program}&academicYear={_academic.AcademicYear}");
        return await AcademicTestData.ReadAsync<GroupTreeDto>(response);
    }

    // A year of 60 and a series of 55 over two groups of 28 and 27, the first of which splits into two subgroups of 14 and 14.
    private async Task<(Guid Program, GroupDto Year, GroupDto Series, GroupDto GroupA, GroupDto GroupB, GroupDto SubA1, GroupDto SubA2)> BuildTreeAsync()
    {
        var (program, _) = await _academic.CreateProgramAsync();
        var (year, _) = await _academic.CreateGroupAsync(program.Id, "year", size: 60);
        var (series, _) = await _academic.CreateGroupAsync(program.Id, "series", parent: year.Id, size: 55);
        var (groupA, _) = await _academic.CreateGroupAsync(program.Id, "group", parent: series.Id, size: 28);
        var (groupB, _) = await _academic.CreateGroupAsync(program.Id, "group", parent: series.Id, size: 27);
        var (sub1, _) = await _academic.CreateGroupAsync(program.Id, "subgroup", parent: groupA.Id, size: 14);
        var (sub2, _) = await _academic.CreateGroupAsync(program.Id, "subgroup", parent: groupA.Id, size: 14);
        return (program.Id, year, series, groupA, groupB, sub1, sub2);
    }

    [Fact]
    public async Task SRS_ACA_03_the_tree_has_four_levels_and_an_override_on_an_inner_node_is_kept()
    {
        var (program, year, series, groupA, groupB, sub1, sub2) = await BuildTreeAsync();

        var tree = await TreeAsync(program);

        tree.ProgramId.Should().Be(program);
        var root = tree.Roots.Should().ContainSingle().Which;
        root.Should().Match<GroupTreeNodeDto>(n => n.Id == year.Id && n.Kind == "year" && n.Size == 60 && n.EffectiveSize == 60);
        var seriesNode = root.Children.Should().ContainSingle().Which;
        seriesNode.Should().Match<GroupTreeNodeDto>(n => n.Id == series.Id && n.Kind == "series" && n.EffectiveSize == 55);
        seriesNode.Children.Select(c => c.Id).Should().BeEquivalentTo([groupA.Id, groupB.Id]);
        var split = seriesNode.Children.Single(c => c.Id == groupA.Id);
        split.Children.Select(c => c.Id).Should().BeEquivalentTo([sub1.Id, sub2.Id]);
        split.Children.Should().OnlyContain(c => c.Kind == "subgroup" && c.EffectiveSize == 14 && c.Children.Count == 0);
    }

    [Fact]
    public async Task SRS_ACA_03_clearing_the_stored_size_of_an_inner_node_makes_it_the_sum_of_its_leaves()
    {
        var (program, year, series, groupA, _, _, _) = await BuildTreeAsync();

        // The group of 28 has two subgroups of 14: its stored 28 is an override equal to the sum.
        using var cleared = await Send(Sf1, HttpMethod.Patch, $"/api/v1/groups/{series.Id}", new GroupPatch(ClearSize: true), "*");
        (await AcademicTestData.ReadAsync<GroupDto>(cleared)).Size.Should().BeNull();
        (await Send(Sf1, HttpMethod.Patch, $"/api/v1/groups/{year.Id}", new GroupPatch(ClearSize: true), "*")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Send(Sf1, HttpMethod.Patch, $"/api/v1/groups/{groupA.Id}", new GroupPatch(Size: 30), "*")).StatusCode.Should().Be(HttpStatusCode.OK);
        _academic.AdvanceClock();

        var root = (await TreeAsync(program)).Roots.Single();
        var seriesNode = root.Children.Single();
        seriesNode.EffectiveSize.Should().Be(30 + 27, because: "the series is the sum of its groups, and the group's own stored size overrides its subgroups");
        root.EffectiveSize.Should().Be(57);
        seriesNode.Size.Should().BeNull();
    }

    [Fact]
    public async Task SRS_ACA_03_a_child_must_have_the_level_right_below_its_parent()
    {
        var (program, _) = await _academic.CreateProgramAsync();
        var (year, _) = await _academic.CreateGroupAsync(program.Id, "year");
        var (series, _) = await _academic.CreateGroupAsync(program.Id, "series", parent: year.Id);
        var (group, _) = await _academic.CreateGroupAsync(program.Id, "group", parent: series.Id);

        async Task Refused(GroupCreate body, string field)
        {
            var problem = await CalendarApiCalls.ExpectProblemAsync(
                await Send(Sf1, HttpMethod.Post, "/api/v1/groups", body),
                HttpStatusCode.UnprocessableEntity,
                "academic.group.invalid_level",
                Ct);
            problem.Errors!.Keys.Should().Contain(field);
        }

        await Refused(new GroupCreate("group", _academic.NextUpperCode(), ParentId: year.Id, Size: 10), "kind");
        await Refused(new GroupCreate("subgroup", _academic.NextUpperCode(), ParentId: series.Id, Size: 10), "kind");
        await Refused(new GroupCreate("series", _academic.NextUpperCode(), ParentId: series.Id, Size: 10), "kind");
        await Refused(new GroupCreate("group", _academic.NextUpperCode(), ParentId: group.Id, Size: 10), "kind");
        await Refused(new GroupCreate("subgroup", _academic.NextUpperCode(), ParentId: Guid.Empty, Size: 10), "parentId");
        await Refused(new GroupCreate("year", _academic.NextUpperCode(), ParentId: year.Id, ProgramId: program.Id, AcademicYearId: _academic.AcademicYear, StudyYear: 1, Size: 10), "parentId");

        var unknownParent = await CalendarApiCalls.ExpectProblemAsync(
            await Send(Sf1, HttpMethod.Post, "/api/v1/groups", new GroupCreate("series", _academic.NextUpperCode(), ParentId: Guid.CreateVersion7(), Size: 10)),
            HttpStatusCode.UnprocessableEntity,
            "validation.failed",
            Ct);
        unknownParent.Errors!.Keys.Should().Contain("parentId");
        var mismatch = await CalendarApiCalls.ExpectProblemAsync(
            await Send(Sf1, HttpMethod.Post, "/api/v1/groups", new GroupCreate("series", _academic.NextUpperCode(), ParentId: year.Id, StudyYear: 2, Size: 10)),
            HttpStatusCode.UnprocessableEntity,
            "validation.failed",
            Ct);
        mismatch.Errors!.Keys.Should().Contain("studyYear");
    }

    [Fact]
    public async Task SRS_ACA_03_a_year_node_names_its_program_academic_year_and_study_year()
    {
        var problem = await CalendarApiCalls.ExpectProblemAsync(
            await Send(Sf1, HttpMethod.Post, "/api/v1/groups", new GroupCreate("year", _academic.NextUpperCode(), Size: 10)),
            HttpStatusCode.UnprocessableEntity,
            "validation.failed",
            Ct);
        problem.Errors!.Keys.Should().Contain(["programId", "academicYearId", "studyYear"]);

        var (program, _) = await _academic.CreateProgramAsync();
        var unknownYear = await CalendarApiCalls.ExpectProblemAsync(
            await Send(Sf1, HttpMethod.Post, "/api/v1/groups", new GroupCreate("year", _academic.NextUpperCode(), ProgramId: program.Id, AcademicYearId: Guid.CreateVersion7(), StudyYear: 1, Size: 10)),
            HttpStatusCode.UnprocessableEntity,
            "validation.failed",
            Ct);
        unknownYear.Errors!.Keys.Should().Contain("academicYearId");
    }

    [Fact]
    public async Task SRS_ACA_03_a_leaf_needs_a_size_and_a_size_is_not_negative()
    {
        var (program, _) = await _academic.CreateProgramAsync();
        var create = new GroupCreate("year", _academic.NextUpperCode(), ProgramId: program.Id, AcademicYearId: _academic.AcademicYear, StudyYear: 1);

        var missing = await CalendarApiCalls.ExpectProblemAsync(await Send(Sf1, HttpMethod.Post, "/api/v1/groups", create), HttpStatusCode.UnprocessableEntity, "academic.group.size_required", Ct);
        missing.Errors!.Keys.Should().Contain("size");
        var negative = await CalendarApiCalls.ExpectProblemAsync(await Send(Sf1, HttpMethod.Post, "/api/v1/groups", create with { Size = -1 }), HttpStatusCode.UnprocessableEntity, "validation.failed", Ct);
        negative.Errors!.Keys.Should().Contain("size");
        (await Send(Sf1, HttpMethod.Post, "/api/v1/groups", create with { Size = 0 })).StatusCode.Should().Be(HttpStatusCode.Created);

        var (leaf, _) = await _academic.CreateGroupAsync(program.Id, "year", size: 12);
        await CalendarApiCalls.ExpectProblemAsync(
            await Send(Sf1, HttpMethod.Patch, $"/api/v1/groups/{leaf.Id}", new GroupPatch(ClearSize: true), "*"),
            HttpStatusCode.UnprocessableEntity,
            "academic.group.size_required",
            Ct);
        await CalendarApiCalls.ExpectProblemAsync(
            await Send(Sf1, HttpMethod.Patch, $"/api/v1/groups/{leaf.Id}", new GroupPatch(Size: 5, ClearSize: true), "*"),
            HttpStatusCode.UnprocessableEntity,
            "validation.failed",
            Ct);
    }

    [Fact]
    public async Task SRS_ACA_03_a_code_is_unique_within_the_program_and_year_and_a_node_is_changed_with_its_tag()
    {
        var (program, _) = await _academic.CreateProgramAsync();
        var (year, tag) = await _academic.CreateGroupAsync(program.Id, "year", code: "A1");

        await CalendarApiCalls.ExpectProblemAsync(
            await Send(Sf1, HttpMethod.Post, "/api/v1/groups", new GroupCreate("year", "A1", ProgramId: program.Id, AcademicYearId: _academic.AcademicYear, StudyYear: 2, Size: 5)),
            HttpStatusCode.Conflict,
            "academic.group.duplicate",
            Ct);

        var uri = $"/api/v1/groups/{year.Id}";
        await CalendarApiCalls.ExpectProblemAsync(await Send(Sf1, HttpMethod.Patch, uri, new GroupPatch(Label: "x")), HttpStatusCode.PreconditionRequired, "concurrency.precondition_required", Ct);
        using var changed = await Send(Sf1, HttpMethod.Patch, uri, new GroupPatch(Code: "A2", Label: "Anul I", Size: 31), tag);
        (await AcademicTestData.ReadAsync<GroupDto>(changed)).Should().Match<GroupDto>(g => g.Code == "A2" && g.Label == "Anul I" && g.Size == 31 && g.Kind == "year");
        await CalendarApiCalls.ExpectProblemAsync(await Send(Sf1, HttpMethod.Patch, uri, new GroupPatch(Label: "y"), tag), HttpStatusCode.PreconditionFailed, "concurrency.precondition_failed", Ct);

        var listTag = await _academic.TagOfGroupAsync(program.Id, year.Id);
        (await Send(Sf1, HttpMethod.Patch, uri, new GroupPatch(Label: "z"), listTag)).StatusCode.Should().Be(HttpStatusCode.OK, because: "the tag of the program's list is accepted");
        using var treeResponse = await Send(Sf1, HttpMethod.Get, $"/api/v1/groups?tree=true&program={program.Id}&academicYear={_academic.AcademicYear}");
        (await Send(Sf1, HttpMethod.Patch, uri, new GroupPatch(Label: "t"), AcademicTestData.TagOf(treeResponse))).StatusCode.Should().Be(HttpStatusCode.OK, because: "so is the tag of its tree");
    }

    [Fact]
    public async Task SRS_ACA_03_the_secretariat_of_another_faculty_cannot_write_the_tree_but_reads_it()
    {
        var (program, _) = await _academic.CreateProgramAsync();
        var (year, tag) = await _academic.CreateGroupAsync(program.Id, "year");
        var other = _academic.Sf(_academic.F2);

        await CalendarApiCalls.ExpectProblemAsync(
            await Send(other, HttpMethod.Post, "/api/v1/groups", new GroupCreate("series", "S", ParentId: year.Id, Size: 5)),
            HttpStatusCode.Forbidden,
            "auth.forbidden",
            Ct);
        await CalendarApiCalls.ExpectProblemAsync(
            await Send(other, HttpMethod.Post, "/api/v1/groups", new GroupCreate("year", "Y2", ProgramId: program.Id, AcademicYearId: _academic.AcademicYear, StudyYear: 2, Size: 5)),
            HttpStatusCode.Forbidden,
            "auth.forbidden",
            Ct);
        await CalendarApiCalls.ExpectProblemAsync(await Send(other, HttpMethod.Patch, $"/api/v1/groups/{year.Id}", new GroupPatch(Label: "x"), tag), HttpStatusCode.Forbidden, "auth.forbidden", Ct);
        await CalendarApiCalls.ExpectProblemAsync(await Send(other, HttpMethod.Delete, $"/api/v1/groups/{year.Id}", ifMatch: tag), HttpStatusCode.Forbidden, "auth.forbidden", Ct);
        await CalendarApiCalls.ExpectProblemAsync(await Send(_academic.Data.AsAdmin(), HttpMethod.Delete, $"/api/v1/groups/{year.Id}", ifMatch: tag), HttpStatusCode.Forbidden, "auth.forbidden", Ct);

        (await TreeAsync(program.Id)).Roots.Should().ContainSingle(r => r.Id == year.Id);
    }

    [Fact]
    public async Task SRS_ACA_03_a_node_with_children_is_409_has_children_and_a_leaf_is_deleted_with_its_tag()
    {
        var (program, _) = await _academic.CreateProgramAsync();
        var (year, _) = await _academic.CreateGroupAsync(program.Id, "year");
        var (series, seriesTag) = await _academic.CreateGroupAsync(program.Id, "series", parent: year.Id);

        await CalendarApiCalls.ExpectProblemAsync(await Send(Sf1, HttpMethod.Delete, $"/api/v1/groups/{year.Id}", ifMatch: "*"), HttpStatusCode.Conflict, "academic.group.has_children", Ct);
        await CalendarApiCalls.ExpectProblemAsync(await Send(Sf1, HttpMethod.Delete, $"/api/v1/groups/{series.Id}"), HttpStatusCode.PreconditionRequired, "concurrency.precondition_required", Ct);

        (await Send(Sf1, HttpMethod.Delete, $"/api/v1/groups/{series.Id}", ifMatch: seriesTag)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        await CalendarApiCalls.ExpectProblemAsync(await Send(Sf1, HttpMethod.Delete, $"/api/v1/groups/{series.Id}", ifMatch: "*"), HttpStatusCode.NotFound, "resource.not_found", Ct);
        (await Send(Sf1, HttpMethod.Delete, $"/api/v1/groups/{year.Id}", ifMatch: "*")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        _academic.AdvanceClock();
        (await TreeAsync(program.Id)).Roots.Should().BeEmpty();
    }

    [Fact]
    public async Task SRS_ACA_03_a_node_that_a_section_a_commitment_or_a_student_uses_is_409_has_commitments_and_stays()
    {
        var (program, _) = await _academic.CreateProgramAsync();
        var (year, _) = await _academic.CreateGroupAsync(program.Id, "year");
        var (inSection, _) = await _academic.CreateGroupAsync(program.Id, "series", parent: year.Id);
        var (booked, _) = await _academic.CreateGroupAsync(program.Id, "series", code: _academic.NextUpperCode(), parent: year.Id);

        await using (var s = await Session.BeginAsync(_academic.Data.Database, DatabaseRoles.Migrator))
        {
            await s.ExecAsync("INSERT INTO section_group (section_id, student_group_id) VALUES ($1, $2)", _academic.Scenario.Section, inSection.Id);
            await s.LockAsync(_academic.Scenario.OpenSemester);
            await _academic.Scenario.InsertCommitmentAsync(s, "group", booked.Id, SqlHelpers.At(20, 8, 0), SqlHelpers.At(20, 9, 20));
            await s.CommitAsync();
        }

        foreach (var node in new[] { inSection, booked })
        {
            await CalendarApiCalls.ExpectProblemAsync(
                await Send(Sf1, HttpMethod.Delete, $"/api/v1/groups/{node.Id}", ifMatch: "*"),
                HttpStatusCode.Conflict,
                "academic.group.has_commitments",
                Ct);
        }

        await CalendarApiCalls.ExpectProblemAsync(
            await Send(Sf1, HttpMethod.Post, "/api/v1/groups", new GroupCreate("group", _academic.NextUpperCode(), ParentId: booked.Id, Size: 5)),
            HttpStatusCode.Conflict,
            "academic.group.has_commitments",
            Ct);

        var kept = (await TreeAsync(program.Id)).Roots.Single().Children.Select(c => c.Id);
        kept.Should().BeEquivalentTo([inSection.Id, booked.Id]);
    }

    [Fact]
    public async Task SRS_ACA_03_the_flat_list_filters_by_program_and_year_and_leaves_only_and_is_conditional_until_a_write()
    {
        var (program, year, series, groupA, groupB, sub1, sub2) = await BuildTreeAsync();
        var reader = _academic.Data.AsUserWithoutRoles();

        var all = (await reader.GetFromJsonAsync<GroupDto[]>($"/api/v1/groups?program={program}&academicYear={_academic.AcademicYear}", Ct))!;
        all.Select(g => g.Id).Should().BeEquivalentTo([year.Id, series.Id, groupA.Id, groupB.Id, sub1.Id, sub2.Id]);
        (await reader.GetFromJsonAsync<GroupDto[]>($"/api/v1/groups?program={program}&leavesOnly=true", Ct))!.Select(g => g.Id).Should().BeEquivalentTo([groupB.Id, sub1.Id, sub2.Id]);
        (await reader.GetFromJsonAsync<GroupDto[]>($"/api/v1/groups?program={Guid.CreateVersion7()}", Ct))!.Should().BeEmpty();
        (await reader.GetFromJsonAsync<GroupDto[]>("/api/v1/groups", Ct))!.Select(g => g.Id).Should().Contain([year.Id, sub2.Id]);

        var uri = $"/api/v1/groups?tree=true&program={program}&academicYear={_academic.AcademicYear}";
        using var first = await Send(reader, HttpMethod.Get, uri);
        var tag = AcademicTestData.TagOf(first);
        (await Send(reader, HttpMethod.Get, uri, ifNoneMatch: tag)).StatusCode.Should().Be(HttpStatusCode.NotModified);

        (await Send(Sf1, HttpMethod.Patch, $"/api/v1/groups/{groupB.Id}", new GroupPatch(Size: 40), "*")).StatusCode.Should().Be(HttpStatusCode.OK);
        _academic.AdvanceClock();
        using var after = await Send(reader, HttpMethod.Get, uri, ifNoneMatch: tag);
        after.StatusCode.Should().Be(HttpStatusCode.OK);
        AcademicTestData.TagOf(after).Should().NotBe(tag);
        (await after.Content.ReadFromJsonAsync<GroupTreeDto>(Ct))!.Roots.Single().Children.Single().Children.Single(c => c.Id == groupB.Id).EffectiveSize.Should().Be(40);
    }

    [Fact]
    public async Task SRS_ACA_03_a_tree_needs_its_program_and_year_and_an_unknown_program_is_404()
    {
        await CalendarApiCalls.ExpectProblemAsync(await Send(_academic.Data.AsStudent(), HttpMethod.Get, "/api/v1/groups?tree=true"), HttpStatusCode.BadRequest, "request.malformed", Ct);
        await CalendarApiCalls.ExpectProblemAsync(
            await Send(_academic.Data.AsStudent(), HttpMethod.Get, $"/api/v1/groups?tree=true&program={_academic.Scenario.Program1}&academicYear={_academic.AcademicYear}&leavesOnly=true"),
            HttpStatusCode.BadRequest,
            "request.malformed",
            Ct);
        await CalendarApiCalls.ExpectProblemAsync(
            await Send(_academic.Data.AsStudent(), HttpMethod.Get, $"/api/v1/groups?tree=true&program={Guid.CreateVersion7()}&academicYear={_academic.AcademicYear}"),
            HttpStatusCode.NotFound,
            "resource.not_found",
            Ct);
    }

    [Fact]
    public async Task SRS_ACA_03_the_hierarchy_port_answers_in_the_callers_scope_with_the_leaves_the_tree_and_the_faculty()
    {
        var (program, year, series, groupA, groupB, sub1, sub2) = await BuildTreeAsync();

        using var services = _academic.Data.Factory.Services.CreateScope();
        var hierarchy = services.ServiceProvider.GetRequiredService<IGroupHierarchy>();
        var unitOfWork = services.ServiceProvider.GetRequiredService<IUnitOfWork>();
        await using var scope = await unitOfWork.BeginAsync(new RlsContext(_academic.Data.Actor, [], ["general_secretariat"], "api"), Ct);

        (await hierarchy.LeavesUnderAsync(scope, year.Id, Ct)).Should().BeEquivalentTo([groupB.Id, sub1.Id, sub2.Id]);
        (await hierarchy.LeavesUnderAsync(scope, groupA.Id, Ct)).Should().BeEquivalentTo([sub1.Id, sub2.Id]);
        (await hierarchy.LeavesUnderAsync(scope, sub1.Id, Ct)).Should().Equal(sub1.Id);
        (await hierarchy.LeavesUnderAsync(scope, Guid.CreateVersion7(), Ct)).Should().BeEmpty();
        (await hierarchy.ProgramFacultyOfGroupAsync(scope, series.Id, Ct)).Should().Be(_academic.F1);
        (await hierarchy.ProgramFacultyOfGroupAsync(scope, Guid.CreateVersion7(), Ct)).Should().BeNull();
        (await hierarchy.FindAsync(scope, program, _academic.AcademicYear, groupB.Code, Ct))!.Group.Id.Should().Be(groupB.Id);
        (await hierarchy.FindAsync(scope, program, _academic.AcademicYear, "missing", Ct)).Should().BeNull();
        (await hierarchy.GetTreeAsync(scope, program, _academic.AcademicYear, Ct)).Roots.Single().Children.Single().EffectiveSize.Should().Be(55);
    }

    [Fact]
    public async Task SRS_ACA_03_a_leaf_that_gets_children_keeps_its_size_as_an_override_with_a_warning_until_the_children_add_up_to_it()
    {
        var (program, _) = await _academic.CreateProgramAsync();
        var (year, _) = await _academic.CreateGroupAsync(program.Id, "year", size: 28);

        // 15 of 28: the stored 28 now overrides the children, and the answer says so.
        var (first, _) = await _academic.CreateGroupAsync(program.Id, "series", parent: year.Id, size: 15);
        var warning = first.Warnings.Should().ContainSingle().Subject;
        warning.Code.Should().Be("academic.group.size_override_kept");
        warning.Data.GetProperty("groupId").GetGuid().Should().Be(year.Id);
        (warning.Data.GetProperty("size").GetInt32(), warning.Data.GetProperty("childrenSum").GetInt32()).Should().Be((28, 15));
        _academic.AdvanceClock();
        (await TreeAsync(program.Id)).Roots.Single().Should().Match<GroupTreeNodeDto>(r => r.Size == 28 && r.EffectiveSize == 28);

        // 15 + 13 = 28: the override says nothing the children do not, so it is cleared and the size follows them.
        var (second, _) = await _academic.CreateGroupAsync(program.Id, "series", parent: year.Id, size: 13);
        second.Warnings.Should().BeEmpty();
        _academic.AdvanceClock();
        (await TreeAsync(program.Id)).Roots.Single().Should().Match<GroupTreeNodeDto>(r => r.Size == null && r.EffectiveSize == 28);
    }
}
