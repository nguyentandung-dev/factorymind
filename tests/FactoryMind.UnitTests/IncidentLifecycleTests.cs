using FactoryMind.Domain.Incidents;
using Xunit;
using static FactoryMind.Domain.Incidents.IncidentStatus;

namespace FactoryMind.UnitTests;

public class IncidentLifecycleTests
{
    [Fact]
    public void WorkOrderStepsAreReservedInSequence()
    {
        Assert.Equal(LINKED_TO_WORK_ORDER, IncidentLifecycle.ReservedWorkOrderStep(TRIAGED));
        Assert.Equal(RESOLVED, IncidentLifecycle.ReservedWorkOrderStep(LINKED_TO_WORK_ORDER));
        Assert.Equal(CLOSED, IncidentLifecycle.ReservedWorkOrderStep(RESOLVED));
        foreach (var state in new[] { REPORTED, REJECTED, DUPLICATE, CLOSED })
            Assert.Null(IncidentLifecycle.ReservedWorkOrderStep(state));
    }

    [Theory]
    [InlineData(REPORTED, TRIAGED, REJECTED, DUPLICATE)]
    [InlineData(TRIAGED, REJECTED, DUPLICATE)]
    [InlineData(LINKED_TO_WORK_ORDER)]
    [InlineData(RESOLVED)]
    [InlineData(CLOSED)]
    [InlineData(REJECTED)]
    [InlineData(DUPLICATE)]
    public void OnlyManualDecisionsAreEnabled(IncidentStatus from, params IncidentStatus[] allowed)
    {
        foreach (var target in Enum.GetValues<IncidentStatus>())
            Assert.Equal(allowed.Contains(target), IncidentLifecycle.AllowsManual(from, target));
    }
}
