namespace PPACWorkbench.Core.Actions;

public enum ActionRunnerKind
{
    Pac,
    PowerShell,
    PowerPlatformApi,
    DataverseApi,
    OpenUrl
}

public sealed record ActionDefinition(
    string Id,
    string DisplayName,
    ActionRunnerKind RunnerKind,
    IReadOnlyList<string> RequiredInputs,
    string Template,
    bool RequiresConfirmation);
