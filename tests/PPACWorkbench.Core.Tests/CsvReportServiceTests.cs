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
}
