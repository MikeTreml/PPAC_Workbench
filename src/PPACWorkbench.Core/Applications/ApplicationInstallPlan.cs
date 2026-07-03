namespace PPACWorkbench.Core.Applications;

public sealed record ApplicationInstallPlan(
    string EnvironmentId,
    IReadOnlyList<ApplicationPackage> Packages);
