using System.Text;
using PPACWorkbench.Core.Applications;
using PPACWorkbench.Core.EnvironmentInventory;

namespace PPACWorkbench.Core.Reports;

public sealed class CsvReportService
{
    public string WriteEnvironmentApps(
        IReadOnlyList<EnvironmentRecord> environments,
        IReadOnlyDictionary<string, IReadOnlyList<ApplicationPackage>> appsByEnvironment)
    {
        var builder = new StringBuilder();
        builder.AppendLine("EnvironmentName,EnvironmentId,EnvironmentUrl,AppFriendlyName,AppUniqueName,Publisher,Version,InstallState");

        foreach (var environment in environments.OrderBy(env => env.DisplayName ?? env.EnvironmentId, StringComparer.OrdinalIgnoreCase))
        {
            if (!appsByEnvironment.TryGetValue(environment.EnvironmentId, out var apps))
            {
                continue;
            }

            foreach (var app in apps.OrderBy(app => app.FriendlyName ?? app.UniqueName, StringComparer.OrdinalIgnoreCase))
            {
                builder.AppendLine(string.Join(",", [
                    Escape(environment.DisplayName),
                    Escape(environment.EnvironmentId),
                    Escape(environment.EnvironmentUrl),
                    Escape(app.FriendlyName),
                    Escape(app.UniqueName),
                    Escape(app.Publisher),
                    Escape(app.Version),
                    Escape(app.InstallState)
                ]));
            }
        }

        return builder.ToString();
    }

    private static string Escape(string? value)
    {
        value ??= string.Empty;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }
}
