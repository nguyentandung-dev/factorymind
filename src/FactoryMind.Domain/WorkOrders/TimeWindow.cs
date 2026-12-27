namespace FactoryMind.Domain.WorkOrders;

public readonly record struct TimeWindow(DateTimeOffset Start, DateTimeOffset End)
{
    public bool Valid(DateTimeOffset now) => Start < End && End <= now && End - Start <= TimeSpan.FromDays(1);

    public static TimeSpan Union(IEnumerable<TimeWindow> intervals)
    {
        var total = TimeSpan.Zero;
        var covered = DateTimeOffset.MinValue;
        foreach (var period in intervals.OrderBy(i => i.Start))
        {
            if (period.End <= covered) continue;
            total += period.End - (period.Start > covered ? period.Start : covered);
            covered = period.End;
        }
        return total;
    }
}
