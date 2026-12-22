using Genesis.Scheduling.Rules;

namespace Genesis.Scheduling.Tests.Rules;

internal static class RuleTestSupport
{
    public static readonly Guid FacultyA = new("aaaaaaaa-0000-0000-0000-000000000001");
    public static readonly Guid FacultyB = new("bbbbbbbb-0000-0000-0000-000000000002");
    public static readonly Guid Target = new("cccccccc-0000-0000-0000-000000000003");

    public static Guid Id(int n) => new(n, 0, 0, [0, 0, 0, 0, 0, 0, 0, 1]);

    public static RuleInput Rule(int n, Guid faculty, RuleParameters parameters, RuleStrength strength = RuleStrength.Hard, string kind = "teacher") =>
        new(Id(n), faculty, kind, Target, strength, parameters);

    public static int Minute(int hour, int minute = 0) => (hour * 60) + minute;
}
