namespace FactoryMind.Domain.Assets;

public enum EquipmentStatus { Operational, Stopped, Maintenance, Retired }

public static class EquipmentLifecycle
{
    public static bool Allows(EquipmentStatus from, EquipmentStatus to) => from switch
    {
        EquipmentStatus.Operational => to == EquipmentStatus.Stopped,
        EquipmentStatus.Stopped => to is EquipmentStatus.Operational or EquipmentStatus.Maintenance or EquipmentStatus.Retired,
        EquipmentStatus.Maintenance => to is EquipmentStatus.Operational or EquipmentStatus.Stopped or EquipmentStatus.Retired,
        _ => false
    };
}
