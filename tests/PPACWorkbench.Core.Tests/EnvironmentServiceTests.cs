using FluentAssertions;
using PPACWorkbench.Core.EnvironmentInventory;
using PPACWorkbench.Core.Runners;

namespace PPACWorkbench.Core.Tests;

public sealed class EnvironmentServiceTests
{
    [Fact]
    public async Task ListAsync_reads_environment_id_from_nested_identifier()
    {
        var runner = new FakeCommandRunner(new CommandResult(
            "pac",
            ["admin", "list", "--json"],
            0,
            """[{"EnvironmentIdentifier":{"Id":"env-1"},"FriendlyName":"Sandbox","EnvironmentUrl":"https://sandbox.crm.dynamics.com"}]""",
            "",
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow));

        var rows = await new EnvironmentService(runner).ListAsync(CancellationToken.None);

        rows.Should().ContainSingle().Which.Should().BeEquivalentTo(
            new EnvironmentRecord("env-1", "Sandbox", "https://sandbox.crm.dynamics.com", null, null));
    }

    [Fact]
    public void Parse_reads_value_wrapped_payloads()
    {
        var rows = EnvironmentService.Parse(
            """{"value":[{"Id":"env-2","DisplayName":"Prod","Url":"https://prod.crm.dynamics.com","EnvironmentType":"Production","Location":"us"}]}""");

        rows.Should().ContainSingle().Which.EnvironmentId.Should().Be("env-2");
    }
}
