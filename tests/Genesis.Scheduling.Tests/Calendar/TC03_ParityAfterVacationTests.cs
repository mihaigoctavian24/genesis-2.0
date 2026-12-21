using Genesis.Scheduling.Calendar;
using Genesis.Scheduling.Model;

namespace Genesis.Scheduling.Tests.Calendar;

public sealed class TC03_ParityAfterVacationTests
{
    [Fact]
    public void TC_03_week_8_after_a_one_week_vacation_is_even_by_week_number_not_by_iso_week()
    {
        var result = WeekProposal.Propose(
            new DateOnly(2026, 9, 28),
            new DateOnly(2027, 1, 30),
            [new DateRange(new DateOnly(2026, 11, 16), new DateOnly(2026, 11, 20)), new DateRange(new DateOnly(2026, 12, 21), new DateOnly(2027, 1, 10))]);

        result.Weeks.Should().HaveCount(14);
        result.Weeks[6].Monday.Should().Be(new DateOnly(2026, 11, 9));
        result.Weeks[7].Monday.Should().Be(new DateOnly(2026, 11, 23));
        result.Weeks[7].WeekNo.Should().Be(8);

        WeekMask.Even(result.Weeks.Length).Contains(result.Weeks[7].WeekNo).Should().BeTrue();
        WeekMask.Odd(result.Weeks.Length).Contains(result.Weeks[6].WeekNo).Should().BeTrue();
        WeekMask.Even(14).Bits.Should().Be(0x2AAAUL);
    }
}
