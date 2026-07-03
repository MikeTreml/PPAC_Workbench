using FluentAssertions;
using PPACWorkbench.Core.Governance;
using PPACWorkbench.Core.Runners;

namespace PPACWorkbench.Core.Tests;

public sealed class GovernanceServiceTests
{
    [Fact]
    public void Preview_shows_environment_change_and_command()
    {
        var service = new GovernanceService(new PowerShellRunner());

        var preview = service.Preview(
            "b4a634d4-2457-e790-a9a8-9ddba1a3ac11",
            new GovernanceConfiguration("Basic"));

        preview.Should().Contain("protectionLevel -> Basic");
        preview.Should().Contain("Set-AdminPowerAppEnvironmentGovernanceConfiguration");
    }
}
