using System.Net;
using System.Text.Json;
using Genesis.Contracts;
using Genesis.Contracts.Availability;
using Genesis.Database.Tests.Academic;
using Genesis.Database.Tests.Calendar.Infrastructure;
using Genesis.Database.Tests.Infrastructure;

namespace Genesis.Database.Tests.Availability;

/// <summary>
/// SRS-ACA-12 through the API: a teacher is one record for the university, unique by e-mail address; a faculty secretariat adds
/// teachers and its own affiliation, the general secretariat sets any, and a teacher changes only their own title and
/// preferences. The address is shown only to those who manage the teacher.
/// </summary>
public sealed class SRS_ACA_12_TeacherApiTests(PostgresFixture fixture) : IAsyncLifetime
{
    private AvailabilityTestData _data = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _data = await AvailabilityTestData.CreateAsync(fixture, nameof(SRS_ACA_12_TeacherApiTests));

    public async ValueTask DisposeAsync() => await _data.DisposeAsync();

    private static Task<HttpResponseMessage> Send(HttpClient client, HttpMethod method, string uri, object? body = null, string? ifMatch = null, string? ifNoneMatch = null) =>
        AcademicTestData.SendAsync(client, method, uri, body, ifMatch, ifNoneMatch);

    [Fact]
    public async Task SRS_ACA_12_a_faculty_secretariat_adds_a_teacher_with_its_own_faculty_as_the_primary_and_only_affiliation()
    {
        var email = _data.NextEmail();

        using var response = await Send(_data.Sf(_data.F1), HttpMethod.Post, "/api/v1/teachers", new TeacherCreate(email, "Ion Popescu", "tenured", "Conf. dr."));

        response.StatusCode.Should().Be(HttpStatusCode.Created, because: await response.Content.ReadAsStringAsync(Ct));
        response.Headers.ETag.Should().NotBeNull();
        response.Headers.Location!.ToString().Should().StartWith("/api/v1/teachers/");
        var teacher = (await response.Content.ReadFromJsonAsync<TeacherDto>(Ct))!;
        teacher.Should().Match<TeacherDto>(t => t.Email == email && t.PrimaryFacultyId == _data.F1 && t.IsActive && !t.HasAccount && t.Employment == "tenured");
        teacher.Affiliations.Should().Equal(new TeacherAffiliationDto(_data.F1, "tenured"));
    }

    [Fact]
    public async Task SRS_ACA_12_the_same_address_in_any_case_from_another_faculty_is_the_same_teacher_with_one_more_affiliation()
    {
        var (first, _) = await _data.CreateTeacherAsync(_data.F1);

        using var response = await Send(
            _data.Sf(_data.F2),
            HttpMethod.Post,
            "/api/v1/teachers",
            new TeacherCreate(" " + first.Email!.ToUpperInvariant() + " ", "Alt nume", "associate"));

        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync(Ct));
        var teacher = (await response.Content.ReadFromJsonAsync<TeacherDto>(Ct))!;
        teacher.Id.Should().Be(first.Id);
        teacher.FullName.Should().Be(first.FullName, because: "an existing teacher is not overwritten by a later create");
        teacher.Affiliations.Select(a => a.FacultyId).Should().BeEquivalentTo([_data.F1, _data.F2]);
        (await _data.CountTeachersAsync(first.Email)).Should().Be(1);

