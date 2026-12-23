using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Genesis.Api.Infrastructure.Auth;
using Genesis.Database.Tests.Identity.Infrastructure;
using Genesis.Database.Tests.Infrastructure;
using Genesis.TestSupport;
using Npgsql;

namespace Genesis.Database.Tests.Authorization;

/// <summary>A request ready to send, with the client that carries the caller's token.</summary>
public sealed record PreparedRequest(HttpClient Client, HttpRequestMessage Message);

/// <summary>
/// Seeds the scenario of the authorization matrix once per test class (faculties A and B with a group each, a calendar
/// year and semester, an institution) and builds, for each case, a fresh caller of the case's role and fresh targets for the
/// request's templates, so an allowed write never changes what a later row sees. Callers are fresh too, which keeps one
/// caller's rate limit out of the other rows.
/// </summary>
public sealed partial class MatrixFixtures(PostgresFixture postgres, RedisFixture redis) : IAsyncLifetime
{
    private const string StaffDomain = ProvisioningSeed.StaffDomain;
    // Every allowed write on a semester gets a year of its own; refused and read-only cases share one semester (a refusal
    // writes nothing, which the matrix test checks), so the range lasts for many more rows than the matrix has.
    private const int FirstYear = 2030;
    private const int LastYear = 2990;

    // A body written "multipart:<text>" is sent as the file of a multipart form.
    private const string MultipartPrefix = "multipart:";

    private static int _sequence;

    private readonly SemaphoreSlim _sharedSemesterGate = new(1, 1);
    private string? _sharedSemester;

    private TestDatabase _database = null!;

    public IdentityApiFactory Factory { get; private set; } = null!;

    public Scenario Scenario { get; private set; } = null!;

    /// <summary>A group of faculty B: the "other faculty" of the faculty-scoped rows.</summary>
    public Guid GroupOfFacultyB { get; private set; }

    /// <summary>A user who sent invitations that no case's caller sent.</summary>
    public Guid Inviter { get; private set; }

    public async ValueTask InitializeAsync()
    {
        _database = await postgres.CloneAsync("authorization_matrix");
        Scenario = await ScenarioBuilder.BuildAsync(_database);
        await ProvisioningSeed.InstitutionAsync(_database);
        Inviter = await IdentitySeed.UserAsync(_database, email: $"inviter@{StaffDomain}");

        var program = Guid.CreateVersion7();
        GroupOfFacultyB = Guid.CreateVersion7();
        await IdentitySeed.ExecAsync(
            _database,
            "INSERT INTO genesis.program (id, faculty_id, code, name, cycle, language, study_form, calendar_mode, time_grid_id, duration_years) " +
            "SELECT $1, $2, 'PB', 'Program B', 'bachelor', 'ro', 'full_time', 'standard', (SELECT id FROM genesis.time_grid ORDER BY name LIMIT 1), 3",
            program,
            Scenario.F2);
        await IdentitySeed.ExecAsync(
            _database,
            "INSERT INTO genesis.student_group (id, program_id, academic_year_id, parent_id, kind, study_year, code, label) " +
            "SELECT $1, $2, academic_year_id, NULL, 'year', 1, 'YB', 'Year B' FROM genesis.student_group WHERE id = $3",
            GroupOfFacultyB,
            program,
            Scenario.YearGroup);
        Factory = new IdentityApiFactory(_database, redis.ConnectionString)
        {
            HookSecret = "v1,whsec_" + Convert.ToBase64String(new byte[24]),
            EchoEndpointName = true,
        };
    }

    public async ValueTask DisposeAsync()
    {
        _sharedSemesterGate.Dispose();
        Factory.Dispose();
        await _database.DisposeAsync();
    }

    /// <summary>Counts and hashes the rows of <paramref name="tables"/>, as the table owner, so the rows' content is compared and not only their number.</summary>
    public async Task<IReadOnlyDictionary<string, string>> FingerprintAsync(IEnumerable<string> tables)
    {
        ArgumentNullException.ThrowIfNull(tables);
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        await using var connection = await _database.OpenAsync(DatabaseRoles.Migrator);
        foreach (var table in tables)
        {
            if (!TableName().IsMatch(table))
            {
                throw new ArgumentException($"'{table}' is not a table name.", nameof(tables));
            }

            await using var command = new NpgsqlCommand(
                $"SELECT count(*)::text || ':' || coalesce(sum(hashtextextended(t::text, 0)), 0)::text FROM genesis.{table} t",
                connection);
            result[table] = (string)(await command.ExecuteScalarAsync())!;
        }

        return result;
    }

    /// <summary>Builds the request of <paramref name="endpoint"/> for the caller of <paramref name="matrixCase"/>.</summary>
    public async Task<PreparedRequest> PrepareAsync(MatrixEndpoint endpoint, MatrixCase matrixCase)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        ArgumentNullException.ThrowIfNull(matrixCase);

