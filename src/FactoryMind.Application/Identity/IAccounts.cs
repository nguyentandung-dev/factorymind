namespace FactoryMind.Application.Identity;

public static class Permissions
{
    public static IReadOnlyList<string> Roles { get; } =
        Array.AsReadOnly(new[] { "Admin", "Manager", "Supervisor", "Technician", "Operator" });

    public static IReadOnlyDictionary<string, string> RequiredRole { get; } =
        new Dictionary<string, string>
        {
            ["reports.read"] = "Manager",
            ["incidents.triage"] = "Supervisor",
            ["workorders.create"] = "Supervisor",
            ["workorders.approve"] = "Supervisor",
            ["workorders.assign"] = "Supervisor",
            ["workorders.accept"] = "Supervisor",
            ["workorders.execute-assigned"] = "Technician",
            ["documents.read"] = "Technician",
            ["incidents.report"] = "Operator",
            ["incidents.track-own"] = "Operator"
        }.AsReadOnly();
}

public sealed record FactoryInfo(Guid Id, string Name);
public sealed record SessionIdentity(Guid UserId, Guid SessionId, string[] Roles);
public sealed class SessionIssue(SessionIdentity identity, string refresh, DateTimeOffset expiry)
{
    public SessionIdentity Identity => identity;
    public string Refresh => refresh;
    public DateTimeOffset Expiry => expiry;
}

public interface IAccounts
{
    Task<bool> ProvisionAsync(string name, string password, string role, Guid? factoryId);
    Task<SessionIssue?> LoginAsync(string name, string password);
    Task<SessionIssue?> RotateAsync(string refresh);
    Task<SessionIdentity?> AuthenticateAsync(Guid userId, Guid sessionId);
    Task RevokeAsync(Guid userId, Guid sessionId);
    Task LogoutAsync(string refresh);
    Task<FactoryInfo[]> FactoriesAsync(Guid userId, Guid? factoryId = null, string? role = null);
}
