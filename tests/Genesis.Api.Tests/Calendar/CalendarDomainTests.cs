using Genesis.Api.Infrastructure.Persistence.Auditing;
using Genesis.Api.Modules.Calendar.Domain;
using Genesis.Scheduling.Model;

namespace Genesis.Api.Tests.Calendar;

public sealed class CalendarDomainTests
{
    private static readonly Guid SemesterId = Guid.CreateVersion7();

    [Fact]
    public void SettingAContiguousRangeSetsTheMaskAndBothEnds()
    {
        var period = new DeliveryPeriod(SemesterId, "M1", "Modulul 1", WeekMask.Range(1, 7), isDefault: true);

        period.WeekMask.Bits.Should().Be(0x007F);
        period.FirstWeek.Should().Be(1);
        period.LastWeek.Should().Be(7);
    }

    [Fact]
    public void SettingScatteredWeeksDerivesFirstAndLastFromTheMask()
    {
        var period = new DeliveryPeriod(SemesterId, "DR4", "DR anul IV", WeekMask.Range(1, 11));

        period.SetWeeks(WeekMask.FromWeeks([2, 5, 9]));

        period.FirstWeek.Should().Be(2);
        period.LastWeek.Should().Be(9);
        period.WeekMask.Weeks().Should().Equal(2, 5, 9);
    }

    [Fact]
    public void AnEmptyMaskIsRefusedAndLeavesThePeriodUnchanged()
    {
        var period = new DeliveryPeriod(SemesterId, "FULL", "Semestru întreg", WeekMask.Range(1, 14));

        var act = () => period.SetWeeks(WeekMask.Empty);

        act.Should().Throw<ArgumentException>();
        period.WeekMask.Bits.Should().Be(0x3FFF);
        period.FirstWeek.Should().Be(1);
        period.LastWeek.Should().Be(14);
    }

    [Theory]
    [InlineData("full")]
    [InlineData("1M")]
    [InlineData("")]
    [InlineData("AAAAAAAAAAAAAAAAA")]
    public void APeriodCodeThatTheDatabaseWouldRefuseIsRefusedFirst(string code)
    {
        var act = () => new DeliveryPeriod(SemesterId, code, "x", WeekMask.Range(1, 2));

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void ANewSemesterStartsInSetupWithAVersion7Id()
    {
        var semester = new Semester(Guid.CreateVersion7(), 1, new DateOnly(2026, 9, 28), new DateOnly(2027, 1, 23));

        semester.Status.Should().Be(SemesterStatus.Setup);
        semester.Id.Version.Should().Be(7);
        semester.ArchivedAt.Should().BeNull();
    }

    [Theory]
    [InlineData("FULL", "Semestru întreg")]
    [InlineData("M1", "Modulul 1")]
    [InlineData("M2", "Modulul 2")]
    public void D22DefaultPeriodsCarryTheirCanonicalRomanianLabel(string code, string label) =>
        CanonicalLabels.Period(code).Should().Be(label);

    [Fact]
    public void D22TheSixPlanningPhasesHaveDistinctCanonicalNames()
    {
        var names = Enumerable.Range(0, 6).Select(CanonicalLabels.Phase).ToArray();

        names.Should().Equal("Calendar & săli", "Date", "Cuplaje și ancore", "Generare", "Publicare", "Exploatare");
        names.Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void D22AnUnknownPeriodCodeOrPhaseIsRefused()
    {
        ((Action)(() => CanonicalLabels.Period("M3"))).Should().Throw<ArgumentOutOfRangeException>();
        ((Action)(() => CanonicalLabels.Phase(6))).Should().Throw<ArgumentOutOfRangeException>();
        ((Action)(() => CanonicalLabels.Phase(-1))).Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void APlanningPhaseTakesItsNameFromTheCanonicalLabels()
    {
        var phase = new PlanningPhase(SemesterId, 3, new DateOnly(2027, 1, 4), new DateOnly(2027, 1, 22));

        phase.Name.Should().Be("Generare");
    }

    [Fact]
    public void D28ExactlyTheSevenCalendarEntitiesAreAuditedAndTheSemesterStampsItsOwnId()
    {
        var audited = typeof(Semester).Assembly.GetTypes()
            .Where(t => t.Namespace == typeof(Semester).Namespace && t.GetCustomAttributes(typeof(AuditedAttribute), inherit: false).Length > 0)
            .ToArray();

        audited.Should().HaveCount(7);
        audited.Select(t => ((AuditedAttribute)t.GetCustomAttributes(typeof(AuditedAttribute), inherit: false)[0]).Category)
            .Should().BeEquivalentTo("academic_year", "semester", "teaching_week", "delivery_period", "calendar_exception", "planning_phase", "time_grid");
        ((AuditedAttribute)typeof(Semester).GetCustomAttributes(typeof(AuditedAttribute), inherit: false)[0]).SemesterKey.Should().Be("Id");
    }
}
