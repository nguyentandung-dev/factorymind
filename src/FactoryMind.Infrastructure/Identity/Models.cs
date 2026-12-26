using FactoryMind.Infrastructure.Organization;

namespace FactoryMind.Infrastructure.Identity;

public sealed class LoginSession
{
    public Guid Id { get; init; }
    public Guid UserId { get; init; }
    public required string SecurityStamp { get; init; }
    public DateTimeOffset ExpiresAt { get; init; }
    public DateTimeOffset? RevokedAt { get; set; }
}

internal sealed class RefreshGrant
{
    public required string Digest { get; init; }
    public Guid SessionId { get; init; }
    public bool Consumed { get; set; }
}

public sealed class Factory : IUnit
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string Code { get; set; } = Guid.NewGuid().ToString("N").ToUpperInvariant();
    public bool Active { get; set; } = true;
    public Guid CompanyId { get; init; } = Company.Root;
    internal Company Company { get; init; } = null!;
}

internal sealed class FactoryGrant
{
    public Guid UserId { get; init; }
    public Guid FactoryId { get; init; }
    public Guid RoleId { get; init; }
}
