using FactoryMind.Domain.Maintenance;
using Xunit;

namespace FactoryMind.UnitTests;

public class ScheduleTests
{
    [Fact]
    public void MonthlyRecurrenceClampsWithoutDrift()
    {
        var rule = new Schedule(new(2024, 1, 31), "Monthly", 1, TimeZoneInfo.Utc, 0);
        Assert.Equal(new DateOnly(2024, 2, 29), rule.OnOrAfter(new(2024, 2, 1)));
        Assert.Equal(new DateOnly(2024, 3, 31), rule.OnOrAfter(new(2024, 3, 1)));
        Assert.Equal(new DateOnly(2025, 2, 28), rule.OnOrAfter(new(2025, 2, 1)));
        Assert.Equal(new DateOnly(2024, 3, 31), (rule with { Interval = 2 }).OnOrAfter(new(2024, 2, 1)));
    }

    [Fact]
    public void IntervalsAndDeadlinesFollowLocalCalendarAcrossDst()
    {
        var rule = new Schedule(new(2024, 3, 10), "Weekly", 2, TimeZoneInfo.FindSystemTimeZoneById("America/New_York"), 0);
        Assert.Equal(new DateOnly(2024, 3, 24), rule.OnOrAfter(new(2024, 3, 11)));
        Assert.Equal(new DateOnly(2024, 3, 12), (rule with { Frequency = "Daily" }).OnOrAfter(new(2024, 3, 11)));
        Assert.Equal(TimeSpan.FromHours(23), rule.Deadline(rule.Start).AddTicks(10) - rule.Midnight(rule.Start));
        Assert.Equal(TimeSpan.FromHours(25), rule.Deadline(new(2024, 11, 3)).AddTicks(10) - rule.Midnight(new(2024, 11, 3)));
    }

    [Fact]
    public void DeadlineIsInclusiveAndTerminalWorkIsNeverOverdue()
    {
        var due = DateTimeOffset.UnixEpoch;
        Assert.Equal("Upcoming", Schedule.Indicator("DRAFT", due, due));
        Assert.Equal("Overdue", Schedule.Indicator("IN_PROGRESS", due, due.AddTicks(1)));
        foreach (var status in new[] { "COMPLETED", "CLOSED", "CANCELLED", "CANCELED" })
            Assert.Equal("Finished", Schedule.Indicator(status, due, due.AddDays(1)));
    }
}
