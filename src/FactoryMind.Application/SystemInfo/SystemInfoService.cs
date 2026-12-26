namespace FactoryMind.Application.SystemInfo;

public sealed record SystemInfoResponse(string Name);

public sealed class SystemInfoService
{
    public SystemInfoResponse GetInfo() => new("FactoryMind");
}
