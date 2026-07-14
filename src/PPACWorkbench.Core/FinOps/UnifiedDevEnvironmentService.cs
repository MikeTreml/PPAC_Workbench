using PPACWorkbench.Core.Runners;

namespace PPACWorkbench.Core.FinOps;

public sealed record UnifiedDevEnvironmentOptions(
    string DisplayName,
    string TemplateId,
    string Location,
    string? Region,
    bool DemoData,
    int TimeoutMinutes);

/// <summary>
/// Creates a D365 F&amp;O unified development environment (UDE) using the bundled
/// Bootstrap-UnifiedDev kit's provisioning module: installs the Power Platform admin module,
/// authenticates, creates the Sandbox environment from the selected template, and polls until
/// ready. Runs in-process (no elevation needed) with output streamed live.
/// </summary>
public sealed class UnifiedDevEnvironmentService(PowerShellRunner runner)
{
    public static readonly IReadOnlyList<(string Id, string Name)> Templates =
    [
        ("D365_FinOps_Finance", "Dynamics 365 Finance"),
        ("D365_FinOps_SCM", "Dynamics 365 Supply Chain Management"),
        ("D365_FinOps_ProjOps", "Dynamics 365 Project Operations"),
        ("D365_FinOps_Commerce", "Dynamics 365 Commerce (trials only)"),
    ];

    public string BuildScript(string scriptFolder, UnifiedDevEnvironmentOptions options)
    {
        var loggerModule = Path.Combine(scriptFolder, "modules", "Logger.psm1");
        var environmentModule = Path.Combine(scriptFolder, "modules", "PPEnvironmentSetup.psm1");
        var configPath = Path.Combine(scriptFolder, "config", "defaults.json");
        var region = string.IsNullOrWhiteSpace(options.Region) ? "$null" : $"'{Escape(options.Region)}'";

        return $$"""
        $ErrorActionPreference = 'Stop'
        Import-Module '{{Escape(loggerModule)}}' -DisableNameChecking
        Import-Module '{{Escape(environmentModule)}}' -DisableNameChecking
        $config = Get-Content '{{Escape(configPath)}}' -Raw | ConvertFrom-Json
        $userInputs = @{
            PPTemplate       = '{{Escape(options.TemplateId)}}'
            PPDisplayName    = '{{Escape(options.DisplayName)}}'
            PPLocation       = '{{Escape(options.Location)}}'
            PPRegion         = {{region}}
            PPDemoData       = '{{(options.DemoData ? "Yes" : "No")}}'
            PPTimeoutMinutes = {{options.TimeoutMinutes}}
        }
        $result = Invoke-PPEnvironmentProvisioning -Config $config -UserInputs $userInputs
        "Status: $($result.Status)"
        "DataverseUrl: $($result.DataverseUrl)"
        "EnvironmentId: $($result.EnvironmentId)"
        "FriendlyName: $($result.FriendlyName)"
        "ElapsedMinutes: $($result.ElapsedMinutes)"
        """;
    }

    public Task<IReadOnlyList<string>> CreateAsync(
        string scriptFolder,
        UnifiedDevEnvironmentOptions options,
        IProgress<string>? progress,
        CancellationToken cancellationToken) =>
        runner.InvokeAsync(BuildScript(scriptFolder, options), progress, cancellationToken);

    private static string Escape(string value) => value.Replace("'", "''");
}
