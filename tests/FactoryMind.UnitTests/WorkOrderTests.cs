using FactoryMind.Domain.WorkOrders;
using Xunit;

namespace FactoryMind.UnitTests;

public class WorkOrderTests
{
    [Theory]
    [InlineData(OrderStatus.DRAFT, true, false)]
    [InlineData(OrderStatus.APPROVED, false, true)]
    [InlineData(OrderStatus.ASSIGNED, false, true)]
    public void OnlyDraftsCanBeApprovedAndAssignmentRequiresANewTechnician(OrderStatus state, bool approve, bool assign)
    {
        var previous = state == OrderStatus.ASSIGNED ? Guid.NewGuid() : (Guid?)null;
        Assert.Equal(approve, CorrectiveLifecycle.CanApprove(state));
        Assert.Equal(assign, CorrectiveLifecycle.CanAssign(state, previous, Guid.NewGuid()));
        Assert.False(CorrectiveLifecycle.CanAssign(state, previous, previous ?? Guid.Empty));
    }
}
