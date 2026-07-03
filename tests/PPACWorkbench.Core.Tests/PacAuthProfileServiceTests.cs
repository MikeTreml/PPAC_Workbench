using FluentAssertions;
using PPACWorkbench.Core.Auth;
using PPACWorkbench.Core.Runners;

namespace PPACWorkbench.Core.Tests;

public sealed class PacAuthProfileServiceTests
{
    [Fact]
    public void Parse_reads_indexed_table_and_active_marker()
    {
        var output = string.Join('\n',
            "Index Active Kind      Name User              Cloud  Type Environment            Environment Url",
            "[1]   *      UNIVERSAL      mike@caf2code.com Public User Caf2Code LLC (default) https://caf2code-llc.crm.dynamics.com/",
            "[2]          UNIVERSAL      other@contoso.com Public User Contoso               https://contoso.crm.dynamics.com/");

        var profiles = PacAuthProfileService.Parse(output);

        profiles.Should().HaveCount(2);
        profiles[0].Should().BeEquivalentTo(
            new PacAuthProfile(1, true, "UNIVERSAL", "mike@caf2code.com", "https://caf2code-llc.crm.dynamics.com/"));
        profiles[1].Index.Should().Be(2);
        profiles[1].IsActive.Should().BeFalse();
    }

    [Fact]
    public void Parse_returns_empty_when_no_profiles()
    {
        PacAuthProfileService.Parse("No profiles were found on this computer.").Should().BeEmpty();
    }

    [Fact]
    public async Task ListAsync_throws_when_pac_fails()
    {
        var runner = new FakeCommandRunner(new CommandResult(
            "pac", ["auth", "list"], 1, "", "Some pac error", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow));

        var act = () => new PacAuthProfileService(runner).ListAsync(CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("Some pac error");
    }

    [Fact]
    public async Task ListAsync_throws_typed_exception_when_pac_is_missing()
    {
        var runner = new FakeCommandRunner(new CommandResult(
            "pac", ["auth", "list"], -1, "",
            "Power Platform CLI (pac) was not found on PATH.",
            DateTimeOffset.UtcNow, DateTimeOffset.UtcNow));

        var act = () => new PacAuthProfileService(runner).ListAsync(CancellationToken.None);

        await act.Should().ThrowAsync<PacCliNotFoundException>();
    }
}
