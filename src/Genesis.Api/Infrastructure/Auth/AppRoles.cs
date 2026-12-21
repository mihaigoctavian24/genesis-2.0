namespace Genesis.Api.Infrastructure.Auth;

/// <summary>Role codes as stored in <c>role_assignment</c>.</summary>
public static class AppRoles
{
    public const string Admin = "admin";

    public const string GeneralSecretariat = "general_secretariat";

    public const string FacultySecretariat = "faculty_secretariat";

    public const string DeanOffice = "dean_office";

    public const string Teacher = "teacher";

    public const string Student = "student";

    /// <summary>Every role code, in the order of the role matrix.</summary>
    public static IReadOnlyList<string> All { get; } = [Admin, GeneralSecretariat, FacultySecretariat, DeanOffice, Teacher, Student];

    /// <summary>The roles whose holders must sign in with a second factor.</summary>
    public static IReadOnlyList<string> ElevatedByMfa { get; } = [Admin, GeneralSecretariat];
}
