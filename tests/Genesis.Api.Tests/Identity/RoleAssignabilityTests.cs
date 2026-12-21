using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Modules.Identity.Application;
using Genesis.Contracts.Identity;

namespace Genesis.Api.Tests.Identity;

/// <summary>SRS-IAM-02, SRS-IAM-04 and TH-43: the table of who may grant which role (P12.8), role by role and scope by scope.</summary>
public sealed class RoleAssignabilityTests
{
    private static readonly Guid OwnFaculty = Guid.Parse("00000000-0000-0000-0000-0000000000f1");
    private static readonly Guid OtherFaculty = Guid.Parse("00000000-0000-0000-0000-0000000000f2");

    private static RoleGrantDto Grant(string role, Guid? faculty) => new(role, faculty, null);

    public static TheoryData<string, string, bool> Table() => new()
    {
        // inviter, target, allowed (the target carries the caller's own faculty where a scope is needed)
        { AppRoles.Admin, AppRoles.Admin, true },
        { AppRoles.Admin, AppRoles.GeneralSecretariat, true },
        { AppRoles.Admin, AppRoles.FacultySecretariat, true },
        { AppRoles.Admin, AppRoles.DeanOffice, true },
        { AppRoles.Admin, AppRoles.Teacher, true },
        { AppRoles.Admin, AppRoles.Student, true },
        { AppRoles.GeneralSecretariat, AppRoles.Admin, false },
        { AppRoles.GeneralSecretariat, AppRoles.GeneralSecretariat, false },
        { AppRoles.GeneralSecretariat, AppRoles.FacultySecretariat, true },
        { AppRoles.GeneralSecretariat, AppRoles.DeanOffice, true },
        { AppRoles.GeneralSecretariat, AppRoles.Teacher, true },
        { AppRoles.GeneralSecretariat, AppRoles.Student, true },
        { AppRoles.FacultySecretariat, AppRoles.Admin, false },
        { AppRoles.FacultySecretariat, AppRoles.GeneralSecretariat, false },
        { AppRoles.FacultySecretariat, AppRoles.FacultySecretariat, false },
        { AppRoles.FacultySecretariat, AppRoles.DeanOffice, false },
        { AppRoles.FacultySecretariat, AppRoles.Teacher, true },
        { AppRoles.FacultySecretariat, AppRoles.Student, false },
        { AppRoles.DeanOffice, AppRoles.Admin, false },
        { AppRoles.DeanOffice, AppRoles.GeneralSecretariat, false },
        { AppRoles.DeanOffice, AppRoles.FacultySecretariat, false },
        { AppRoles.DeanOffice, AppRoles.DeanOffice, false },
        { AppRoles.DeanOffice, AppRoles.Teacher, false },
        { AppRoles.DeanOffice, AppRoles.Student, false },
        { AppRoles.Teacher, AppRoles.Admin, false },
        { AppRoles.Teacher, AppRoles.GeneralSecretariat, false },
        { AppRoles.Teacher, AppRoles.FacultySecretariat, false },
        { AppRoles.Teacher, AppRoles.DeanOffice, false },
        { AppRoles.Teacher, AppRoles.Teacher, false },
        { AppRoles.Teacher, AppRoles.Student, false },
        { AppRoles.Student, AppRoles.Admin, false },
        { AppRoles.Student, AppRoles.GeneralSecretariat, false },
        { AppRoles.Student, AppRoles.FacultySecretariat, false },
        { AppRoles.Student, AppRoles.DeanOffice, false },
        { AppRoles.Student, AppRoles.Teacher, false },
        { AppRoles.Student, AppRoles.Student, false },
    };

    [Theory]
    [MemberData(nameof(Table))]
    public void TheTableOfWhoMayGrantWhichRoleHolds(string inviter, string target, bool allowed)
    {
        var faculties = inviter == AppRoles.FacultySecretariat ? new[] { OwnFaculty } : [];

        var refusal = RoleAssignability.Check([inviter], faculties, Grant(target, OwnFaculty));

        (refusal is null).Should().Be(allowed);
        if (!allowed)
        {
            refusal!.Code.Should().Be("identity.user.role_not_assignable");
            refusal.Status.Should().Be(403);
        }
    }

    [Fact]
    public void AFacultySecretariatMayGrantTeacherOnlyInAFacultyItHolds()
    {
        RoleAssignability.Check([AppRoles.FacultySecretariat], [OwnFaculty], Grant(AppRoles.Teacher, OwnFaculty)).Should().BeNull();
        RoleAssignability.Check([AppRoles.FacultySecretariat], [OwnFaculty], Grant(AppRoles.Teacher, OtherFaculty)).Should().NotBeNull();
        RoleAssignability.Check([AppRoles.FacultySecretariat], [OwnFaculty], Grant(AppRoles.Teacher, null)).Should().NotBeNull();
    }

    [Fact]
    public void ACallerWithSeveralRolesMayDoWhatAnyOneOfThemAllows()
    {
        RoleAssignability.Check([AppRoles.Teacher, AppRoles.GeneralSecretariat], [], Grant(AppRoles.DeanOffice, OwnFaculty)).Should().BeNull();
        RoleAssignability.Check([AppRoles.Student, AppRoles.GeneralSecretariat], [], Grant(AppRoles.Admin, null)).Should().NotBeNull();
        RoleAssignability.Check([AppRoles.FacultySecretariat, AppRoles.Teacher], [OwnFaculty], Grant(AppRoles.Teacher, OwnFaculty)).Should().BeNull();
    }

    [Fact]
    public void ACallerWithNoRolesMayGrantNothing()
    {
        RoleAssignability.Check([], [], Grant(AppRoles.Student, null)).Should().NotBeNull();
    }

    [Fact]
    public void OnlyTheElevatedRolesAreReportedAsElevated()
    {
        RoleAssignability.IsElevated([AppRoles.Admin]).Should().BeTrue();
        RoleAssignability.IsElevated([AppRoles.Teacher, AppRoles.GeneralSecretariat]).Should().BeTrue();
        RoleAssignability.IsElevated([AppRoles.FacultySecretariat, AppRoles.Student]).Should().BeFalse();
    }
}
