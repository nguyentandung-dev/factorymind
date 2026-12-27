namespace FactoryMind.Domain.SpareParts;

public static class Inventory
{
    public const decimal Maximum = 999_999_999m;
    public static bool Quantity(decimal value) => value >= 0 && value <= Maximum && value == decimal.Round(value, 3);
    public static bool Price(decimal value) => value >= 0 && value <= Maximum && value == decimal.Round(value, 4);

    public static decimal? Balance(decimal current, decimal delta)
    {
        var next = current + delta;
        return Quantity(next) ? next : null;
    }

    // Keep all seven fractional digits of a quantity × price. Round time only once per interval.
    public static decimal Labor(TimeSpan duration, decimal hourlyRate) =>
        decimal.Round(duration.Ticks * hourlyRate / TimeSpan.TicksPerHour, 7, MidpointRounding.ToEven);
}
