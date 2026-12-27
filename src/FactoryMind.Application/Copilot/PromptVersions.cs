namespace FactoryMind.Application.Copilot;

// Public task contracts. Increment the corresponding version when selection rules or templates change.
public static class PromptVersions
{
    public const string Evidence = "evidence-selection.v1";
    public const string Classification = "incident-classification.v1";
    public const string Handover = "incident-handover.v1";
    public const string WorkOrder = "corrective-draft.v1";
}

public sealed class InferenceBudgetException : Exception;
