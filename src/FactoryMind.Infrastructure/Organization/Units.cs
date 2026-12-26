using FactoryMind.Infrastructure.Identity;

namespace FactoryMind.Infrastructure.Organization;

public interface IUnit
{
    Guid Id { get; }
    string Code { get; set; }
    string Name { get; set; }
    bool Active { get; set; }
}

internal sealed class Company : IUnit
{
    public static readonly Guid Root = Guid.Parse("00000000-0000-0000-0000-000000000100");
    public Guid Id { get; init; } = Root;
    public string Code { get; set; } = "HQ";
    public string Name { get; set; } = "Company";
    public bool Active { get; set; } = true;
}

internal sealed class Area : IUnit
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid FactoryId { get; init; }
    public Factory Factory { get; init; } = null!;
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public bool Active { get; set; } = true;
}

internal sealed class ProductionLine : IUnit
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid AreaId { get; init; }
    public Area Area { get; init; } = null!;
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public bool Active { get; set; } = true;
}
