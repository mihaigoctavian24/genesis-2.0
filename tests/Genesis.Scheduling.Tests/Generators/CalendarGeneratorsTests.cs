namespace Genesis.Scheduling.Tests.Generators;

public sealed class CalendarGeneratorsTests
{
    private const int Samples = 500;

    [Fact]
    public void Semesters_are_ordered_and_include_weekend_starts_and_vacations()
    {
        var semesters = FsCheck.Fluent.Gen.Sample(CalendarGenerators.Semesters, Samples);
        semesters.Should().OnlyContain(s => s.Start <= s.End);
        semesters.Should().Contain(s => s.Start.DayOfWeek == DayOfWeek.Saturday);
        semesters.Should().Contain(s => s.Start.DayOfWeek == DayOfWeek.Sunday);
        semesters.Should().Contain(s => s.End.DayOfWeek == DayOfWeek.Saturday);
        semesters.Should().Contain(s => s.Vacations.Any(v => v.First < s.Start));
        semesters.Should().Contain(s => s.Vacations.IsEmpty);
    }

    [Fact]
    public void Shrinking_keeps_the_semester_ordered()
    {
        foreach (var s in FsCheck.Fluent.Gen.Sample(CalendarGenerators.Semesters, 100))
        {
            CalendarGenerators.Shrink(s).Should().OnlyContain(x => x.Start <= x.End);
        }
    }
}
