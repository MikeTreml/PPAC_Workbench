using System.Text;
using System.Text.RegularExpressions;
using PPACWorkbench.Core.EnvironmentInventory;
using PPACWorkbench.Core.Runners;

namespace PPACWorkbench.Core.Lookup;

/// <summary>
/// Resolves what the GUIDs buried in Dataverse error messages actually are by probing the tables
/// those errors usually reference (users, teams, roles, business units, privileges, organization,
/// solutions) with one <c>pac env fetch</c> query per table for all GUIDs at once.
/// </summary>
public sealed partial class GuidLookupService(ICommandRunner runner)
{
    private sealed record Probe(string Entity, string IdAttribute, string NameAttribute, string[] DetailAttributes);

    private static readonly Probe[] Probes =
    [
        new("systemuser", "systemuserid", "fullname", ["domainname", "isdisabled", "businessunitid"]),
        new("systemuser", "azureactivedirectoryobjectid", "fullname", ["domainname"]),
        new("team", "teamid", "name", ["businessunitid"]),
        new("role", "roleid", "name", ["businessunitid"]),
        new("businessunit", "businessunitid", "name", ["parentbusinessunitid"]),
        new("privilege", "privilegeid", "name", []),
        new("organization", "organizationid", "name", []),
        new("solution", "solutionid", "friendlyname", ["version"]),
    ];

    [GeneratedRegex("[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}")]
    private static partial Regex GuidPattern();

    /// <summary>Pulls every distinct GUID out of free-form text (error dumps, logs), in order of appearance.</summary>
    public static IReadOnlyList<Guid> ExtractGuids(string text)
    {
        var seen = new HashSet<Guid>();
        var guids = new List<Guid>();
        foreach (Match match in GuidPattern().Matches(text))
        {
            var guid = Guid.Parse(match.Value);
            if (seen.Add(guid))
            {
                guids.Add(guid);
            }
        }

        return guids;
    }

    /// <summary>
    /// Matches GUIDs against the tenant environment inventory (from <c>pac admin list</c>): an
    /// environment id or the environment's Dataverse organization id. This resolves environment-level
    /// GUIDs that never appear in any Dataverse table, and needs no environment connection.
    /// </summary>
    public static IReadOnlyList<GuidLookupMatch> MatchEnvironmentInventory(
        IEnumerable<EnvironmentRecord> environments,
        IReadOnlyList<Guid> guids)
    {
        var wanted = guids.ToHashSet();
        var matches = new List<GuidLookupMatch>();
        foreach (var environment in environments)
        {
            if (Guid.TryParse(environment.EnvironmentId, out var environmentId) && wanted.Contains(environmentId))
            {
                matches.Add(new GuidLookupMatch(
                    environmentId,
                    "environment (pac admin list)",
                    "environmentid",
                    environment.DisplayName ?? "",
                    $"url: {environment.EnvironmentUrl}, type: {environment.Type}"));
            }

            if (Guid.TryParse(environment.OrganizationId, out var organizationId) && wanted.Contains(organizationId))
            {
                matches.Add(new GuidLookupMatch(
                    organizationId,
                    "environment (pac admin list)",
                    "organizationid",
                    environment.DisplayName ?? "",
                    $"url: {environment.EnvironmentUrl}, environment id: {environment.EnvironmentId}"));
            }
        }

        return matches;
    }

    public async Task<IReadOnlyList<GuidLookupMatch>> LookupAsync(
        string environment,
        IReadOnlyList<Guid> guids,
        IProgress<string>? progress,
        CancellationToken cancellationToken)
    {
        if (guids.Count == 0)
        {
            return [];
        }

        var wanted = guids.ToHashSet();
        var matches = new List<GuidLookupMatch>();
        var succeededProbes = 0;
        CommandResult? lastFailure = null;

        foreach (var probe in Probes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var result = await runner.RunAsync(
                "pac",
                ["env", "fetch", "--environment", environment, "--xml", BuildFetchXml(probe, guids)],
                null,
                cancellationToken);

            if (result.IndicatesFailure)
            {
                lastFailure = result;
                progress?.Report($"{probe.Entity} ({probe.IdAttribute}) lookup skipped: {result.FailureMessage}");
                continue;
            }

            succeededProbes++;
            foreach (var row in PacFetchOutput.Parse(result.StandardOutput))
            {
                if (!row.TryGetValue(probe.IdAttribute, out var id)
                    || !Guid.TryParse(id, out var guid)
                    || !wanted.Contains(guid))
                {
                    continue;
                }

                var details = probe.DetailAttributes
                    .Select(attribute => row.TryGetValue(attribute, out var value) && value.Length > 0
                        ? $"{attribute}: {value}"
                        : null)
                    .Where(part => part is not null);

                matches.Add(new GuidLookupMatch(
                    guid,
                    probe.Entity,
                    probe.IdAttribute,
                    row.TryGetValue(probe.NameAttribute, out var name) ? name : "",
                    string.Join(", ", details)));
            }
        }

        // Every probe failing (bad environment, no access at all) is an error, not "no matches".
        if (succeededProbes == 0 && lastFailure is not null)
        {
            throw lastFailure.CreateFailureException();
        }

        return matches;
    }

    private static string BuildFetchXml(Probe probe, IReadOnlyList<Guid> guids)
    {
        var xml = new StringBuilder();
        xml.Append($"<fetch><entity name=\"{probe.Entity}\">");
        xml.Append($"<attribute name=\"{probe.IdAttribute}\"/>");
        xml.Append($"<attribute name=\"{probe.NameAttribute}\"/>");
        foreach (var attribute in probe.DetailAttributes)
        {
            xml.Append($"<attribute name=\"{attribute}\"/>");
        }

        xml.Append($"<filter><condition attribute=\"{probe.IdAttribute}\" operator=\"in\">");
        foreach (var guid in guids)
        {
            xml.Append($"<value>{guid}</value>");
        }

        xml.Append("</condition></filter></entity></fetch>");
        return xml.ToString();
    }
}
