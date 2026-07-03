namespace PPACWorkbench.Core.Packages;

public sealed record PackageDeployOptions(
    string DeployableZipPath,
    string UnifiedOutputPath,
    string ModelUtilPath,
    string EnvironmentUrlOrId,
    bool CleanOutputAfterSuccess);
