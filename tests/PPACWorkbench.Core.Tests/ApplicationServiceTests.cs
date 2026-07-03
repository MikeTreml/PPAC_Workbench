using FluentAssertions;
using PPACWorkbench.Core.Applications;
using PPACWorkbench.Core.Runners;

namespace PPACWorkbench.Core.Tests;

public sealed class ApplicationServiceTests
{
    [Fact]
    public async Task InstallOrUpdateAsync_runs_pac_application_install_for_each_selected_package()
    {
        var runner = new FakeCommandRunner();
        var plan = new ApplicationInstallPlan(
            "env-1",
            [
                new ApplicationPackage("AppA", "App A", "Microsoft", "1.0.0.0", "NotInstalled"),
                new ApplicationPackage("AppB", "App B", "Microsoft", "2.0.0.0", "Installed")
            ]);

        await new ApplicationService(runner).InstallOrUpdateAsync(plan, CancellationToken.None);

        runner.Calls.Should().HaveCount(2);
        runner.Calls[0].Arguments.Should().Equal(
            ["application", "install", "--environment", "env-1", "--application-name", "AppA"]);
        runner.Calls[1].Arguments.Should().Equal(
            ["application", "install", "--environment", "env-1", "--application-name", "AppB"]);
    }

    [Fact]
    public void Parse_reads_applications_wrapper()
    {
        var apps = ApplicationService.Parse(
            """{"applications":[{"UniqueName":"msdyn_App","FriendlyName":"Finance App","PublisherName":"Microsoft","Version":"1.2.3.4"}]}""",
            "Installed");

        apps.Should().ContainSingle().Which.Should().BeEquivalentTo(
            new ApplicationPackage("msdyn_App", "Finance App", "Microsoft", "1.2.3.4", "Installed"));
    }
}
