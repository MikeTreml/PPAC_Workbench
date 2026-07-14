using PPACWorkbench.Core.Runners;

namespace PPACWorkbench.Core.EnvironmentInventory;

/// <summary>
/// Fetches per-environment provisioning state via the Power Platform admin PowerShell module
/// (pac admin list does not expose it). Useful for watching a freshly provisioned UDE come up.
/// </summary>
public sealed class EnvironmentStateService(PowerShellRunner runner)
{
    private const string Script =
        """
        Import-Module Microsoft.PowerApps.Administration.PowerShell -ErrorAction Stop
        Get-AdminPowerAppEnvironment | ForEach-Object {
            "$($_.EnvironmentName)|$($_.CommonDataServiceDatabaseProvisioningState)"
        }
        """;

    public async Task<IReadOnlyDictionary<string, string>> GetStatesAsync(
        IProgress<string>? progress,
        CancellationToken cancellationToken)
    {
        var output = await runner.InvokeAsync(Script, progress, cancellationToken);
        return Parse(output);
    }

    public static IReadOnlyDictionary<string, string> Parse(IReadOnlyList<string> lines)
    {
        var states = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in lines)
        {
            var parts = line.Split('|', 2);
            if (parts.Length == 2 && parts[0].Trim().Length > 0 && parts[1].Trim().Length > 0)
            {
                states[parts[0].Trim()] = parts[1].Trim();
            }
        }

        return states;
    }
}
