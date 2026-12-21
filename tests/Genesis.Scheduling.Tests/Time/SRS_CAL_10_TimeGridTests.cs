using Genesis.Scheduling.Time;

namespace Genesis.Scheduling.Tests.Time;

public sealed class SRS_CAL_10_TimeGridTests
{
    private const int Eighty = 80;

    private static TimeOnly T(int hour, int minute) => new(hour, minute);

    private static Dictionary<int, DayWindow> Days(DayWindow window, params int[] days) => days.ToDictionary(day => day, _ => window);

    private static TimeGrid Valid(int tick, IReadOnlyDictionary<int, DayWindow> windows, params TimeOnly[] starts)
    {
        var result = TimeGrid.Create(tick, windows, starts);
        result.Errors.Should().BeEmpty();
        return result.Grid!;
    }

    private static TimeGrid Licence() => Valid(
        10,
        Days(new DayWindow(T(8, 30), T(19, 20)), 1, 2, 3, 4, 5),
        T(8, 30), T(10, 0), T(11, 30), T(13, 30), T(15, 0), T(16, 30), T(18, 0));

    private static TimeGrid ReducedAttendance() => Valid(
        10,
        Days(new DayWindow(T(9, 0), T(17, 50)), 6, 7),
        T(9, 0), T(10, 30), T(12, 0), T(13, 30), T(15, 0), T(16, 30));

    [Fact]
    public void SRS_CAL_10_licence_grid_accepts_the_first_slot() => Licence().CanStart(1, T(8, 30), Eighty).Should().BeTrue();

    [Fact]
    public void SRS_CAL_10_licence_grid_refuses_09_00_which_is_not_a_declared_start() => Licence().CanStart(1, T(9, 0), Eighty).Should().BeFalse();

    [Fact]
    public void SRS_CAL_10_licence_grid_accepts_a_session_ending_exactly_at_the_window_end() => Licence().CanStart(1, T(18, 0), Eighty).Should().BeTrue();

    [Fact]
    public void SRS_CAL_10_licence_grid_refuses_a_session_that_overruns_the_window()
    {
        Licence().CanStart(1, T(18, 0), Eighty + 10).Should().BeFalse();
        Licence().CanStart(1, T(18, 0), Eighty + 1).Should().BeFalse();
    }

    [Fact]
    public void SRS_CAL_10_licence_grid_refuses_an_undeclared_weekend_day()
    {
        Licence().CanStart(6, T(8, 30), Eighty).Should().BeFalse();
        Licence().CanStart(7, T(8, 30), Eighty).Should().BeFalse();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(8)]
    public void SRS_CAL_10_a_day_outside_1_to_7_is_never_startable(int day) => Licence().CanStart(day, T(8, 30), Eighty).Should().BeFalse();

    [Fact]
    public void SRS_CAL_10_reduced_attendance_grid_accepts_saturday_16_30_and_refuses_monday()
    {
        var grid = ReducedAttendance();
        grid.CanStart(6, T(16, 30), Eighty).Should().BeTrue();
        grid.CanStart(7, T(9, 0), Eighty).Should().BeTrue();
        grid.CanStart(1, T(9, 0), Eighty).Should().BeFalse();
    }

    [Fact]
    public void SRS_CAL_10_master_evening_grid_is_valid_and_19_30_fits()
    {
        var grid = Valid(10, Days(new DayWindow(T(16, 30), T(20, 50)), 1, 2, 3, 4, 5), T(16, 30), T(18, 0), T(19, 30));
        grid.CanStart(3, T(19, 30), Eighty).Should().BeTrue();
        grid.CanStart(3, T(19, 30), Eighty + 10).Should().BeFalse();
    }

    [Fact]
    public void SRS_CAL_10_empty_start_list_accepts_any_tick_aligned_start_that_fits()
    {
        var grid = Valid(10, Days(new DayWindow(T(8, 30), T(19, 20)), 1));
        grid.CanStart(1, T(9, 40), Eighty).Should().BeTrue();
        grid.CanStart(1, T(8, 35), Eighty).Should().BeFalse();
        grid.CanStart(1, T(8, 0), Eighty).Should().BeFalse();
        grid.CanStart(1, T(18, 10), Eighty).Should().BeFalse();
    }

    [Fact]
    public void SRS_CAL_10_a_zero_or_negative_duration_is_refused()
    {
        Licence().CanStart(1, T(8, 30), 0).Should().BeFalse();
        Licence().CanStart(1, T(8, 30), -80).Should().BeFalse();
    }

