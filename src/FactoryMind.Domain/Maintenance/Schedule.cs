namespace FactoryMind.Domain.Maintenance;

public sealed record Schedule(DateOnly Start, string Frequency, int Interval, TimeZoneInfo Zone, int DueDays)
{
    public DateOnly LocalDay(DateTimeOffset instant) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, Zone).DateTime);

    // Always use the original anchor, including after a short month.
    public DateOnly OnOrAfter(DateOnly day)
    {
        if (day <= Start) return Start;
        if (Frequency == "Monthly")
        {
            int months = (day.Year - Start.Year) * 12 + day.Month - Start.Month;
            int offset = months / Interval * Interval;
            var candidate = Start.AddMonths(offset);
            return candidate < day ? Start.AddMonths(offset + Interval) : candidate;
        }
        int step = Frequency == "Weekly" ? 7 * Interval : Interval;
        return Start.AddDays((day.DayNumber - Start.DayNumber + step - 1) / step * step);
    }

    public DateTimeOffset Midnight(DateOnly day)
    {
        var local = day.ToDateTime(TimeOnly.MinValue);
        while (Zone.IsInvalidTime(local)) local = local.AddMinutes(1);
        // An ambiguous midnight begins at its first UTC occurrence.
        var offset = Zone.IsAmbiguousTime(local) ? Zone.GetAmbiguousTimeOffsets(local).Max() : Zone.GetUtcOffset(local);
        return new DateTimeOffset(local, offset).ToUniversalTime();
    }

    public DateTimeOffset Deadline(DateOnly day) => Midnight(day.AddDays(DueDays + 1)).AddTicks(-10);

    public static string Indicator(string status, DateTimeOffset due, DateTimeOffset now) =>
        status is "COMPLETED" or "CLOSED" or "CANCELLED" or "CANCELED" ? "Finished" :
        now > due ? "Overdue" : "Upcoming";
}
