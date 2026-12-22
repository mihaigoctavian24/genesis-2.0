using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Academic.Public;
using Genesis.Api.Modules.Calendar.Public;
using Genesis.Api.Modules.Exchange.Readers;
using Genesis.Api.Modules.Exchange.Templates;
using Genesis.Api.Modules.Identity.Public;
using Genesis.Contracts.Identity;

namespace Genesis.Api.Modules.Exchange.Application.Handlers;

/// <summary>
/// The <c>users</c> import, for the general secretariat and the administrator: a row is a person, identified by the e-mail address
/// without regard to case. A staff row becomes an invitation through <see cref="IInvitationIssuer"/>, with the checks of
/// <c>POST /users/invitations</c> (the institution's e-mail domains, the role-assignability table, no staff role on the student
/// domain) and without sending any e-mail. An address that already holds the row's role, or already has an identical pending
/// invitation, is unchanged; an address that has other roles is an error, because roles of an existing account are changed in
/// the users administration. A student row has nothing to invite: the account appears at the student's first sign-in. With a group it
/// links the student to that group through <see cref="IStudentMembershipLinker"/> (the administrator only, as on the group's student list), at once when the account exists and pending
/// otherwise; the group is found by faculty, programme and code in the academic year of the semester sent with the upload. The
/// name column is required but not stored: an account takes its name from the identity provider at the first sign-in.
/// </summary>
internal sealed class UserRowHandler(
    IInvitationIssuer invitations,
    IStudentMembershipLinker linker,
    ICurriculumService curriculum,
    IGroupHierarchy groups,
    ISemesterService semesters) : IRowHandler
{
    public string Kind => ImportKinds.Users;

    public string NaturalKey(ImportRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row["email"]?.Trim().ToLowerInvariant() ?? string.Empty;
    }

    public IEnumerable<string> DependsOn(ImportRow row) => [];

    public async Task<RowOutcome> ApplyAsync(IUnitOfWorkScope scope, ImportRow row, ImportContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(context);

        var issues = new List<RowIssue>();
        var email = CellParsing.Required(row, "email", issues)?.Trim().ToLowerInvariant();
        CellParsing.Required(row, "full_name", issues);
        var role = CellParsing.Required(row, "role", issues)?.ToLowerInvariant();
        if (issues.Count > 0)
        {
            return RowOutcome.Error(issues);
        }

        if (!IsAddress(email!))
        {
            return RowOutcome.Error(new RowIssue("email", ImportSeverity.Error, ErrorCodes.ValidationFailed, $"'{email}' is not an e-mail address.", Value: email));
        }

        if (!AppRoles.All.Contains(role!, StringComparer.Ordinal))
        {
            return RowOutcome.Error(new RowIssue("role", ImportSeverity.Error, ErrorCodes.ValidationFailed, "Use one of the six role codes.", Value: role));
        }

        var state = context.State<RunState>();
        var facultyCode = row["faculty"]?.ToUpperInvariant();
        var programCode = row["program"];
        var groupCode = row["group"];

        FacultyInfo? faculty = null;
        if (facultyCode is not null)
        {
            if (!state.Faculties.TryGetValue(facultyCode, out faculty))
            {
                faculty = await curriculum.FindFacultyByCodeAsync(scope, facultyCode, ct);
                state.Faculties[facultyCode] = faculty;
            }

            if (faculty is null)
            {
                return RowOutcome.Error(Missing("faculty", $"The faculty '{facultyCode}' does not exist.", facultyCode));
            }
        }

        ProgramInfo? program = null;
        if (programCode is not null)
        {
            if (faculty is null)
            {
                return RowOutcome.Error(new RowIssue("faculty", ImportSeverity.Error, ErrorCodes.ValidationFailed, "A programme needs its faculty."));
            }

            var programKey = $"{faculty.Faculty.Id}/{programCode}";
            if (!state.Programs.TryGetValue(programKey, out program))
            {
                program = await curriculum.FindProgramByCodeAsync(scope, faculty.Faculty.Id, programCode, ct);
                state.Programs[programKey] = program;
            }

            if (program is null)
            {
                return RowOutcome.Error(Missing("program", $"The programme '{programCode}' does not exist in the faculty '{facultyCode}'.", programCode));
            }
        }

        return role == AppRoles.Student
            ? await StudentAsync(scope, email!, program, groupCode, context, ct)
            : await StaffAsync(scope, email!, role!, faculty, program, ct);
    }

    private async Task<RowOutcome> StaffAsync(IUnitOfWorkScope scope, string email, string role, FacultyInfo? faculty, ProgramInfo? program, CancellationToken ct)
    {
        if (role is AppRoles.FacultySecretariat or AppRoles.DeanOffice && faculty is null)
        {
            return RowOutcome.Error(new RowIssue("faculty", ImportSeverity.Error, ErrorCodes.ValidationFailed, "This role needs a faculty."));
        }

        var wanted = new RoleGrantDto(role, faculty?.Faculty.Id, program?.Program.Id);
        if (await invitations.FindByEmailAsync(scope, email, ct) is { } access)
        {
            if (access.UserId is { } user)
            {
                return access.Roles.Any(g => Same(g, wanted)) ? RowOutcome.Unchanged(user) : RowOutcome.Error(Conflict("The address has an account with other roles; change roles in the users administration."));
            }

            if (access.InvitationId is { } pending)
            {
                return access.InvitedAs.Any(g => Same(g, wanted)) ? RowOutcome.Unchanged(pending) : RowOutcome.Error(Conflict("The address has a pending invitation with other roles; revoke it first."));
            }
        }

        var outcome = await invitations.InviteAsync(scope, new InvitationRequest([new InvitationRow(email, role, wanted.FacultyId, wanted.ProgramId)]), ct);
        if (outcome is null)
        {
            return RowOutcome.Error(new RowIssue(null, ImportSeverity.Error, ErrorCodes.NotFound, "The institution is not set up."));
        }

        var result = outcome.Rows.Single();
        return result.Outcome switch
        {
            "created" => RowOutcome.Created(result.InvitationId!.Value, StaffColumns(email, role, faculty, program)),
            "refused" => RowOutcome.Error(Refusal(result.Code!, role)),
            "already_user" or "already_invited" => RowOutcome.Error(Conflict("The address has an account or a pending invitation that this row does not match.")),
            _ => RowOutcome.Error(Conflict("The address cannot be invited by this import.")),
        };
    }

    private async Task<RowOutcome> StudentAsync(IUnitOfWorkScope scope, string email, ProgramInfo? program, string? groupCode, ImportContext context, CancellationToken ct)
    {
        if (groupCode is null)
        {
            // The account of a student appears at the first sign-in; without a group the row has nothing to write.
            return new RowOutcome(RowClass.Unchanged, (await invitations.FindByEmailAsync(scope, email, ct))?.UserId, [], []);
        }

        // As on the group's student list: the secretariat of a faculty and the administrator change it, the general secretariat only reads.
        if (!scope.Context.Roles.Contains(AppRoles.Admin, StringComparer.Ordinal))
        {
            return RowOutcome.Error(new RowIssue("group", ImportSeverity.Error, ErrorCodes.Forbidden, "Only an administrator links students to groups through this import."));
        }

        if (program is null)
        {
            return RowOutcome.Error(new RowIssue("program", ImportSeverity.Error, ErrorCodes.ValidationFailed, "A group is found by its faculty and programme."));
        }

        if (context.SemesterId is not { } semesterId)
        {
            return RowOutcome.Error(new RowIssue(
                "group", ImportSeverity.Error, ErrorCodes.ValidationFailed, "Send the semester with the upload: it gives the academic year of the group."));
        }

        var state = context.State<RunState>();
        if (state.AcademicYearId is null)
        {
            var semester = await semesters.FindAsync(scope, semesterId, ct);
            if (semester is null)
            {
                return RowOutcome.Error(new RowIssue(null, ImportSeverity.Error, ErrorCodes.ExchangeImportReferenceNotFound, "The semester of the import does not exist.", Value: semesterId.ToString()));
            }

            state.AcademicYearId = semester.AcademicYearId;
        }

        var group = await groups.FindAsync(scope, program.Program.Id, state.AcademicYearId.Value, groupCode, ct);
        if (group is null)
        {
            return RowOutcome.Error(Missing("group", $"The group '{groupCode}' does not exist in the programme in the academic year of the semester.", groupCode));
        }

        var link = await linker.LinkByEmailAsync(scope, group.Group.Id, email, ct);
        var account = (await invitations.FindByEmailAsync(scope, email, ct))?.UserId;
        return link switch
        {
            LinkOutcome.Linked or LinkOutcome.Pending => new RowOutcome(RowClass.Created, account, [new ColumnChange("group", null, groupCode)], []),
            LinkOutcome.AlreadyLinked or LinkOutcome.AlreadyPending => new RowOutcome(RowClass.Unchanged, account, [], []),
            _ => RowOutcome.Error(new RowIssue(
                "email", ImportSeverity.Error, ErrorCodes.IdentityInvitationDomainNotAllowed, "Only student addresses of the institution can be linked to a group.", Value: email)),
        };
    }

    // The shape check of the invitation endpoint: exactly one at sign with text on both sides and no white space.
    private static bool IsAddress(string email)
    {
        var at = email.IndexOf('@', StringComparison.Ordinal);
        return at > 0 && at < email.Length - 1 && email.IndexOf('@', at + 1) < 0 && !email.Any(c => char.IsWhiteSpace(c) || char.IsControl(c));
    }

    private static bool Same(RoleGrantDto held, RoleGrantDto wanted) =>
        string.Equals(held.Role, wanted.Role, StringComparison.Ordinal) && held.FacultyId == wanted.FacultyId && held.ProgramId == wanted.ProgramId;

    private static RowIssue Missing(string column, string message, string value) =>
        new(column, ImportSeverity.Error, ErrorCodes.ExchangeImportReferenceNotFound, message, Value: value);

    private static RowIssue Conflict(string message) =>
        new("email", ImportSeverity.Error, ErrorCodes.ExchangeImportAccountConflict, message);

    // The column a refusal of the invitation port belongs to; the codes are those of the endpoint.
    private static RowIssue Refusal(string code, string role) => code switch
    {
        ErrorCodes.IdentityInvitationDomainNotAllowed => new RowIssue(
            "email", ImportSeverity.Error, code, "The address is not an allowed staff address of the institution; student addresses cannot hold staff roles."),
        ErrorCodes.IdentityUserRoleNotAssignable => new RowIssue("role", ImportSeverity.Error, code, "You may not assign this role in this scope.", Value: role),
        _ => new RowIssue(null, ImportSeverity.Error, code, "The address, the role, the faculty and the programme do not form a valid invitation."),
    };

    private static List<ColumnChange> StaffColumns(string email, string role, FacultyInfo? faculty, ProgramInfo? program)
    {
        var columns = new List<ColumnChange> { new("email", null, email), new("role", null, role) };
        if (faculty is not null)
        {
            columns.Add(new("faculty", null, faculty.Faculty.ShortCode));
        }

        if (program is not null)
        {
            columns.Add(new("program", null, program.Program.Code));
        }

        return columns;
    }

    /// <summary>What a run of the users import remembers between rows.</summary>
    private sealed class RunState
    {
        public Guid? AcademicYearId { get; set; }

        public Dictionary<string, FacultyInfo?> Faculties { get; } = new(StringComparer.Ordinal);

        public Dictionary<string, ProgramInfo?> Programs { get; } = new(StringComparer.Ordinal);
    }
}