        var caller = await NewCallerAsync(matrixCase);
        var context = new CaseContext(matrixCase, caller.Id, endpoint.Mutates && matrixCase.Expected == MatrixOutcome.Allow);
        var route = await ResolveAsync(endpoint.Route, context);
        if (endpoint.Query is not null)
        {
            route += "?" + await ResolveAsync(endpoint.Query, context);
        }

        var message = new HttpRequestMessage(new HttpMethod(endpoint.Method), route);
        if (endpoint.Body is { } body && body.StartsWith(MultipartPrefix, StringComparison.Ordinal))
        {
            var form = new MultipartFormDataContent();
            form.Add(new ByteArrayContent(new UTF8Encoding(false).GetBytes(await ResolveAsync(body[MultipartPrefix.Length..], context))), "file", "matrix.csv");
            message.Content = form;
        }
        else if (endpoint.Body is not null)
        {
            message.Content = new StringContent(await ResolveAsync(endpoint.Body, context), Encoding.UTF8, "application/json");
        }

        foreach (var (name, value) in endpoint.Headers)
        {
            message.Headers.TryAddWithoutValidation(name, value);
        }

        var client = Factory.CreateClient();
        if (caller.Email is not null)
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
                "Bearer",
                Factory.Issuer.CreateToken(caller.Id.ToString(), extraClaims: SupabaseClaims.For(caller.Email, matrixCase.Aal)));
        }

        return new PreparedRequest(client, message);
    }

    private async Task<(Guid Id, string? Email)> NewCallerAsync(MatrixCase matrixCase)
    {
        if (matrixCase.Role == "anonymous")
        {
            return (Guid.CreateVersion7(), null);
        }

        var id = Guid.CreateVersion7();
        var email = matrixCase.Role == "student" ? $"s{id:N}@{ProvisioningSeed.StudentDomain}" : $"{id:N}@{StaffDomain}";
        await IdentitySeed.UserAsync(_database, email: email, id: id);
        var faculty = matrixCase.Role is "faculty_secretariat" or "dean_office" or "teacher" ? Scenario.F1 : (Guid?)null;
        await IdentitySeed.RoleAsync(_database, id, matrixCase.Role, faculty);
        if (matrixCase.Role == "student")
        {
            await IdentitySeed.MembershipAsync(_database, id, Scenario.LeafGroup);
        }

        return (id, email);
    }

    private async Task<string> ResolveAsync(string template, CaseContext context)
    {
        var builder = new StringBuilder();
        var position = 0;
        foreach (Match match in Token().Matches(template))
        {
            builder.Append(template, position, match.Index - position);
            builder.Append(await ValueAsync(match.Groups[1].Value, context));
            position = match.Index + match.Length;
        }

        builder.Append(template, position, template.Length - position);
        return builder.ToString();
    }

    private async Task<string> ValueAsync(string token, CaseContext context)
    {
        if (context.Values.TryGetValue(token, out var known))
        {
            return known;
        }

        var value = token switch
        {
            "rel.group" => (context.Case.Relation == "other_faculty" ? GroupOfFacultyB : Scenario.LeafGroup).ToString(),
            "rel.member" => await NewMemberAsync(Guid.Parse(await ValueAsync("rel.group", context))),
            "rel.pendingEmail" => await NewPendingAsync(Guid.Parse(await ValueAsync("rel.group", context))),
            "rel.user" => await RelatedUserAsync(context),
            "rel.suspendedUser" => await NewUserAsync(AppRoles.Teacher, Scenario.F1, "suspended"),
            "rel.invitation" => await NewInvitationAsync(context.Case.Relation == "own" && context.Case.Role != "anonymous" ? context.CallerId : Inviter),
            "semester" => context.ChangesData ? (await NewSemesterAsync()).Id.ToString() : await SharedSemesterAsync(),
            "exception" => await NewExceptionAsync(Guid.Parse(await ValueAsync("semester", context))),
            "timeGrid" => await NewTimeGridAsync(),
            "building" => await NewBuildingAsync(),
            "room" => await NewRoomAsync(),
            "rel.booking" => await NewBookingAsync(context),
            "body.booking" => await BookingBodyAsync(context),
            "roomFeature" => "m" + Guid.CreateVersion7().ToString("N"),
            "faculty" => await NewFacultyAsync(),
            "department" => await NewDepartmentAsync(),
            "rel.faculty" => RelatedFaculty(context).ToString(),
            "rel.program" => await NewProgramAsync(RelatedFaculty(context)),
            "rel.newGroup" => await NewGroupAsync(Guid.Parse(await ValueAsync("rel.program", context))),
            "rel.course" => await NewCourseAsync(Guid.Parse(await ValueAsync("rel.program", context))),
            "rel.offering" => await NewOfferingAsync(RelatedFaculty(context)),
            "rel.couplingOffering" => await NewCouplingAsync(context),
            "rel.couplingGroup" => await CouplingGroupAsync(context),
            "rel.component" => await NewComponentAsync(Guid.Parse(await ValueAsync("rel.offering", context))),
            "rel.teacher" => await NewTeacherAsync(context),
            "rel.rule" => await NewRuleAsync(context),
            "rel.import" => await NewImportJobAsync(context),
            "body.importCommit" => "{}",
            "file.rooms" => $"building_code;number;floor;capacity;room_type\nM{Guid.CreateVersion7().ToString("N")[^8..].ToUpperInvariant()};1;1;30;seminar\n",
            "body.ruleCreate" => await RuleCreateBodyAsync(context),
            "body.rulePatch" => """{"note":"Matrix note"}""",
            "body.teacherCreate" => $$"""{"email":"m{{Guid.CreateVersion7():N}}@ura.example","fullName":"Matrix teacher","employment":"tenured","facultyId":"{{RelatedFaculty(context)}}"}""",
            "body.teacherPatch" => """{"academicTitle":"Conf. dr."}""",
            "body.affiliations" => AffiliationsBody(RelatedFaculty(context)),
            "body.availability" => """{"intervals":[{"day":1,"start":"10:00","end":"12:00","kind":"unavailable"}]}""",
            "body.componentUpdate" => """{"roomTypes":["seminar","lecture_room"]}""",
            "body.sections" => "[]",
            "body.audience" => $$"""[{"groupId":"{{Scenario.YearGroup}}"}]""",
            "body.offering" => await OfferingBodyAsync(RelatedFaculty(context)),
            "body.offeringPatch" => """{"status":"ready"}""",
            "body.offeringGenerate" => $$"""{"semesterId":"{{Scenario.OpenSemester}}","programIds":["{{await ValueAsync("rel.program", context)}}"],"studyYears":[1]}""",
            "body.faculty" => $$"""{"shortCode":"M{{Guid.CreateVersion7().ToString("N")[^10..].ToUpperInvariant()}}","name":"Matrix faculty","color":"#336699"}""",
            "body.facultyPatch" => """{"name":"Matrix faculty renamed"}""",
            "body.department" => $$"""{"code":"M{{Guid.CreateVersion7().ToString("N")[^10..].ToUpperInvariant()}}","name":"Matrix department"}""",
            "body.departmentPatch" => """{"name":"Matrix department renamed"}""",
            "body.program" => await ProgramBodyAsync(RelatedFaculty(context)),
            "body.programPatch" => """{"name":"Matrix program renamed"}""",
            "body.group" => await GroupBodyAsync(Guid.Parse(await ValueAsync("rel.program", context))),
            "body.groupPatch" => """{"label":"Matrix group renamed"}""",
            "body.course" => CourseBody(await ValueAsync("rel.program", context)),
            "body.coursePatch" => """{"ects":6}""",
            "body.academicYear" => AcademicYearBody(),
            "body.semester" => await SemesterBodyAsync(),
            "body.semesterPatch" => SemesterPatchBody(await SemesterOfAsync(context)),
            "body.weeks" => WeeksBody(await SemesterOfAsync(context)),
            "body.periods" => """[{"code":"M1","label":"Module one","weeks":[1,2,3,4,5,6,7]}]""",
            "body.phases" => PhasesBody(await SemesterOfAsync(context)),
            "body.exception" => ExceptionBody(await SemesterOfAsync(context)),
            "body.timeGrid" => TimeGridBody(),
            "body.building" => $$"""{"code":"M{{Guid.CreateVersion7().ToString("N")[^12..].ToUpperInvariant()}}","name":"Matrix building"}""",
            "body.buildingPatch" => """{"name":"Matrix building renamed"}""",
            "body.room" => $$"""{"buildingId":"{{await NewBuildingAsync()}}","number":"{{Guid.CreateVersion7().ToString("N")[^10..]}}","roomType":"seminar","floor":1,"capacity":30}""",
            "body.roomPatch" => """{"name":"Matrix room renamed"}""",
            "body.roomFeature" => """{"labelRo":"Dotare de probă","labelEn":"Matrix feature","valueType":"boolean"}""",
            "body.composition" => """{"partRoomIds":[]}""",
            "body.timeGridPatch" => $$"""{"name":"Grid {{Guid.CreateVersion7():N}}"}""",
            "body.invite" => InviteBody(),
            "body.roles" => $$"""{"roles":[{"role":"teacher","facultyId":"{{Scenario.F1}}","programId":null}]}""",
            "body.me" => """{"language":"ro"}""",
            "body.institution" => await InstitutionBodyAsync(),
            "body.studentEmail" => $$"""{"email":"new{{Guid.CreateVersion7():N}}@{{ProvisioningSeed.StudentDomain}}"}""",
            _ => throw new InvalidOperationException($"The matrix names an unknown template value '{{{token}}}'."),
        };
        context.Values[token] = value;
        return value;
    }

    // A held booking of the case's semester with its commitment, written as the owner under the semester's lock.
    private async Task<string> NewBookingAsync(CaseContext context)
    {
        var semester = Guid.Parse(await ValueAsync("semester", context));
        var start = (await SemesterDatesAsync(semester)).Start.AddDays(1);
        var room = Guid.Parse(await NewRoomAsync());
        var booking = Guid.CreateVersion7();
        var from = new DateTime(start.Year, start.Month, start.Day, 7, 0, 0, DateTimeKind.Utc);
        await using var connection = await _database.OpenAsync(DatabaseRoles.Migrator);
        await using var transaction = await connection.BeginTransactionAsync();
        await SqlHelpers.WithSemesterLockAsync(connection, transaction, semester);
        await using (var insert = new NpgsqlCommand(
            "INSERT INTO genesis.booking (id, semester_id, room_id, kind, title, pattern_kind, starts_at, ends_at, status, expires_at, requested_by) " +
            "VALUES ($1, $2, $3, 'event', 'Matrix booking', 'single', $4, $5, 'held', now() + interval '1 day', $6)",
            connection,
            transaction))
        {
            foreach (var value in new object[] { booking, semester, room, from, from.AddHours(1), Inviter })
            {
                insert.Parameters.Add(new NpgsqlParameter { Value = value });
            }

            await insert.ExecuteNonQueryAsync();
        }

        await using (var commitment = new NpgsqlCommand(
            "INSERT INTO genesis.commitment (id, resource_kind, room_id, during, status, source_kind, booking_id, semester_id, title, expires_at) " +
            "VALUES ($1, 'room', $2, tstzrange($3, $4, '[)'), 'held', 'event', $5, $6, 'Matrix booking', now() + interval '1 day')",
            connection,
            transaction))
        {
            foreach (var value in new object[] { Guid.CreateVersion7(), room, from, from.AddHours(1), booking, semester })
            {
                commitment.Parameters.Add(new NpgsqlParameter { Value = value });
            }

            await commitment.ExecuteNonQueryAsync();
        }

        await transaction.CommitAsync();
        return booking.ToString();
    }

    // A single booking of a new room on the second day of the case's semester.
    private async Task<string> BookingBodyAsync(CaseContext context)
    {
        var semester = await SemesterOfAsync(context);
        var date = semester.Start.AddDays(1);
        return $$"""{"semesterId":"{{semester.Id}}","roomId":"{{await NewRoomAsync()}}","kind":"event","patternKind":"single","date":"{{date:yyyy-MM-dd}}","start":"10:00:00","end":"12:00:00","title":"Matrix booking","hold":false}""";
    }

    // A teacher of the related faculty; in the own relation the teacher role's caller is that teacher.
    private async Task<string> NewTeacherAsync(CaseContext context)
    {
        var faculty = RelatedFaculty(context);
        var id = Guid.CreateVersion7();
        Guid? account = context.Case is { Role: "teacher", Relation: "own" } ? context.CallerId : null;
        await IdentitySeed.ExecAsync(
            _database,
            "INSERT INTO genesis.teacher (id, user_id, full_name, email, primary_faculty_id, employment) VALUES ($1, $2, 'Matrix teacher', $3, $4, 'associate')",
            id,
            account,
            $"t{id:N}@ura.example",
            faculty);
        await IdentitySeed.ExecAsync(
            _database,
            "INSERT INTO genesis.teacher_faculty_assignment (teacher_id, faculty_id, role) VALUES ($1, $2, 'associate')",
            id,
            faculty);
        return id.ToString();
    }

    // A rule of the related faculty on a teacher of that faculty, in the case's semester: the rule a change or a read is aimed at.
    private async Task<string> NewRuleAsync(CaseContext context)
    {
        var id = Guid.CreateVersion7();
        await IdentitySeed.ExecAsync(
            _database,
            "INSERT INTO genesis.scheduling_rule (id, semester_id, owner_faculty_id, target_kind, target_id, rule_type, params, strength) " +
            "VALUES ($1, $2, $3, 'teacher', $4, 'max_days', '{\"days\":3}'::jsonb, 'hard')",
            id,
            Guid.Parse(await ValueAsync("semester", context)),
            RelatedFaculty(context),
            Guid.Parse(await ValueAsync("rel.teacher", context)));
        return id.ToString();
    }

    // An import job of the caller (own) or of someone else, with a report that has no valid row.
    private async Task<string> NewImportJobAsync(CaseContext context)
    {
        var id = Guid.CreateVersion7();
        await IdentitySeed.ExecAsync(
            _database,
            "INSERT INTO genesis.exchange_job (id, direction, kind, status, parameters, input_filename, input_file, report, row_count, error_count, requested_by, expires_at) " +
            "VALUES ($1, 'import', 'rooms', 'invalid', '{\"separator\":null,\"createMissingBuildings\":false,\"acceptedWarnings\":false}'::jsonb, 'matrix.csv', $2, $3::jsonb, 1, 1, $4, '2999-01-01')",
            id,
            "building_code;number;floor;capacity;room_type\nNOPE;1;1;30;seminar\n"u8.ToArray(),
            """{"rows":1,"valid":0,"errors":1,"warnings":0,"unchanged":0,"issues":[],"truncated":false,"changes":[],"mapping":{"created":[],"updated":[],"unchanged":[],"skipped":[]},"fingerprint":"matrix","failure":null}""",
            context.Case.Relation == "own" && context.Case.Role != "anonymous" ? context.CallerId : Inviter);
        return id.ToString();
    }

    private async Task<string> RuleCreateBodyAsync(CaseContext context) =>
        $$"""{"semesterId":"{{await ValueAsync("semester", context)}}","targetKind":"teacher","targetId":"{{await ValueAsync("rel.teacher", context)}}","ruleType":"max_days","params":{"days":3},"ownerFacultyId":"{{RelatedFaculty(context)}}"}""";

    // The teacher's affiliation as it is, and the caller's faculty added to it.
    private string AffiliationsBody(Guid teacherFaculty) =>
        teacherFaculty == Scenario.F1
            ? $$"""[{"facultyId":"{{Scenario.F1}}","role":"associate"}]"""
            : $$"""[{"facultyId":"{{teacherFaculty}}","role":"associate"},{"facultyId":"{{Scenario.F1}}","role":"associate"}]""";

    private Guid RelatedFaculty(CaseContext context) => context.Case.Relation == "other_faculty" ? Scenario.F2 : Scenario.F1;

    private async Task<string> NewFacultyAsync()
    {
        var id = Guid.CreateVersion7();
        await IdentitySeed.ExecAsync(
            _database,
            "INSERT INTO genesis.faculty (id, short_code, name, color) VALUES ($1, $2, 'Matrix faculty', '#336699')",
            id,
            "M" + id.ToString("N")[^10..].ToUpperInvariant());
        return id.ToString();
    }

    private async Task<string> NewDepartmentAsync()
    {
        var id = Guid.CreateVersion7();
        await IdentitySeed.ExecAsync(
            _database,
            "INSERT INTO genesis.department (id, code, name) VALUES ($1, $2, 'Matrix department')",
            id,
            "M" + id.ToString("N")[^10..].ToUpperInvariant());
        return id.ToString();
    }

    private async Task<string> NewProgramAsync(Guid faculty)
    {
        var id = Guid.CreateVersion7();
        await IdentitySeed.ExecAsync(
            _database,
            "INSERT INTO genesis.program (id, faculty_id, code, name, cycle, language, study_form, calendar_mode, time_grid_id, duration_years) " +
            "SELECT $1, $2, $3, 'Matrix program', 'bachelor', 'ro', 'full_time', 'standard', (SELECT id FROM genesis.time_grid ORDER BY name LIMIT 1), 3",
            id,
            faculty,
            "P" + id.ToString("N")[^10..].ToUpperInvariant());
        return id.ToString();
    }

    private async Task<string> NewGroupAsync(Guid program)
    {
        var id = Guid.CreateVersion7();
        await IdentitySeed.ExecAsync(
            _database,
            "INSERT INTO genesis.student_group (id, program_id, academic_year_id, parent_id, kind, study_year, code, label, size) " +
            "SELECT $1, $2, academic_year_id, NULL, 'year', 1, $4, 'Matrix group', 10 FROM genesis.student_group WHERE id = $3",
            id,
            program,
            Scenario.YearGroup,
            "G" + id.ToString("N")[^10..].ToUpperInvariant());
        return id.ToString();
    }

    private async Task<string> NewCourseAsync(Guid program)
    {
        var id = Guid.CreateVersion7();
        await IdentitySeed.ExecAsync(
            _database,
            "INSERT INTO genesis.course (id, owner_program_id, code, name, study_year, semester_no, ects, nominal_weekly_hours) " +
            "VALUES ($1, $2, $3, 'Matrix course', 1, 1, 5, '{\"lecture\":2}')",
            id,
            program,
            "C" + id.ToString("N")[^10..].ToUpperInvariant());
        return id.ToString();
    }

    private async Task<string> NewOfferingAsync(Guid faculty)
    {
        var course = Guid.Parse(await NewCourseAsync(Guid.Parse(await NewProgramAsync(faculty))));
        var id = Guid.CreateVersion7();
        await IdentitySeed.ExecAsync(
            _database,
            "INSERT INTO genesis.course_offering (id, course_id, semester_id, initiating_faculty_id, delivery_period_id) VALUES ($1, $2, $3, $4, $5)",
            id,
            course,
            Scenario.OpenSemester,
            faculty,
            Scenario.DeliveryM1);
        return id.ToString();
    }

    // An offering of the other faculty than the group's, with the group proposed: the caller (faculty A) receives it in the own relation and proposed it in the other_faculty relation.
    private async Task<string> NewCouplingAsync(CaseContext context)
    {
        var receiving = RelatedFaculty(context);
        var initiating = receiving == Scenario.F1 ? Scenario.F2 : Scenario.F1;
        var offering = await NewOfferingAsync(initiating);
        var group = await NewGroupAsync(Guid.Parse(await NewProgramAsync(receiving)));
        await IdentitySeed.ExecAsync(
            _database,
            "INSERT INTO genesis.offering_audience (offering_id, student_group_id, joint_type, status) VALUES ($1, $2, 'cross_faculty', 'proposed')",
            Guid.Parse(offering),
            Guid.Parse(group));
        context.Values["rel.couplingGroup"] = group;
        return offering;
    }

    private async Task<string> CouplingGroupAsync(CaseContext context)
    {
        await ValueAsync("rel.couplingOffering", context);
        return context.Values["rel.couplingGroup"];
    }

    private async Task<string> NewComponentAsync(Guid offering)
    {
        var id = Guid.CreateVersion7();
        await IdentitySeed.ExecAsync(
            _database,
            "INSERT INTO genesis.offering_component (id, offering_id, activity_type, total_sessions, session_minutes, audience_level, room_types) " +
            "VALUES ($1, $2, 'lecture', 14, 80, 'year', ARRAY['lecture_room'])",
            id,
            offering);
        return id.ToString();
    }

    // A course with a year node to teach it to, so the offering can be created; the period is named because the scenario's semester only has M1.
    private async Task<string> OfferingBodyAsync(Guid faculty)
    {
        var program = await NewProgramAsync(faculty);
        await NewGroupAsync(Guid.Parse(program));
        var course = await NewCourseAsync(Guid.Parse(program));
        return $$"""{"courseId":"{{course}}","semesterId":"{{Scenario.OpenSemester}}","deliveryPeriodId":"{{Scenario.DeliveryM1}}"}""";
    }

    private static string CourseBody(string program) =>
        $$"""{"ownerProgramId":"{{program}}","code":"C{{Guid.CreateVersion7().ToString("N")[^10..].ToUpperInvariant()}}","name":"Matrix course","studyYear":1,"semesterNo":1,"ects":5,"nominalWeeklyHours":{"lecture":2,"seminar":1}"""
        + "}";

    private async Task<string> ProgramBodyAsync(Guid faculty)
    {
        var timeGrid = await ProvisioningSeed.ScalarAsync<Guid>(_database, "SELECT id FROM genesis.time_grid ORDER BY name LIMIT 1");
        return $$"""{"facultyId":"{{faculty}}","code":"P{{Guid.CreateVersion7().ToString("N")[^10..].ToUpperInvariant()}}","name":"Matrix program","cycle":"bachelor","language":"ro","studyForm":"full_time","calendarMode":"standard","timeGridId":"{{timeGrid}}","durationYears":3}""";
    }

    private async Task<string> GroupBodyAsync(Guid program)
    {
        var year = await ProvisioningSeed.ScalarAsync<Guid>(_database, "SELECT academic_year_id FROM genesis.student_group WHERE id = $1", Scenario.YearGroup);
        return $$"""{"kind":"year","code":"G{{Guid.CreateVersion7().ToString("N")[^10..].ToUpperInvariant()}}","programId":"{{program}}","academicYearId":"{{year}}","studyYear":1,"size":20}""";
    }

    private async Task<string> RelatedUserAsync(CaseContext context) => context.Case.Relation switch
    {
        "own" => context.CallerId.ToString(),
        "other_faculty" => await NewUserAsync(AppRoles.Teacher, Scenario.F2, "active"),
        _ => await NewUserAsync(AppRoles.Teacher, Scenario.F1, "active"),
    };

    private async Task<string> NewUserAsync(string role, Guid faculty, string status)
    {
        var id = Guid.CreateVersion7();
        await IdentitySeed.UserAsync(_database, status, $"{id:N}@{StaffDomain}", id);
        await IdentitySeed.RoleAsync(_database, id, role, faculty);
        return id.ToString();
    }

    private async Task<string> NewMemberAsync(Guid group)
    {
        var id = Guid.CreateVersion7();
        await IdentitySeed.UserAsync(_database, email: $"m{id:N}@{ProvisioningSeed.StudentDomain}", id: id);
        await IdentitySeed.RoleAsync(_database, id, AppRoles.Student);
        await IdentitySeed.MembershipAsync(_database, id, group);
        return id.ToString();
    }

    private async Task<string> NewPendingAsync(Guid group)
    {
        var email = $"p{Guid.CreateVersion7():N}@{ProvisioningSeed.StudentDomain}";
        await ProvisioningSeed.PendingAsync(_database, email, group);
        return email;
    }

    private async Task<string> NewInvitationAsync(Guid invitedBy)
    {
        var id = await ProvisioningSeed.InvitationAsync(
            _database,
            $"i{Guid.CreateVersion7():N}@{StaffDomain}",
            $$"""[{"role":"teacher","facultyId":"{{Scenario.F1}}"}]""",
            invitedBy);
        return id.ToString();
    }

    private async Task<string> NewExceptionAsync(Guid semester)
    {
        var id = Guid.CreateVersion7();

        // The shared semester collects one exception per refused case, so each takes the next free day.
        var taken = await ProvisioningSeed.ScalarAsync<long>(_database, "SELECT count(*) FROM genesis.calendar_exception WHERE semester_id = $1", semester);
        var day = (await SemesterDatesAsync(semester)).Start.AddDays(2 + (int)taken);
        await IdentitySeed.ExecAsync(
            _database,
            "INSERT INTO genesis.calendar_exception (id, semester_id, day, kind) VALUES ($1, $2, $3, 'holiday')",
            id,
            semester,
            day);
        return id.ToString();
    }

    /// <summary>Creates a time grid through the API as a general secretariat in a second-factor session.</summary>
    private async Task<string> NewTimeGridAsync()
    {
        var id = Guid.CreateVersion7();
        var email = $"g{id:N}@{StaffDomain}";
        await IdentitySeed.UserAsync(_database, email: email, id: id);
        await IdentitySeed.RoleAsync(_database, id, AppRoles.GeneralSecretariat);
        using var client = Factory.CreateClientFor(id, email, "aal2");
        using var response = await client.PostAsync(
            "/api/v1/time-grids",
            new StringContent(TimeGridBody(), Encoding.UTF8, "application/json"),
            TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return json.RootElement.GetProperty("id").GetString()!;
    }

    /// <summary>Inserts a building through the owner connection and returns its id.</summary>
    private async Task<string> NewBuildingAsync()
    {
        var id = Guid.CreateVersion7();
        await IdentitySeed.ExecAsync(
            _database,
            "INSERT INTO genesis.building (id, code, name) VALUES ($1, $2, 'Matrix building')",
            id,
            "T" + id.ToString("N")[^12..].ToUpperInvariant());
        return id.ToString();
    }

    /// <summary>Inserts a room in a new building through the owner connection and returns its id.</summary>
    private async Task<string> NewRoomAsync()
    {
        var building = Guid.Parse(await NewBuildingAsync());
        var id = Guid.CreateVersion7();
        await IdentitySeed.ExecAsync(
            _database,
            "INSERT INTO genesis.room (id, building_id, number, floor, capacity, room_type) VALUES ($1, $2, '1', 1, 30, 'seminar')",
            id,
            building);
        return id.ToString();
    }

    private static string TimeGridBody() =>
        $$$"""{"name":"Grid {{{Guid.CreateVersion7():N}}}","tickMinutes":10,"dayWindow":{"1":{"start":"08:30","end":"19:20"}},"startTimes":["08:30","10:00"]}""";

    private static string AcademicYearBody()
    {
        var year = NextYear();
        return string.Create(
            CultureInfo.InvariantCulture,
            $$"""{"label":"{{year}}-{{year + 1}}","startDate":"{{year}}-09-01","endDate":"{{year + 1}}-08-31"}""");
    }

    private async Task<string> SemesterBodyAsync()
    {
        var year = await NewYearAsync();
        var start = FirstMonday(year.Year);
        return string.Create(
            CultureInfo.InvariantCulture,
            $$"""{"academicYearId":"{{year.Id}}","number":1,"startDate":"{{start:yyyy-MM-dd}}","endDate":"{{start.AddDays(14 * 7 - 1):yyyy-MM-dd}}","vacations":[]}""");
    }

    private static string SemesterPatchBody((Guid Id, DateOnly Start, DateOnly End) semester) =>
        string.Create(CultureInfo.InvariantCulture, $$"""{"startDate":"{{semester.Start:yyyy-MM-dd}}"}""");

    private static string WeeksBody((Guid Id, DateOnly Start, DateOnly End) semester) =>
        "[" + string.Join(',', Enumerable.Range(0, 14).Select(n => string.Create(CultureInfo.InvariantCulture, $$"""{"monday":"{{semester.Start.AddDays(7 * n):yyyy-MM-dd}}"}"""))) + "]";

    private static string PhasesBody((Guid Id, DateOnly Start, DateOnly End) semester)
    {
        var day = semester.Start.AddDays(-200);
        var phases = Enumerable.Range(0, 6).Select(n =>
            string.Create(CultureInfo.InvariantCulture, $$"""{"phaseNo":{{n}},"startsOn":"{{day.AddDays(n * 10):yyyy-MM-dd}}","endsOn":"{{day.AddDays((n * 10) + 9):yyyy-MM-dd}}"}"""));
        return "[" + string.Join(',', phases) + "]";
    }

    private static string ExceptionBody((Guid Id, DateOnly Start, DateOnly End) semester) =>
        string.Create(CultureInfo.InvariantCulture, $$"""{"day":"{{semester.Start.AddDays(3):yyyy-MM-dd}}","kind":"holiday","note":"Holiday"}""");

    private string InviteBody() =>
        $$"""{"rows":[{"email":"t{{Guid.CreateVersion7():N}}@{{StaffDomain}}","role":"teacher","facultyId":"{{Scenario.F1}}","programId":null}]}""";

    private async Task<string> InstitutionBodyAsync()
    {
        await using var connection = await _database.OpenAsync(DatabaseRoles.Migrator);
        await using var command = new NpgsqlCommand(
            "SELECT name, short_name, allowed_email_domains, student_email_domains FROM genesis.institution LIMIT 1",
            connection);
        await using var reader = await command.ExecuteReaderAsync();
        await reader.ReadAsync();
        return JsonSerializer.Serialize(new
        {
            name = reader.GetString(0),
            shortName = reader.GetString(1),
            logoUrl = (string?)null,
            allowedEmailDomains = reader.GetFieldValue<string[]>(2),
            studentEmailDomains = reader.GetFieldValue<string[]>(3),
        });
    }

    private async Task<(Guid Id, DateOnly Start, DateOnly End)> SemesterOfAsync(CaseContext context) =>
        await SemesterDatesAsync(Guid.Parse(await ValueAsync("semester", context)));

    private async Task<(Guid Id, DateOnly Start, DateOnly End)> SemesterDatesAsync(Guid semester)
    {
        await using var connection = await _database.OpenAsync(DatabaseRoles.Migrator);
        await using var command = new NpgsqlCommand("SELECT start_date, end_date FROM genesis.semester WHERE id = $1", connection);
        command.Parameters.Add(new NpgsqlParameter { Value = semester });
        await using var reader = await command.ExecuteReaderAsync();
        await reader.ReadAsync();
        return (semester, DateOnly.FromDateTime(reader.GetDateTime(0)), DateOnly.FromDateTime(reader.GetDateTime(1)));
    }

    private async Task<(Guid Id, int Year)> NewYearAsync()
    {
        var year = NextYear();
        var id = Guid.CreateVersion7();
        await IdentitySeed.ExecAsync(
            _database,
            "INSERT INTO genesis.academic_year (id, label, start_date, end_date) VALUES ($1, $2, $3, $4)",
            id,
            string.Create(CultureInfo.InvariantCulture, $"{year}-{year + 1}"),
            new DateOnly(year, 9, 1),
            new DateOnly(year + 1, 8, 31));
        return (id, year);
    }

    /// <summary>A planning semester of 14 weeks in a year of its own, so no two cases overlap.</summary>
    private async Task<(Guid Id, DateOnly Start, DateOnly End)> NewSemesterAsync()
    {
        var year = await NewYearAsync();
        var start = FirstMonday(year.Year);
        var end = start.AddDays((14 * 7) - 1);
        var id = Guid.CreateVersion7();
        await IdentitySeed.ExecAsync(
            _database,
            "INSERT INTO genesis.semester (id, academic_year_id, number, start_date, end_date, status) VALUES ($1, $2, 1, $3, $4, 'planning')",
            id,
            year.Id,
            start,
            end);
        await IdentitySeed.ExecAsync(
            _database,
            "INSERT INTO genesis.teaching_week (semester_id, week_no, monday) SELECT $1, n, $2::date + (n - 1) * 7 FROM generate_series(1, 14) AS n",
            id,
            start);
        await IdentitySeed.ExecAsync(
            _database,
            "INSERT INTO genesis.delivery_period (id, semester_id, code, label, first_week, last_week, week_mask, is_default) VALUES ($1, $2, 'M1', 'Module one', 1, 7, 127, true)",
            Guid.CreateVersion7(),
            id);
        return (id, start, end);
    }

    private static DateOnly FirstMonday(int year)
    {
        var day = new DateOnly(year, 9, 20);
        while (day.DayOfWeek != DayOfWeek.Monday)
        {
            day = day.AddDays(1);
        }

        return day;
    }

    private async Task<string> SharedSemesterAsync()
    {
        await _sharedSemesterGate.WaitAsync();
        try
        {
            return _sharedSemester ??= (await NewSemesterAsync()).Id.ToString();
        }
        finally
        {
            _sharedSemesterGate.Release();
        }
    }

    private static int NextYear()
    {
        var year = FirstYear + Interlocked.Increment(ref _sequence);
        return year > LastYear ? throw new InvalidOperationException("The matrix ran out of calendar years.") : year;
    }

    [GeneratedRegex(@"\{([a-zA-Z][A-Za-z0-9_.]*)\}")]
    private static partial Regex Token();

    [GeneratedRegex("^[a-z_]+$")]
    private static partial Regex TableName();

    private sealed class CaseContext(MatrixCase matrixCase, Guid callerId, bool changesData)
    {
        public MatrixCase Case { get; } = matrixCase;

        public Guid CallerId { get; } = callerId;

        /// <summary>Whether the request is an allowed write, which must not share its targets with another case.</summary>
        public bool ChangesData { get; } = changesData;

        public Dictionary<string, string> Values { get; } = new(StringComparer.Ordinal);
    }
}
