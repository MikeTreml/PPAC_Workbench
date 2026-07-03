using FluentAssertions;
using PPACWorkbench.Core.Solutions;

namespace PPACWorkbench.Core.Tests;

public sealed class SolutionServiceTests
{
    [Fact]
    public void ParseList_reads_table_rows_and_skips_preamble()
    {
        var output = string.Join('\n',
            "Connected as mike@caf2code.com",
            "",
            "Unique Name           Friendly Name              Version      Managed",
            "msdyn_FinanceApp      Finance and Operations App 1.2.3.4      True",
            "new_customthing       My Custom Thing            1.0.0.0      False");

        var rows = SolutionService.ParseList(output);

        rows.Should().HaveCount(2);
        rows[0].Should().BeEquivalentTo(
            new SolutionRecord("msdyn_FinanceApp", "Finance and Operations App", "1.2.3.4", true));
        rows[1].UniqueName.Should().Be("new_customthing");
        rows[1].IsManaged.Should().BeFalse();
    }

    [Fact]
    public void ParseList_returns_empty_for_blank_output()
    {
        SolutionService.ParseList("").Should().BeEmpty();
    }

    [Fact]
    public async Task ExportAsync_builds_expected_arguments()
    {
        var runner = new FakeCommandRunner();

        await new SolutionService(runner).ExportAsync(
            new SolutionExportOptions("env-1", "MySolution", @"C:\Temp\MySolution.zip", Managed: true),
            null,
            CancellationToken.None);

        runner.Calls.Should().ContainSingle().Which.Arguments.Should().Equal(
        [
            "solution", "export",
            "--environment", "env-1",
            "--name", "MySolution",
            "--path", @"C:\Temp\MySolution.zip",
            "--managed", "--overwrite"
        ]);
    }

    [Fact]
    public async Task ImportAsync_omits_unset_switches()
    {
        var runner = new FakeCommandRunner();

        await new SolutionService(runner).ImportAsync(
            new SolutionImportOptions("env-1", @"C:\Temp\MySolution.zip", ActivatePlugins: true),
            null,
            CancellationToken.None);

        runner.Calls.Should().ContainSingle().Which.Arguments.Should().Equal(
        [
            "solution", "import",
            "--environment", "env-1",
            "--path", @"C:\Temp\MySolution.zip",
            "--activate-plugins"
        ]);
    }
}
