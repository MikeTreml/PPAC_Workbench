using FluentAssertions;
using PPACWorkbench.Core.EnvironmentInventory;
using PPACWorkbench.Core.Lookup;
using PPACWorkbench.Core.Runners;

namespace PPACWorkbench.Core.Tests;

public sealed class GuidLookupServiceTests
{
    [Fact]
    public void MatchEnvironmentInventory_resolves_environment_and_organization_ids()
    {
        var environmentId = Guid.Parse("3a5b339e-8b2a-e24b-a96d-cf79d969a113");
        var organizationId = Guid.Parse("2b20ece4-672f-f111-a7e3-0022480c1b24");
        var environments = new[]
        {
            new EnvironmentRecord(
                environmentId.ToString(),
                "proenergy-mig",
                "https://proenergy-mig.crm.dynamics.com/",
                "Sandbox",
                "unitedstates",
                organizationId.ToString()),
            new EnvironmentRecord("11111111-1111-1111-1111-111111111111", "Other", "https://other/", "Production", "us"),
        };

        var matches = GuidLookupService.MatchEnvironmentInventory(environments, [environmentId, organizationId]);

        matches.Should().HaveCount(2);
        matches.Should().ContainSingle(match =>
            match.Value == environmentId && match.MatchedAttribute == "environmentid" && match.DisplayName == "proenergy-mig");
        matches.Should().ContainSingle(match =>
            match.Value == organizationId && match.MatchedAttribute == "organizationid" && match.DisplayName == "proenergy-mig");
    }

    [Fact]
    public void MatchEnvironmentInventory_returns_empty_when_no_guid_matches()
    {
        var environments = new[]
        {
            new EnvironmentRecord("3a5b339e-8b2a-e24b-a96d-cf79d969a113", "mig", "https://mig/", "Sandbox", "us"),
        };

        GuidLookupService.MatchEnvironmentInventory(environments, [Guid.NewGuid()]).Should().BeEmpty();
    }

    private const string ErrorDump =
        "Principal user (Id=c9a0b260-6f6e-f111-ab0d-6045bd06e914, type=8, roleCount=1), " +
        "AADObjectId='5f46c827-a240-42c5-9211-d0006bb7f7b7', " +
        "businessUnitId=2ac12164-d028-f111-8341-7ced8d6f58c7, " +
        "is missing prvReadOrganization (Id=dbd3ad17-b6bd-46c8-8db7-179fec82c937). " +
        "context.Caller=c9a0b260-6f6e-f111-ab0d-6045bd06e914.";

    [Fact]
    public void ExtractGuids_finds_and_dedupes_guids_in_order()
    {
        var guids = GuidLookupService.ExtractGuids(ErrorDump);

        guids.Should().Equal(
            Guid.Parse("c9a0b260-6f6e-f111-ab0d-6045bd06e914"),
            Guid.Parse("5f46c827-a240-42c5-9211-d0006bb7f7b7"),
            Guid.Parse("2ac12164-d028-f111-8341-7ced8d6f58c7"),
            Guid.Parse("dbd3ad17-b6bd-46c8-8db7-179fec82c937"));
    }

    [Fact]
    public void Parse_reads_padded_columns_including_values_with_spaces()
    {
        const string output =
            "Connected as mtreml@proenergyservices.com\n" +
            "Connected to... proenergy-mig\n" +
            "\n" +
            "name                 roleid\n" +
            "System Administrator 33c12164-d028-f111-8341-7ced8d6f58c7\n" +
            "Basic User           cad52a75-568c-e611-80d4-00155d42a122\n";

        var rows = PacFetchOutput.Parse(output);

        rows.Should().HaveCount(2);
        rows[0]["name"].Should().Be("System Administrator");
        rows[0]["roleid"].Should().Be("33c12164-d028-f111-8341-7ced8d6f58c7");
        rows[1]["name"].Should().Be("Basic User");
    }

    [Fact]
    public void Parse_returns_empty_for_no_results()
    {
        const string output =
            "Connected as mtreml@proenergyservices.com\n" +
            "Connected to... proenergy-mig\n" +
            "No results returned.\n";

        PacFetchOutput.Parse(output).Should().BeEmpty();
    }

    [Fact]
    public async Task LookupAsync_matches_guids_against_probe_results()
    {
        var userId = Guid.Parse("c9a0b260-6f6e-f111-ab0d-6045bd06e914");
        var runner = new FakeCommandRunner(Success(
            "systemuserid                         fullname   domainname                   isdisabled businessunitid\n" +
            $"{userId} Mike Treml mtreml@proenergyservices.com Enabled    proenergy-mig\n"));
        var service = new GuidLookupService(runner);

        var matches = await service.LookupAsync("env-id", [userId], null, CancellationToken.None);

        matches.Should().ContainSingle(match =>
            match.Value == userId &&
            match.Entity == "systemuser" &&
            match.MatchedAttribute == "systemuserid" &&
            match.DisplayName == "Mike Treml");
        matches[0].Details.Should().Contain("domainname: mtreml@proenergyservices.com");

        runner.Calls.Should().HaveCount(8);
        runner.Calls[0].FileName.Should().Be("pac");
        runner.Calls[0].Arguments.Take(4).Should().Equal("env", "fetch", "--environment", "env-id");
        runner.Calls[0].Arguments[5].Should().Contain($"<value>{userId}</value>");
    }

    [Fact]
    public async Task LookupAsync_skips_failed_probes_and_keeps_later_matches()
    {
        var roleId = Guid.Parse("33c12164-d028-f111-8341-7ced8d6f58c7");
        var results = new List<CommandResult> { Failure("Error: no read access to systemuser") };
        results.AddRange(Enumerable.Range(0, 2).Select(_ => Success("No results returned.\n")));
        results.Add(Success(
            "name                 roleid                               businessunitid\n" +
            $"System Administrator {roleId} proenergy-mig\n"));
        var runner = new FakeCommandRunner([.. results]);
        var service = new GuidLookupService(runner);

        var matches = await service.LookupAsync("env-id", [roleId], null, CancellationToken.None);

        matches.Should().ContainSingle(match => match.Entity == "role" && match.DisplayName == "System Administrator");
    }

    [Fact]
    public async Task LookupAsync_throws_when_every_probe_fails()
    {
        var runner = new FakeCommandRunner([.. Enumerable.Range(0, 8).Select(_ => Failure("Error: environment not found"))]);
        var service = new GuidLookupService(runner);

        var act = () => service.LookupAsync("bogus", [Guid.NewGuid()], null, CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*environment not found*");
    }

    private static CommandResult Success(string standardOutput) =>
        new("pac", [], 0, standardOutput, "", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow);

    private static CommandResult Failure(string standardError) =>
        new("pac", [], 1, "", standardError, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow);
}
