using FluentAssertions;
using PPACWorkbench.Core.EnvironmentInventory;
using PPACWorkbench.Core.Packages;
using PPACWorkbench.Core.Runners;

namespace PPACWorkbench.Core.Tests;

public sealed class DeployPreflightServiceTests
{
    private const string OrgWhoOutput =
        "Connected as mtreml@proenergyservices.com\n" +
        "Connected to... proenergy-mig\n" +
        "Organization Information\n" +
        "  Org ID:                     2b20ece4-672f-f111-a7e3-0022480c1b24\n" +
        "  Org URL:                    https://proenergy-mig.crm.dynamics.com/\n" +
        "  User Email:                 mtreml@proenergyservices.com\n" +
        "  User ID:                    c9a0b260-6f6e-f111-ab0d-6045bd06e914\n";

    private const string RolesOutput =
        "name                 roleid\n" +
        "System Administrator 33c12164-d028-f111-8341-7ced8d6f58c7\n";

    [Fact]
    public async Task RunAsync_parses_user_and_roles_and_flags_sysadmin()
    {
        var runner = new FakeCommandRunner(Success(OrgWhoOutput), Success(RolesOutput));
        var service = new DeployPreflightService(runner);

        var result = await service.RunAsync("https://proenergy-mig.crm.dynamics.com/", null, CancellationToken.None);

        result.UserId.Should().Be("c9a0b260-6f6e-f111-ab0d-6045bd06e914");
        result.UserEmail.Should().Be("mtreml@proenergyservices.com");
        result.Roles.Should().Contain("System Administrator");
        result.HasSystemAdministrator.Should().BeTrue();

        runner.Calls.Should().HaveCount(2);
        runner.Calls[0].Arguments.Should().ContainInOrder("org", "who", "--environment", "https://proenergy-mig.crm.dynamics.com/");
        runner.Calls[1].Arguments.Should().ContainInOrder("env", "fetch");
        runner.Calls[1].Arguments[^1].Should().Contain("c9a0b260-6f6e-f111-ab0d-6045bd06e914");
    }

    [Fact]
    public async Task RunAsync_survives_role_query_failure()
    {
        var runner = new FakeCommandRunner(
            Success(OrgWhoOutput),
            new CommandResult("pac", [], 1, "", "Error: no access", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow));
        var service = new DeployPreflightService(runner);

        var result = await service.RunAsync("env", null, CancellationToken.None);

        result.UserId.Should().NotBeNull();
        result.Roles.Should().BeEmpty();
        result.HasSystemAdministrator.Should().BeFalse();
    }

    [Fact]
    public async Task RunAsync_throws_when_org_who_fails()
    {
        var runner = new FakeCommandRunner(
            new CommandResult("pac", [], 1, "", "Error: no auth profile", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow));
        var service = new DeployPreflightService(runner);

        var act = () => service.RunAsync("env", null, CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*no auth profile*");
    }

    [Fact]
    public void EnvironmentStateService_parses_id_state_pairs()
    {
        var states = EnvironmentStateService.Parse(
        [
            "3a5b339e-8b2a-e24b-a96d-cf79d969a113|Succeeded",
            "51f27765-2a49-e297-a602-912d2b664b0f|LinkedDatabaseProvisioning",
            "malformed-line",
            "|MissingId",
        ]);

        states.Should().HaveCount(2);
        states["3a5b339e-8b2a-e24b-a96d-cf79d969a113"].Should().Be("Succeeded");
        states["51f27765-2a49-e297-a602-912d2b664b0f"].Should().Be("LinkedDatabaseProvisioning");
    }

    private static CommandResult Success(string standardOutput) =>
        new("pac", [], 0, standardOutput, "", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow);
}