    [Theory]
    [InlineData(int.MaxValue)]
    [InlineData(int.MaxValue - 500)]
    [InlineData(1441)]
    public void SRS_CAL_10_a_duration_longer_than_a_day_is_refused_without_overflow(int duration)
    {
        Licence().CanStart(1, T(10, 0), duration).Should().BeFalse();
        Valid(5, Days(new DayWindow(T(0, 0), T(23, 55)), 1)).CanStart(1, T(23, 50), duration).Should().BeFalse();
    }

    private static string[] Errors(int tick, IReadOnlyDictionary<int, DayWindow> windows, params TimeOnly[] starts)
    {
        var result = TimeGrid.Create(tick, windows, starts);
        result.IsValid.Should().BeFalse();
        result.Grid.Should().BeNull();
        return [.. result.Errors];
    }

    private static Dictionary<int, DayWindow> Weekdays() => Days(new DayWindow(T(8, 30), T(19, 20)), 1, 2, 3, 4, 5);

    [Fact]
    public void SRS_CAL_10_create_refuses_tick_7() =>
        Errors(7, Weekdays(), T(8, 30)).Should().Contain(error => error.StartsWith("tickMinutes:", StringComparison.Ordinal));

    [Theory]
    [InlineData(0)]
    [InlineData(8)]
    public void SRS_CAL_10_create_refuses_a_day_key_outside_1_to_7(int day) =>
        Errors(10, Days(new DayWindow(T(8, 30), T(19, 20)), day)).Should().ContainSingle(error => error.StartsWith($"dayWindow[{day}]:", StringComparison.Ordinal));

    [Fact]
    public void SRS_CAL_10_create_refuses_a_window_whose_start_is_not_before_its_end() =>
        Errors(10, Days(new DayWindow(T(19, 20), T(8, 30)), 1))
            .Should().ContainSingle(error => error.Contains("is not before end", StringComparison.Ordinal));

    [Fact]
    public void SRS_CAL_10_create_refuses_window_bounds_with_seconds()
    {
        Errors(10, Days(new DayWindow(new TimeOnly(8, 0, 30), T(12, 0)), 1))
            .Should().ContainSingle().Which.Should().StartWith("dayWindow[1]:").And.Contain("whole minutes");
        Errors(10, Days(new DayWindow(T(8, 0), new TimeOnly(8, 0, 30)), 2))
            .Should().ContainSingle().Which.Should().StartWith("dayWindow[2]:").And.Contain("whole minutes");
    }

    [Fact]
    public void SRS_CAL_10_create_refuses_a_duplicate_start_time() =>
        Errors(10, Weekdays(), T(8, 30), T(10, 0), T(10, 0))
            .Should().ContainSingle().Which.Should().Be("startTimes[2]: 10:00 is a duplicate");

    [Fact]
    public void SRS_CAL_10_create_refuses_a_start_not_aligned_to_the_tick() =>
        Errors(10, Weekdays(), T(8, 30), T(9, 5), T(11, 30))
            .Should().ContainSingle().Which.Should().Be("startTimes[1]: 09:05 is not aligned to the 10-minute tick");

    [Fact]
    public void SRS_CAL_10_create_refuses_a_start_outside_every_window() =>
        Errors(10, Weekdays(), T(8, 30), T(7, 0))
            .Should().ContainSingle().Which.Should().Be("startTimes[1]: 07:00 is outside every day window");

    [Fact]
    public void SRS_CAL_10_create_refuses_more_than_288_start_times()
    {
        var starts = Enumerable.Range(0, 289).Select(i => TimeOnly.MinValue.AddMinutes(i * 5)).ToArray();
        Errors(5, Days(new DayWindow(T(0, 0), T(23, 59)), 1), starts)
            .Should().ContainSingle(error => error.StartsWith("startTimes:", StringComparison.Ordinal) && error.Contains("289", StringComparison.Ordinal));
    }

    [Fact]
    public void SRS_CAL_10_create_accepts_exactly_288_start_times_on_a_5_minute_grid()
    {
        var starts = Enumerable.Range(0, 288).Select(i => TimeOnly.MinValue.AddMinutes(i * 5)).ToArray();
        Valid(5, Days(new DayWindow(T(0, 0), T(23, 59)), 1), starts).StartTimes.Should().HaveCount(288);
    }

    [Fact]
    public void SRS_CAL_10_create_refuses_an_empty_day_set() =>
        Errors(10, new Dictionary<int, DayWindow>()).Should().ContainSingle(error => error.StartsWith("dayWindow:", StringComparison.Ordinal));

    [Fact]
    public void SRS_CAL_10_every_error_has_a_distinct_message()
    {
        var result = TimeGrid.Create(7, Days(new DayWindow(T(19, 0), T(8, 0)), 0), [T(9, 5), T(9, 5)]);
        result.Errors.Should().OnlyHaveUniqueItems();
        result.Errors.Length.Should().BeGreaterThan(3);
    }
}