        using var again = await Send(_data.Sf(_data.F2), HttpMethod.Post, "/api/v1/teachers", new TeacherCreate(first.Email, "Alt nume", "associate"));
        again.StatusCode.Should().Be(HttpStatusCode.OK);
        (await again.Content.ReadFromJsonAsync<TeacherDto>(Ct))!.Affiliations.Should().HaveCount(2);
    }

    [Fact]
    public async Task SRS_ACA_12_the_general_secretariat_names_the_primary_faculty_of_a_new_teacher_and_leaves_an_existing_one_alone()
    {
        var email = _data.NextEmail();
        await CalendarApiCalls.ExpectProblemAsync(
            await Send(_data.Sg(), HttpMethod.Post, "/api/v1/teachers", new TeacherCreate(email, "Maria Ionescu", "associate")),
            HttpStatusCode.UnprocessableEntity,
            "validation.failed",
            Ct);

        using var created = await Send(_data.Sg(), HttpMethod.Post, "/api/v1/teachers", new TeacherCreate(email, "Maria Ionescu", "associate", FacultyId: _data.F2, AffiliationRole: "associate"));
        created.StatusCode.Should().Be(HttpStatusCode.Created, because: await created.Content.ReadAsStringAsync(Ct));
        (await created.Content.ReadFromJsonAsync<TeacherDto>(Ct))!.PrimaryFacultyId.Should().Be(_data.F2);

        using var existing = await Send(_data.Sg(), HttpMethod.Post, "/api/v1/teachers", new TeacherCreate(email, "Maria Ionescu", "associate", FacultyId: _data.F1));
        existing.StatusCode.Should().Be(HttpStatusCode.OK);
        (await existing.Content.ReadFromJsonAsync<TeacherDto>(Ct))!.Affiliations.Select(a => a.FacultyId).Should().Equal(_data.F2);
    }

    [Fact]
    public async Task SRS_ACA_12_concurrent_creates_of_one_address_resolve_to_one_teacher()
    {
        var email = _data.NextEmail();
        var calls = Enumerable.Range(0, 8).Select(async i =>
        {
            var faculty = i % 2 == 0 ? _data.F1 : _data.F2;
            using var response = await Send(_data.Sf(faculty), HttpMethod.Post, "/api/v1/teachers", new TeacherCreate(email, "Profesor concurent", "tenured"));
            return (response.StatusCode, Teacher: (await response.Content.ReadFromJsonAsync<TeacherDto>(Ct))?.Id);
        });

        var results = await Task.WhenAll(calls);

        results.Count(r => r.StatusCode == HttpStatusCode.Created).Should().Be(1);
        results.Count(r => r.StatusCode == HttpStatusCode.OK).Should().Be(7, because: string.Join(',', results.Select(r => r.StatusCode)));
        results.Select(r => r.Teacher).Distinct().Should().HaveCount(1);
        (await _data.CountTeachersAsync(email)).Should().Be(1);
        var teacher = (await (await Send(_data.Sg(), HttpMethod.Get, $"/api/v1/teachers/{results[0].Teacher}")).Content.ReadFromJsonAsync<TeacherDto>(Ct))!;
        teacher.Affiliations.Select(a => a.FacultyId).Should().BeEquivalentTo([_data.F1, _data.F2]);
    }

    [Theory]
    [InlineData("not-an-address", "Nume", "tenured", "email")]
    [InlineData("a@b.ro", "", "tenured", "fullName")]
    [InlineData("a@b.ro", "Nume", "volunteer", "employment")]
    public async Task SRS_ACA_12_an_invalid_definition_is_422_with_the_field(string email, string name, string employment, string field)
    {
        var problem = await CalendarApiCalls.ExpectProblemAsync(
            await Send(_data.Sf(_data.F1), HttpMethod.Post, "/api/v1/teachers", new TeacherCreate(email, name, employment)),
            HttpStatusCode.UnprocessableEntity,
            "validation.failed",
            Ct);

        problem.Errors!.Keys.Should().Contain(field);
    }

    [Fact]
    public async Task SRS_ACA_12_a_secretariat_adds_teachers_only_to_its_own_faculty_and_other_roles_not_at_all()
    {
        var body = new TeacherCreate(_data.NextEmail(), "Nume", "tenured", FacultyId: _data.F2);

        await CalendarApiCalls.ExpectProblemAsync(await Send(_data.Sf(_data.F1), HttpMethod.Post, "/api/v1/teachers", body), HttpStatusCode.Forbidden, "auth.forbidden", Ct);
        foreach (var client in new[] { _data.Academic.Dean(_data.F1), _data.Academic.Data.AsTeacher(), _data.Academic.Data.AsStudent() })
        {
            await CalendarApiCalls.ExpectProblemAsync(await Send(client, HttpMethod.Post, "/api/v1/teachers", body), HttpStatusCode.Forbidden, "auth.forbidden", Ct);
        }

        var several = await Send(_data.Sf(_data.F1, _data.F2), HttpMethod.Post, "/api/v1/teachers", body with { FacultyId = null });
        (await CalendarApiCalls.ExpectProblemAsync(several, HttpStatusCode.UnprocessableEntity, "validation.failed", Ct)).Errors!.Keys.Should().Contain("facultyId");
    }

    [Fact]
    public async Task SRS_ACA_12_a_secretariat_changes_only_its_own_faculty_in_the_affiliations_and_the_general_secretariat_any()
    {
        var (teacher, _) = await _data.CreateTeacherAsync(_data.F1);
        var f3 = (await _data.Academic.CreateFacultyAsync()).Faculty.Id;
        using var affiliated = await Send(_data.Sf(_data.F2), HttpMethod.Put, $"/api/v1/teachers/{teacher.Id}/affiliations", new[]
        {
            new TeacherAffiliationDto(_data.F1, "tenured"),
            new TeacherAffiliationDto(_data.F2, "associate"),
        }, ifMatch: await _data.TeacherTagAsync(teacher.Id));
        affiliated.StatusCode.Should().Be(HttpStatusCode.OK, because: await affiliated.Content.ReadAsStringAsync(Ct));
        var tag = AcademicTestData.TagOf(affiliated);

        // F2 neither adds F3 nor drops F1.
        await CalendarApiCalls.ExpectProblemAsync(
            await Send(_data.Sf(_data.F2), HttpMethod.Put, $"/api/v1/teachers/{teacher.Id}/affiliations", new[]
            {
                new TeacherAffiliationDto(_data.F1, "tenured"),
                new TeacherAffiliationDto(_data.F2, "associate"),
                new TeacherAffiliationDto(f3, "associate"),
            }, ifMatch: tag),
            HttpStatusCode.Forbidden,
            "auth.forbidden",
            Ct);
        await CalendarApiCalls.ExpectProblemAsync(
            await Send(_data.Sf(_data.F2), HttpMethod.Put, $"/api/v1/teachers/{teacher.Id}/affiliations", new[] { new TeacherAffiliationDto(_data.F2, "associate") }, ifMatch: tag),
            HttpStatusCode.UnprocessableEntity,
            "validation.failed",
            Ct);

        // F2 drops its own affiliation.
        using var dropped = await Send(_data.Sf(_data.F2), HttpMethod.Put, $"/api/v1/teachers/{teacher.Id}/affiliations", new[] { new TeacherAffiliationDto(_data.F1, "tenured") }, ifMatch: tag);
        dropped.StatusCode.Should().Be(HttpStatusCode.OK, because: await dropped.Content.ReadAsStringAsync(Ct));

        // The general secretariat sets any.
        using var set = await Send(
            _data.Sg(),
            HttpMethod.Put,
            $"/api/v1/teachers/{teacher.Id}/affiliations",
            new[] { new TeacherAffiliationDto(_data.F1, "tenured"), new TeacherAffiliationDto(f3, "associate") },
            ifMatch: AcademicTestData.TagOf(dropped));
        set.StatusCode.Should().Be(HttpStatusCode.OK, because: await set.Content.ReadAsStringAsync(Ct));
        (await set.Content.ReadFromJsonAsync<TeacherDto>(Ct))!.Affiliations.Select(a => a.FacultyId).Should().BeEquivalentTo([_data.F1, f3]);

        var events = await _data.AuditAsync("teacher_faculty_assignment", teacher.Id);
        events.Select(e => e.Action).Should().Equal("create", "create", "delete", "create");
    }

    [Fact]
    public async Task SRS_ACA_12_the_affiliations_need_the_current_tag_and_an_unaffiliated_unrelated_caller_cannot_use_a_stale_one()
    {
        var (teacher, tag) = await _data.CreateTeacherAsync(_data.F1);
        var body = new[] { new TeacherAffiliationDto(_data.F1, "associate") };
        var uri = $"/api/v1/teachers/{teacher.Id}/affiliations";

        await CalendarApiCalls.ExpectProblemAsync(await Send(_data.Sf(_data.F1), HttpMethod.Put, uri, body), HttpStatusCode.PreconditionRequired, "concurrency.precondition_required", Ct);
        await CalendarApiCalls.ExpectProblemAsync(await Send(_data.Sf(_data.F1), HttpMethod.Put, uri, body, ifMatch: "\"stale\""), HttpStatusCode.PreconditionFailed, "concurrency.precondition_failed", Ct);
        await CalendarApiCalls.ExpectProblemAsync(await Send(_data.Sf(_data.F1), HttpMethod.Put, uri, Array.Empty<TeacherAffiliationDto>(), ifMatch: tag), HttpStatusCode.UnprocessableEntity, "validation.failed", Ct);
        using var ok = await Send(_data.Sf(_data.F1), HttpMethod.Put, uri, body, ifMatch: tag);
        ok.StatusCode.Should().Be(HttpStatusCode.OK, because: await ok.Content.ReadAsStringAsync(Ct));
        AcademicTestData.TagOf(ok).Should().NotBe(tag, because: "a changed role changes the tag");
    }

    [Fact]
    public async Task SRS_ACA_12_a_secretariat_of_an_affiliated_faculty_and_the_general_secretariat_change_the_data_of_a_teacher_and_others_do_not()
    {
        var (teacher, tag) = await _data.CreateTeacherAsync(_data.F1);
        var uri = $"/api/v1/teachers/{teacher.Id}";

        await CalendarApiCalls.ExpectProblemAsync(
            await Send(_data.Sf(_data.F2), HttpMethod.Patch, uri, new TeacherPatch(FullName: "Intrus"), ifMatch: tag),
            HttpStatusCode.Forbidden,
            "availability.teacher.not_affiliated",
            Ct);
        await CalendarApiCalls.ExpectProblemAsync(
            await Send(_data.Sf(_data.F1), HttpMethod.Patch, uri, new TeacherPatch(FullName: "Nou"), ifMatch: "\"stale\""),
            HttpStatusCode.PreconditionFailed,
            "concurrency.precondition_failed",
            Ct);
        await CalendarApiCalls.ExpectProblemAsync(
            await Send(_data.Sf(_data.F1), HttpMethod.Patch, uri, new TeacherPatch(Employment: "volunteer"), ifMatch: tag),
            HttpStatusCode.UnprocessableEntity,
            "validation.failed",
            Ct);
        await CalendarApiCalls.ExpectProblemAsync(
            await Send(_data.Sf(_data.F1), HttpMethod.Patch, uri, new TeacherPatch(PrimaryFacultyId: _data.F2), ifMatch: tag),
            HttpStatusCode.Forbidden,
            "auth.forbidden",
            Ct);

        using var secretariat = await Send(_data.Sf(_data.F1), HttpMethod.Patch, uri, new TeacherPatch(FullName: "Nume nou", IsActive: false, Preferences: JsonElement.Parse("""{"language":"en"}""")), ifMatch: tag);
        secretariat.StatusCode.Should().Be(HttpStatusCode.OK, because: await secretariat.Content.ReadAsStringAsync(Ct));
        (await secretariat.Content.ReadFromJsonAsync<TeacherDto>(Ct))!.Should().Match<TeacherDto>(t => t.FullName == "Nume nou" && !t.IsActive && t.Preferences.GetProperty("language").GetString() == "en");

        using var general = await Send(_data.Sg(), HttpMethod.Patch, uri, new TeacherPatch(PrimaryFacultyId: _data.F2), ifMatch: AcademicTestData.TagOf(secretariat));
        general.StatusCode.Should().Be(HttpStatusCode.OK, because: await general.Content.ReadAsStringAsync(Ct));
        var moved = (await general.Content.ReadFromJsonAsync<TeacherDto>(Ct))!;
        moved.PrimaryFacultyId.Should().Be(_data.F2);
        moved.Affiliations.Select(a => a.FacultyId).Should().BeEquivalentTo([_data.F1, _data.F2], because: "the new primary faculty is affiliated too");
    }

    [Fact]
    public async Task SRS_ACA_12_moving_the_primary_faculty_keeps_the_old_one_affiliated_even_without_an_assignment_row()
    {
        // An imported teacher may have only the primary faculty, with no assignment row of its own.
        var id = Guid.CreateVersion7();
        await using (var s = await Session.BeginAsync(_data.Academic.Data.Database, DatabaseRoles.Migrator))
        {
            await s.ExecAsync(
                "INSERT INTO teacher (id, full_name, email, primary_faculty_id, employment) VALUES ($1, 'Profesor importat', $2, $3, 'associate')",
                id, _data.NextEmail(), _data.F1);
            await s.CommitAsync();
        }

        using var moved = await Send(_data.Sg(), HttpMethod.Patch, $"/api/v1/teachers/{id}", new TeacherPatch(PrimaryFacultyId: _data.F2), ifMatch: await _data.TeacherTagAsync(id));

        moved.StatusCode.Should().Be(HttpStatusCode.OK, because: await moved.Content.ReadAsStringAsync(Ct));
        var teacher = (await moved.Content.ReadFromJsonAsync<TeacherDto>(Ct))!;
        teacher.PrimaryFacultyId.Should().Be(_data.F2);
        teacher.Affiliations.Should().BeEquivalentTo([new TeacherAffiliationDto(_data.F1, "associate"), new TeacherAffiliationDto(_data.F2, "associate")]);
        var created = (await _data.AuditAsync("teacher_faculty_assignment", id)).Where(e => e.Action == "create").ToList();
        created.Should().HaveCount(2, because: "the kept affiliation of the old faculty and the new one are both written to the audit trail");
    }

    [Fact]
    public async Task SRS_ACA_12_the_department_of_a_teacher_is_cleared_on_request()
    {
        var department = Guid.CreateVersion7();
        await using (var s = await Session.BeginAsync(_data.Academic.Data.Database, DatabaseRoles.Migrator))
        {
            await s.ExecAsync("INSERT INTO department (id, code, name, home_faculty_id) VALUES ($1, $2, 'Departament de probă', $3)", department, "D" + department.ToString("N")[^8..].ToUpperInvariant(), _data.F1);
            await s.CommitAsync();
        }

        var (teacher, tag) = await _data.CreateTeacherAsync(_data.F1);
        var uri = $"/api/v1/teachers/{teacher.Id}";
        using var set = await Send(_data.Sf(_data.F1), HttpMethod.Patch, uri, new TeacherPatch(DepartmentId: department), ifMatch: tag);
        set.StatusCode.Should().Be(HttpStatusCode.OK, because: await set.Content.ReadAsStringAsync(Ct));
        (await set.Content.ReadFromJsonAsync<TeacherDto>(Ct))!.DepartmentId.Should().Be(department);

        await CalendarApiCalls.ExpectProblemAsync(
            await Send(_data.Sf(_data.F1), HttpMethod.Patch, uri, new TeacherPatch(DepartmentId: department, ClearDepartment: true), ifMatch: AcademicTestData.TagOf(set)),
            HttpStatusCode.UnprocessableEntity,
            "validation.failed",
            Ct);

        using var cleared = await Send(_data.Sf(_data.F1), HttpMethod.Patch, uri, new TeacherPatch(ClearDepartment: true), ifMatch: AcademicTestData.TagOf(set));
        cleared.StatusCode.Should().Be(HttpStatusCode.OK, because: await cleared.Content.ReadAsStringAsync(Ct));
        (await cleared.Content.ReadFromJsonAsync<TeacherDto>(Ct))!.DepartmentId.Should().BeNull();
    }

    [Fact]
    public async Task SRS_ACA_12_a_teacher_changes_only_their_own_title_and_preferences()
    {
        var (teacher, _) = await _data.CreateTeacherAsync(_data.F1);
        var account = await _data.LinkAccountAsync(teacher.Id);
        var own = _data.ClientOf(account, "teacher");
        var tag = await _data.TeacherTagAsync(teacher.Id, own);
        var uri = $"/api/v1/teachers/{teacher.Id}";

        foreach (var forbidden in new[] { new TeacherPatch(FullName: "Alt nume"), new TeacherPatch(IsActive: false), new TeacherPatch(Employment: "external"), new TeacherPatch(DepartmentId: Guid.NewGuid()), new TeacherPatch(PrimaryFacultyId: _data.F2) })
        {
            await CalendarApiCalls.ExpectProblemAsync(await Send(own, HttpMethod.Patch, uri, forbidden, ifMatch: tag), HttpStatusCode.Forbidden, "auth.forbidden", Ct);
        }

        using var response = await Send(own, HttpMethod.Patch, uri, new TeacherPatch(AcademicTitle: "Prof. dr.", Preferences: JsonElement.Parse("""{"theme":"dark"}""")), ifMatch: tag);
        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync(Ct));
        (await response.Content.ReadFromJsonAsync<TeacherDto>(Ct))!.Should().Match<TeacherDto>(t => t.AcademicTitle == "Prof. dr." && t.HasAccount && t.Email == teacher.Email);

        var other = _data.ClientOf(await _data.NewUserAsync(), "teacher");
        await CalendarApiCalls.ExpectProblemAsync(await Send(other, HttpMethod.Patch, uri, new TeacherPatch(AcademicTitle: "x"), ifMatch: AcademicTestData.TagOf(response)), HttpStatusCode.Forbidden, "availability.teacher.not_affiliated", Ct);
        await CalendarApiCalls.ExpectProblemAsync(await Send(other, HttpMethod.Get, uri), HttpStatusCode.Forbidden, "auth.forbidden", Ct);
    }

    [Fact]
    public async Task SRS_ACA_12_the_address_is_shown_only_to_the_general_secretariat_an_affiliated_secretariat_and_the_teacher()
    {
        var (teacher, _) = await _data.CreateTeacherAsync(_data.F1);
        var account = await _data.LinkAccountAsync(teacher.Id);

        async Task<string?> EmailSeenBy(HttpClient client) =>
            (await (await Send(client, HttpMethod.Get, $"/api/v1/teachers/{teacher.Id}")).Content.ReadFromJsonAsync<TeacherDto>(Ct))!.Email;

        (await EmailSeenBy(_data.Sg())).Should().Be(teacher.Email);
        (await EmailSeenBy(_data.Admin())).Should().Be(teacher.Email);
        (await EmailSeenBy(_data.Sf(_data.F1))).Should().Be(teacher.Email);
        (await EmailSeenBy(_data.ClientOf(account, "teacher"))).Should().Be(teacher.Email);
        (await EmailSeenBy(_data.Sf(_data.F2))).Should().BeNull();

        var listed = await (await Send(_data.Sf(_data.F2), HttpMethod.Get, "/api/v1/teachers?q=" + Uri.EscapeDataString(teacher.FullName))).Content.ReadFromJsonAsync<Page<TeacherDto>>(Ct);
        listed!.Items.Should().Contain(t => t.Id == teacher.Id && t.Email == null);
        var own = await (await Send(_data.Sf(_data.F1), HttpMethod.Get, "/api/v1/teachers?q=" + Uri.EscapeDataString(teacher.FullName))).Content.ReadFromJsonAsync<Page<TeacherDto>>(Ct);
        own!.Items.Should().Contain(t => t.Id == teacher.Id && t.Email == teacher.Email);
    }

    [Fact]
    public async Task SRS_ACA_12_the_list_is_searched_by_name_and_faculty_and_paged_by_name_with_a_tag()
    {
        var marker = "Zeta" + Guid.CreateVersion7().ToString("N")[^6..];
        var names = new[] { marker + " Alin", marker + " Bianca", marker + " Cătălin", marker + " Dora", marker + " Emil" };
        foreach (var name in names.Reverse())
        {
            await _data.CreateTeacherAsync(_data.F2, name: name);
        }

        var seen = new List<string>();
        string? cursor = null;
        var pages = 0;
        do
        {
            var uri = $"/api/v1/teachers?q={marker}&faculty={_data.F2}&limit=2" + (cursor is null ? string.Empty : "&cursor=" + Uri.EscapeDataString(cursor));
            using var response = await Send(_data.Sg(), HttpMethod.Get, uri);
            var page = await AcademicTestData.ReadAsync<Page<TeacherDto>>(response);
            seen.AddRange(page.Items.Select(t => t.FullName));
            cursor = page.NextCursor;
            pages++;
        }
        while (cursor is not null && pages < 10);

        seen.Should().Equal(names);
        pages.Should().Be(3);

        using var none = await Send(_data.Sg(), HttpMethod.Get, $"/api/v1/teachers?q={marker}&faculty={_data.F1}");
        (await AcademicTestData.ReadAsync<Page<TeacherDto>>(none)).Items.Should().BeEmpty();

        await CalendarApiCalls.ExpectProblemAsync(await Send(_data.Sg(), HttpMethod.Get, "/api/v1/teachers?cursor=garbage"), HttpStatusCode.BadRequest, "request.malformed", Ct);
        await CalendarApiCalls.ExpectProblemAsync(await Send(_data.Sg(), HttpMethod.Get, "/api/v1/teachers?limit=0"), HttpStatusCode.BadRequest, "request.malformed", Ct);
        await CalendarApiCalls.ExpectProblemAsync(await Send(_data.Academic.Data.AsTeacher(), HttpMethod.Get, "/api/v1/teachers"), HttpStatusCode.Forbidden, "auth.forbidden", Ct);
    }

    [Fact]
    public async Task SRS_ACA_12_a_read_is_conditional_on_the_tag_and_a_change_gives_a_new_tag()
    {
        var (teacher, _) = await _data.CreateTeacherAsync(_data.F1);
        var uri = $"/api/v1/teachers/{teacher.Id}";
        var tag = await _data.TeacherTagAsync(teacher.Id);

        using var unchanged = await Send(_data.Sg(), HttpMethod.Get, uri, ifNoneMatch: tag);
        unchanged.StatusCode.Should().Be(HttpStatusCode.NotModified);

        using var patched = await Send(_data.Sf(_data.F1), HttpMethod.Patch, uri, new TeacherPatch(AcademicTitle: "Prof. dr."), ifMatch: tag);
        patched.StatusCode.Should().Be(HttpStatusCode.OK);
        using var changed = await Send(_data.Sg(), HttpMethod.Get, uri, ifNoneMatch: tag);
        changed.StatusCode.Should().Be(HttpStatusCode.OK);
        AcademicTestData.TagOf(changed).Should().NotBe(tag);

        await CalendarApiCalls.ExpectProblemAsync(await Send(_data.Sg(), HttpMethod.Get, $"/api/v1/teachers/{Guid.NewGuid()}"), HttpStatusCode.NotFound, "resource.not_found", Ct);
    }

    [Fact]
    public async Task SRS_ACA_12_the_audit_of_a_teacher_never_holds_the_name_the_title_or_the_address()
    {
        var (teacher, tag) = await _data.CreateTeacherAsync(_data.F1, name: "Nume Foarte Personal");
        using var patched = await Send(_data.Sf(_data.F1), HttpMethod.Patch, $"/api/v1/teachers/{teacher.Id}", new TeacherPatch(FullName: "Alt Nume Personal", AcademicTitle: "Lect. dr."), ifMatch: tag);
        patched.StatusCode.Should().Be(HttpStatusCode.OK);

        var events = await _data.AuditAsync("teacher", teacher.Id);

        events.Select(e => e.Action).Should().Equal("create", "update");
        foreach (var e in events)
        {
            e.Diff.Should().NotContain("Personal").And.NotContain(teacher.Email!).And.NotContain("Lect. dr.");
            e.Faculty.Should().Be(_data.F1);
        }
    }
}
