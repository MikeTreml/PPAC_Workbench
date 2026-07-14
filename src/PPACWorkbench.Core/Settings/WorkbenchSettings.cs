namespace PPACWorkbench.Core.Settings;

public sealed record WorkbenchSettings
{
    public string ModelUtilPath { get; init; } = @"C:\AOSService\PackagesLocalDirectory\bin\ModelUtil.exe";

    public string UnifiedOutputPath { get; init; } = @"C:\Temp\Uni";

    public string? TenantId { get; init; }

    public string? ClientId { get; init; }

    public bool UseServicePrincipal { get; init; }

    /// <summary>Azure DevOps artifacts feed the F&amp;O update NuGets are pushed to.</summary>
    public string? NuGetFeedUrl { get; init; }

    /// <summary>The build pipeline's packages.config whose versions get bumped after a push.</summary>
    public string? PackagesConfigPath { get; init; }

    /// <summary>Bootstrap-UnifiedDev kit folder; blank means the copy bundled with the app.</summary>
    public string? BootstrapScriptFolder { get; init; }
}
