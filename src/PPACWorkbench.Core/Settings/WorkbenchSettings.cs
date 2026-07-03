namespace PPACWorkbench.Core.Settings;

public sealed record WorkbenchSettings
{
    public string ModelUtilPath { get; init; } = @"C:\AOSService\PackagesLocalDirectory\bin\ModelUtil.exe";

    public string UnifiedOutputPath { get; init; } = @"C:\Temp\Uni";

    public string? TenantId { get; init; }

    public string? ClientId { get; init; }

    public bool UseServicePrincipal { get; init; }
}
