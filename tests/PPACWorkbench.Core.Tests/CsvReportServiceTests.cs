using FluentAssertions;
using PPACWorkbench.Core.Applications;
using PPACWorkbench.Core.EnvironmentInventory;
using PPACWorkbench.Core.Reports;

namespace PPACWorkbench.Core.Tests;

public sealed class CsvReportServiceTests
{
    [Fact]
    public void WriteEnvironmentApps_escapes_csv_values()
    {
        var csv = new CsvReportService().WriteEnvironmentApps(
            [new EnvironmentRecord("env-1", "Sandbox, Test", "https://sandbox.crm.dynamics.com", null, null)],
            new Dictionary<string, IReadOnlyList<ApplicationPackage>>
            {
                ["env-1"] =
                [
                    new ApplicationPackage("AppA", "App \"A\"", "Microsoft", "1.0.0.0", "Installed")
                ]
            });

        csv.Should().Contain("\"Sandbox, Test\"");
        csv.Should().Contain("\"App \"\"A\"\"\"");
    }

    [Fact]
    public void WriteEnvironmentsMarkdown_writes_sorted_grid_with_header()
    {
        var md = new CsvReportService().WriteEnvironmentsMarkdown(
        [
            new EnvironmentExportRow("Zeta", "env-2", "https://zeta.crm.dynamics.com", "https://zeta.operations.dynamics.com", "Sandbox", "Succeeded", "", ""),
            new EnvironmentExportRow("Alpha", "env-1", "https://alpha.crm.dynamics.com", "", "Production", "", "prod - do not touch", "mtreml"),
        ]);

        var lines = md.TrimEnd().Split(Environment.NewLine);
        lines[0].Should().Be("| Display Name | Environment ID | Dataverse URL | F&O URL | Type | State | Note | Assigned User |");
        lines[1].Should().Be("| --- | --- | --- | --- | --- | --- | --- | --- |");
        lines[2].Should().StartWith("| Alpha | env-1 |");
        lines[2].Should().Contain("| prod - do not touch | mtreml |");
        lines[3].Should().StartWith("| Zeta | env-2 |");
    }

    [Fact]
    public void WriteEnvironmentsMarkdown_escapes_pipes_and_newlines()
    {
        var md = new CsvReportService().WriteEnvironmentsMarkdown(
        [
            new EnvironmentExportRow("Dev", "env-1", "", "", "Sandbox", "", "line one\nline two | piped", "user"),
        ]);

        md.Should().Contain("line one line two \\| piped");
        md.Should().NotContain("line one\nline two");
    }
}
