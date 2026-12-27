namespace FactoryMind.Domain.WorkOrders;

public enum OrderStatus { DRAFT, APPROVED, ASSIGNED, IN_PROGRESS, ON_HOLD, IN_REVIEW, REWORK, COMPLETED, CLOSED }

public static class CorrectiveLifecycle
{
    public static OrderStatus? Next(OrderStatus status, string action) => (status, action) switch
    {
        (OrderStatus.ASSIGNED or OrderStatus.REWORK, "start") => OrderStatus.IN_PROGRESS,
        (OrderStatus.IN_PROGRESS, "hold") => OrderStatus.ON_HOLD,
        (OrderStatus.ON_HOLD, "resume") => OrderStatus.IN_PROGRESS,
        (OrderStatus.IN_PROGRESS, "submit") => OrderStatus.IN_REVIEW,
        (OrderStatus.IN_REVIEW, "reject") => OrderStatus.REWORK,
        (OrderStatus.IN_REVIEW, "accept") => OrderStatus.COMPLETED,
        (OrderStatus.COMPLETED, "close") => OrderStatus.CLOSED,
        (OrderStatus.DRAFT or OrderStatus.APPROVED or OrderStatus.ASSIGNED, "add-check") => status,
        (OrderStatus.IN_PROGRESS, "check" or "progress" or "note" or "labor" or "downtime" or "remove-time") => status,
        _ => null
    };

    public static bool CanApprove(OrderStatus status) => status == OrderStatus.DRAFT;
    public static bool CanAssign(OrderStatus status, Guid? current, Guid next) =>
        status is OrderStatus.APPROVED or OrderStatus.ASSIGNED && next != Guid.Empty && next != current;
}
