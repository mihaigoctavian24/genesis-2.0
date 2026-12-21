namespace Genesis.Api.Modules.Calendar.Domain;

/// <summary>The values of <c>semester.status</c> (check constraint <c>semester_status_ck</c>).</summary>
internal static class SemesterStatus
{
    public const string Setup = "setup";

    public const string Planning = "planning";

    public const string Teaching = "teaching";

    public const string Archived = "archived";
}
