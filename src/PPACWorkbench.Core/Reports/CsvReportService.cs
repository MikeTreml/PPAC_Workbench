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

    /// <summary>Renders the environment inventory (with F&amp;O URL, state, and annotations) as a Markdown grid.</summary>
    public string WriteEnvironmentsMarkdown(IReadOnlyList<EnvironmentExportRow> rows)
    {
        var builder = new StringBuilder();
        builder.AppendLine("| Display Name | Environment ID | Dataverse URL | F&O URL | Type | State | Note | Assigned User |");
        builder.AppendLine("| --- | --- | --- | --- | --- | --- | --- | --- |");

        foreach (var row in rows.OrderBy(row => row.DisplayName, StringComparer.OrdinalIgnoreCase))
        {
            builder.Append("| ")
                .Append(Md(row.DisplayName)).Append(" | ")
                .Append(Md(row.EnvironmentId)).Append(" | ")
                .Append(Md(row.DataverseUrl)).Append(" | ")
                .Append(Md(row.FinOpsUrl)).Append(" | ")
                .Append(Md(row.Type)).Append(" | ")
                .Append(Md(row.State)).Append(" | ")
                .Append(Md(row.Note)).Append(" | ")
                .Append(Md(row.AssignedUser)).AppendLine(" |");
        }

        return builder.ToString();
    }

    private static string Md(string? value) =>
        (value ?? string.Empty)
            .Replace("|", "\\|")
            .Replace("\r\n", " ")
            .Replace("\n", " ")
            .Replace("\r", " ")
            .Trim();

    private static string Escape(string? value)
    {
        value ??= string.Empty;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }
}
