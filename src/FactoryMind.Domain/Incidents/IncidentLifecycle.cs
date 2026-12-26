namespace FactoryMind.Domain.Incidents;

public enum IncidentStatus
{
    REPORTED, TRIAGED, LINKED_TO_WORK_ORDER, RESOLVED, CLOSED, REJECTED, DUPLICATE
}

public static class IncidentLifecycle
{
    public static bool Open(IncidentStatus status) => status is IncidentStatus.REPORTED or IncidentStatus.TRIAGED;

    public static IncidentStatus? ReservedWorkOrderStep(IncidentStatus from) => from switch
    {
        IncidentStatus.TRIAGED => IncidentStatus.LINKED_TO_WORK_ORDER,
        IncidentStatus.LINKED_TO_WORK_ORDER => IncidentStatus.RESOLVED,
        IncidentStatus.RESOLVED => IncidentStatus.CLOSED,
        _ => null
    };

    // Only manual decisions are exposed. Work-order events need a future verified integration.
    public static bool AllowsManual(IncidentStatus from, IncidentStatus to) => to switch
    {
        IncidentStatus.TRIAGED => from == IncidentStatus.REPORTED,
        IncidentStatus.REJECTED or IncidentStatus.DUPLICATE => Open(from),
        _ => false
    };
}
