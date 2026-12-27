namespace FactoryMind.Infrastructure.Persistence;

internal sealed record AuditEntry(Guid Actor, Guid? Factory, string Entity, Guid EntityId, string Action)
{
    public long Id { get; init; }
    public DateTimeOffset At { get; init; } = DateTimeOffset.UtcNow;
}

internal sealed class Notice
{
    public long Id { get; init; }
    public Guid Recipient { get; init; }
    public Guid Factory { get; init; }
    public required string EventKey { get; init; }
    public required string Kind { get; init; }
    public Guid EntityId { get; init; }
    public DateTimeOffset At { get; init; }
    public bool Read { get; set; }
}
