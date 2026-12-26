namespace FactoryMind.Infrastructure.Identity;

internal sealed class PrivilegeChange
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid ActorId { get; init; }
    public Guid TargetId { get; init; }
    public DateTimeOffset At { get; init; } = DateTimeOffset.UtcNow;
    public required string Action { get; init; }
    public required string Before { get; init; }
    public required string After { get; init; }
}
