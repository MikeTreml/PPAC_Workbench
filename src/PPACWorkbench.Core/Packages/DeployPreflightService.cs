using PPACWorkbench.Core.Lookup;
using PPACWorkbench.Core.Runners;

namespace PPACWorkbench.Core.Packages;

public sealed record PreflightResult(string? UserId, string? UserEmail, IReadOnlyList<string> Roles)
{
    public bool HasSystemAdministrator =>
        Roles.Any(role => string.Equals(role, "System Administrator", StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// Cheap pre-deploy sanity check: <c>pac org who</c> proves the connection and org access
/// (the same organization Retrieve the Package Deployer performs on connect), then a FetchXML
/// query lists the caller's security roles so missing-privilege failures surface in seconds
/// instead of minutes into a deploy.
/// </summary>
public sealed class DeployPreflightService(ICommandRunner runner)
{
    public async Task<PreflightResult> RunAsync(
        string environment,
        IProgress<string>? progress,
        CancellationToken cancellationToken)
    {
        var who = await runner.RunAsync(
            "pac", ["org", "who", "--environment", environment], null, progress, cancellationToken);
        if (who.IndicatesFailure)
        {
            throw who.CreateFailureException();
        }

        var userId = ParseValue(who.StandardOutput, "User ID");
        var userEmail = ParseValue(who.StandardOutput, "User Email");

        var roles = new List<string>();
        if (userId is not null)
        {
            var fetchXml =
                $"<fetch><entity name=\"role\"><attribute name=\"name\"/>" +
                $"<link-entity name=\"systemuserroles\" from=\"roleid\" to=\"roleid\">" +
                $"<filter><condition attribute=\"systemuserid\" operator=\"eq\" value=\"{userId}\"/></filter>" +
                $"</link-entity></entity></fetch>";
            var roleResult = await runner.RunAsync(
                "pac", ["env", "fetch", "--environment", environment, "--xml", fetchXml], null, progress, cancellationToken);

            if (roleResult.IndicatesFailure)
            {
                progress?.Report($"Role query skipped: {roleResult.FailureMessage}");
            }
            else
            {
                roles.AddRange(PacFetchOutput.Parse(roleResult.StandardOutput)
                    .Select(row => row.TryGetValue("name", out var name) ? name : "")
                    .Where(name => name.Length > 0));
            }
        }

        return new PreflightResult(userId, userEmail, roles);
    }

    private static string? ParseValue(string output, string label) =>
        output.Split('\n')
            .Select(line => line.Trim())
            .Where(line => line.StartsWith($"{label}:", StringComparison.OrdinalIgnoreCase))
            .Select(line => line.Split(':', 2)[1].Trim())
            .FirstOrDefault(value => value.Length > 0);
}
