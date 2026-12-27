using System.Text.Json.Serialization;

namespace FactoryMind.Application.Administration;

public sealed record Page<T>(T[] Items, int Total);
public sealed record Assignment(string Role, Guid? FactoryId);
public sealed record Account(Guid Id, string Username, string? Email, string? DisplayName, bool Disabled, Assignment[] Access);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record Profile(string DisplayName, string Email);
public sealed class NewAccount
{
    public required string Username { get; init; }
    public required string Password { get; init; }
    public required Profile Profile { get; init; }
    public required Assignment[] Access { get; init; }
}

public interface IUserDirectory
{
    Task<Account> Get(Guid id);
    Task<Page<Account>> List(string? query, int page, int size);
    Task<Guid> Create(Guid actor, NewAccount input);
    Task UpdateProfile(Guid actor, Profile profile);
    Task Assign(Guid actor, Guid target, Assignment[] access);
    Task Disable(Guid actor, Guid target);
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record UnitInput(string Code, string Name, bool Active);
public sealed class UnitInfo
{
    public Guid Id { get; init; }
    public required string Code { get; init; }
    public required string Name { get; init; }
    public bool Active { get; init; }
    public Guid? ParentId { get; init; }
}
public sealed record Scope(Guid UserId, bool Admin);
public sealed record Location(string Kind, Guid? FactoryId = null, Guid? AreaId = null, Guid Actor = default);
public interface IOrganization
{
    Task<Page<UnitInfo>> List(Scope caller, Location location, Guid? id, string? query, bool? active, int page, int size);
    Task<Guid> Save(Location location, Guid? id, UnitInput input);
    Task Delete(Location location, Guid id);
}

public sealed class ConflictException : Exception;
public sealed class AccessDeniedException : Exception;
