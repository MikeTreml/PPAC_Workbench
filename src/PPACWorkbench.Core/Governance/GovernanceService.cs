using PPACWorkbench.Core.Runners;

namespace PPACWorkbench.Core.Governance;

public sealed class GovernanceService(PowerShellRunner runner)
{
    public string Preview(string environmentName, GovernanceConfiguration configuration) =>
        $"""
        Environment: {environmentName}
        Change: protectionLevel -> {configuration.ProtectionLevel}
        Command: Set-AdminPowerAppEnvironmentGovernanceConfiguration
        """;

    public Task<IReadOnlyList<string>> SetProtectionLevelAsync(
        string environmentName,
        GovernanceConfiguration configuration,
        CancellationToken cancellationToken)
    {
        var script = $$"""
        Import-Module Microsoft.PowerApps.Administration.PowerShell -ErrorAction Stop
        $EnvironmentName = '{{EscapePowerShellSingleQuoted(environmentName)}}'
        $UpdatedGovernanceConfiguration = [pscustomobject]@{protectionLevel = '{{EscapePowerShellSingleQuoted(configuration.ProtectionLevel)}}'}
        Set-AdminPowerAppEnvironmentGovernanceConfiguration -EnvironmentName $EnvironmentName -UpdatedGovernanceConfiguration $UpdatedGovernanceConfiguration
        """;

        return runner.InvokeAsync(script, cancellationToken);
    }

    private static string EscapePowerShellSingleQuoted(string value) => value.Replace("'", "''");
}
